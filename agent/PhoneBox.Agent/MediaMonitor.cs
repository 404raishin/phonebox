using Windows.Media.Control;

namespace PhoneBox.Agent;

/// <summary>Watches and controls the current Windows media session (Spotify, browsers, ...).</summary>
public sealed class MediaMonitor(ILogger<MediaMonitor> log) : BackgroundService
{
    private GlobalSystemMediaTransportControlsSessionManager? _mgr;
    private volatile MediaSnapshot? _snap;
    private readonly MediaArtworkCache _art = new();
    private readonly SemaphoreSlim _pollGate = new(1, 1);
    private readonly object _selectGate = new();
    private GlobalSystemMediaTransportControlsSession? _observed;
    private volatile GlobalSystemMediaTransportControlsSession? _control;
    private long _revision;
    // the player picked by a swipe on Now Playing (its app id); null: Windows' current one
    private volatile string? _selected;

    public AlbumArt? Art => _art.Current;
    public MediaSnapshot? Snapshot() => _snap;
    /// <summary>The same as Snapshot here: Windows hears about changes, it does not poll (see Unix/MediaMonitor).</summary>
    public MediaSnapshot? Peek() => _snap;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    if (_mgr is null)
                    {
                        _mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                        _mgr.CurrentSessionChanged += SessionChanged;
                    }
                    await Poll(ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    log.LogDebug("media: {Msg}", ex.Message);
                    _snap = null;
                }
                await Task.Delay(1000, ct);
            }
        }
        finally
        {
            if (_mgr is not null) _mgr.CurrentSessionChanged -= SessionChanged;
            Observe(null);
            _art.Clear();
        }
    }

    private void SessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args) => Interlocked.Increment(ref _revision);
    private void PropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) => Interlocked.Increment(ref _revision);
    private void Observe(GlobalSystemMediaTransportControlsSession? session)
    {
        if (ReferenceEquals(session, _observed)) return;
        if (_observed is not null) _observed.MediaPropertiesChanged -= PropertiesChanged;
        _observed = session;
        if (_observed is not null) _observed.MediaPropertiesChanged += PropertiesChanged;
    }

    private async Task Poll(CancellationToken ct = default)
    {
        await _pollGate.WaitAsync(ct);
        var before = _snap;
        try { await PollCore(ct); }
        finally
        {
            _pollGate.Release();
            // a new track, a pause or a seek reaches the phone now, not at its next whole-second state
            if (StateSignal.MediaChanged(before, _snap)) StateSignal.Poke();
        }
    }

    /// <summary>The player Now playing follows: the one picked by a swipe while it is still there, else Windows' current one.</summary>
    private GlobalSystemMediaTransportControlsSession? Shown()
    {
        if (_mgr is null) return null;
        if (_selected is { } id)
        {
            var picked = _mgr.GetSessions().FirstOrDefault(x => x.SourceAppUserModelId == id);
            if (picked is not null) return picked;
            _selected = null; // the picked player closed: back to Windows' choice
        }
        return _mgr.GetCurrentSession();
    }

    /// <summary>Shows the next (step 1) or previous (step -1) player that has a media session, in Windows' order.</summary>
    public async Task<bool> Select(int step)
    {
        if (_mgr is null) return false;
        string target;
        string? previous;
        lock (_selectGate)
        {
            var all = _mgr.GetSessions().ToList();
            if (all.Count < 2) return false;
            var now = Shown();
            var i = Math.Max(0, all.FindIndex(x => x.SourceAppUserModelId == now?.SourceAppUserModelId));
            previous = _selected;
            target = all[((i + Math.Sign(step == 0 ? 1 : step)) % all.Count + all.Count) % all.Count].SourceAppUserModelId;
            _selected = target;
        }
        Interlocked.Increment(ref _revision);
        try { await Poll(); }
        catch
        {
            // the new player could not be read: keep the pair that is published (snapshot A, controls A)
            lock (_selectGate) { if (_selected == target) _selected = previous; }
            return false;
        }
        if (_snap?.SourceId != target)
        {
            // the snapshot did not switch to the picked player: do not leave the controls on another one
            lock (_selectGate) { if (_selected == target) _selected = previous; }
            return false;
        }
        return true;
    }

    private async Task PollCore(CancellationToken ct)
    {
        var s = Shown();
        Observe(s);
        if (s is null) { _snap = null; _control = null; _art.Clear(); return; }
        var revision = Interlocked.Read(ref _revision);
        var snap = await Read(s, _art, revision, ct);
        var players = _mgr!.GetSessions().ToList(); // for the "1 / 2" on Now playing and its swipe

        _control = s; // the session Control/PauseAsync use is published with the snapshot that describes it
        _snap = snap with
        {
            Players = players.Count, PlayerIndex = Math.Max(0, players.FindIndex(x => x.SourceAppUserModelId == s.SourceAppUserModelId)),
        };
    }

    /// <summary>One session's track, cover and position; the cover goes into the given cache.</summary>
    private async Task<MediaSnapshot> Read(GlobalSystemMediaTransportControlsSession s, MediaArtworkCache art, long revision, CancellationToken ct)
    {
        var props = await s.TryGetMediaPropertiesAsync();
        var pb = s.GetPlaybackInfo();
        var tl = s.GetTimelineProperties();
        var playing = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

        var key = $"{s.SourceAppUserModelId}|{props.Title}|{props.Artist}";
        // Refresh after metadata events and while a new track's thumbnail is still settling.
        try
        {
            await art.UpdateAsync(key, revision, props.Thumbnail is { } thumb ? async token =>
            {
                using var stream = await thumb.OpenReadAsync();
                if (stream.Size > 8 * 1024 * 1024) return null;
                using var ms = new MemoryStream();
                await stream.AsStreamForRead().CopyToAsync(ms, token);
                return ms.Length > 0 ? new AlbumArt(ms.ToArray(), string.IsNullOrEmpty(stream.ContentType) ? "image/png" : stream.ContentType) : null;
            } : null, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { log.LogDebug("cover art: {Msg}", ex.Message); }

        var sampledAt = System.Diagnostics.Stopwatch.GetTimestamp();
        var rate = MediaTimeline.NormalizePlaybackRate(pb.PlaybackRate);
        var elapsedMs = tl.LastUpdatedTime.Year > 2000
            ? (DateTimeOffset.Now - tl.LastUpdatedTime).TotalMilliseconds
            : 0;
        var durMs = (long)Math.Max(0, (tl.EndTime - tl.StartTime).TotalMilliseconds);
        var posMs = MediaTimeline.AdvancePositionMs((long)tl.Position.TotalMilliseconds, elapsedMs, playing, rate, durMs);

        return new MediaSnapshot(
            App: MediaAppName.Friendly(s.SourceAppUserModelId),
            Title: props.Title ?? "",
            Artist: props.Artist ?? "",
            Album: props.AlbumTitle ?? "",
            Playing: playing,
            PosMs: posMs,
            DurMs: durMs,
            ArtId: art.Current is null ? 0 : art.Id,
            CanSeek: pb.Controls.IsPlaybackPositionEnabled,
            PlaybackRate: rate)
        {
            SampledAt = sampledAt, SourceId = s.SourceAppUserModelId,
        };
    }

    // ---------- one app only (the Music player widget): read on request, whatever Now playing follows ----------
    private readonly MediaArtworkCache _appArt = new();
    private readonly SemaphoreSlim _appGate = new(1, 1);
    public AlbumArt? AppArt => _appArt.Current;

    private GlobalSystemMediaTransportControlsSession? Find(string app) =>
        _mgr?.GetSessions().FirstOrDefault(x => PlayerApps.Matches(app, x.SourceAppUserModelId));

    public async Task<MediaSnapshot?> ReadApp(string app, CancellationToken ct = default)
    {
        await _appGate.WaitAsync(ct);
        try
        {
            if (Find(app) is { } s) return await Read(s, _appArt, 0, ct);
            _appArt.Clear();
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogDebug("player {App}: {Msg}", app, ex.Message);
            return null;
        }
        finally { _appGate.Release(); }
    }

    /// <summary>Play/pause, next, previous or seek on that app alone; false when it has no session.</summary>
    public async Task<bool> ControlApp(string app, string action, long? ms) => Find(app) is { } s && await Run(s, action, ms);

    private static async Task<bool> Run(GlobalSystemMediaTransportControlsSession s, string action, long? ms) => action switch
    {
        "playpause" => await s.TryTogglePlayPauseAsync(),
        "next" => await s.TrySkipNextAsync(),
        "prev" => await s.TrySkipPreviousAsync(),
        "seek" when ms is { } m => await s.TryChangePlaybackPositionAsync(TimeSpan.FromMilliseconds(m).Ticks),
        _ => false,
    };

    public async Task<bool> Control(string action, long? ms)
    {
        var s = _control;
        if (s is null)
        {
            // No session: send the media key instead (wakes up Spotify, for example).
            if (action == "playpause") { Keys.Tap(Keys.VK_MEDIA_PLAY_PAUSE); return true; }
            return false;
        }
        var ok = await Run(s, action, ms);
        try { await Poll(); } catch { }
        return ok;
    }

    public async Task<bool> PauseAsync()
    {
        var s = _control;
        if (s is null || s.GetPlaybackInfo().PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            return false;
        var ok = await s.TryPauseAsync();
        try { await Poll(); } catch { }
        return ok;
    }
}
