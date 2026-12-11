namespace PhoneBox.Agent;

/// <summary>
/// The music apps the Music player widget can follow. To add one, add it here, to the widget's "app" choices in
/// widgets.json and to APPS in widgets/music-player.js.
/// </summary>
internal static class PlayerApps
{
    // the widget's "app" option -> a word every Windows app id of that app contains
    private static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal) { ["spotify"] = "spotify" };

    public static bool Known(string? app) => app is not null && Words.ContainsKey(app);

    /// <summary>Whether a media session's app id belongs to the app: its own program, not a web player in a browser.</summary>
    public static bool Matches(string app, string sourceId) =>
        Words.TryGetValue(app, out var word) && sourceId.Contains(word, StringComparison.OrdinalIgnoreCase);
}
