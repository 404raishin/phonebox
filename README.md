# PhoneBox: Stocks, News, Token Monitor and Music player (unofficial fork)

**This is not the original PhoneBox.** The original project, with its documentation, features and official downloads,
is [ersinkoc/phonebox](https://github.com/ersinkoc/phonebox). This fork changes the **Stocks** and **News feeds** widgets,
adds US extended-hours prices to Stocks, and adds **Token Monitor** and **Music player** (Spotify) widgets.

## What I changed

### Price list

![Price list](docs/fork/price-list.png)

- Shows the ticker, an intraday line, the price and the change in one row
- Rows fill the whole card
- Styled like PhoneBox's exchange-rate widget

### Intraday charts

![Intraday charts](docs/fork/intraday-charts.png)

- Tiles styled like PhoneBox's CPU / GPU / RAM tiles
- The dashed line is the previous close
- The time axis covers the whole market day

*Screenshots use sample tickers.*

### Fix

US intraday charts showed "Rates unavailable" with PhoneBox 0.11.0. They now draw: the phone reads the full session
from Tencent's feed itself (see [PRIVACY.md](PRIVACY.md)). The original project has since fixed this its own way
([#1525](https://github.com/ersinkoc/phonebox/pull/1525)).

The **Display mode**, **Chart grid** and **Price colours** settings work as before.

### US pre-market, post-market and overnight prices

![Pre-market in the price list](docs/fork/extended-list.png)

![Pre-market on chart tiles](docs/fork/extended-charts.png)

*Pre-market, sample tickers.*

Outside regular hours, US rows show the latest extended-hours price, a line for that session, and the change from the last
regular close, with a tag next to it. Sessions follow the traditional New York times:

| Tag | New York time | Source |
| --- | --- | --- |
| `PRE` | 04:00 to 09:30, Monday to Friday | Yahoo Finance |
| `POST` | 16:00 to 20:00, Monday to Friday | Yahoo Finance |
| `24H` | 20:00 to 04:00, Sunday to Thursday nights | Nasdaq |

- **Needs this fork's PC program** (below). With the official program the rows simply show the regular close.
- Regular hours, other markets and weekends look as before. A row also shows the close until its session has traded
  (Nasdaq's overnight trading starts at 21:00).
- Both sources are free, unofficial endpoints. If one stops answering, the row goes back to the close.
- The Custom HTML version does not have this.

### News feeds

![Market News](docs/fork/market-news.png)

- Laid out like PhoneBox's Hacker News widget: numbered rows, with the source and age underneath
- Shows when the feeds were last updated
- The title is no longer cut off by the card's rounded corner
- Scrolling stops on a whole row

**[Market news sources and a Yahoo Finance watchlist tutorial](market-news/)** (works with the official app too).

*Sample headlines, not real news.*

## Token Monitor widget

![Token Monitor](docs/fork/token-monitor.png)

*Made-up numbers.*

Shows the data of [Javis603/token-monitor](https://github.com/Javis603/token-monitor) (MIT) on the phone: tokens and cost for
today, this month or all time, the top models, and what is left of each AI limit. It is an ordinary widget: add it from
**Layout › Pages › Add a widget › Token Monitor**, or leave it out. The AI Quota widget stays as it was.

- Install and run Token Monitor on the same computer. Turn on its launch-at-login setting so the numbers keep updating
  after a restart.
- The PC program reads Token Monitor's local file (`%APPDATA%\Token Monitor\hub-devices.json`). No server, key or extra
  script. Account names and e-mail addresses are not sent to the phone.
- If Token Monitor syncs several computers into that file, their totals are added together.
- **Needs this fork's PC program** (below). Tried on Windows only.
- The file is Token Monitor's own format, so an update of Token Monitor could break the widget.

## Music player widget (Spotify)

The **Now playing** widget's design, pinned to the Spotify desktop app: a video in your browser or another player never
takes it over. Add it from **Layout › Pages › Add a widget › Music player**. Now playing stays as it was.

- Cover, title, artist, position, previous / play / next, and Spotify's own volume (not the computer's master volume).
- The volume slider is hidden when the widget is narrow, as in Now playing.
- No Spotify account link or API key: it uses the Windows media controls.
- Spotify in a browser tab counts as the browser, so it is not shown. Other music apps are not supported yet.
- **Needs this fork's PC program** (below). Windows only.
- Not fully checked: unmuting with the speaker button on the phone. Previous, next and seeking were not tried on the phone.

## When a widget is too small

**Stocks** (list and charts) and **Token Monitor** no longer squash or cut off their content when you resize them:

- Swipe up and down inside the widget. A swipe stops on a whole row or card.
- It also moves to the next screenful every 8 seconds, and waits 20 seconds after you touch it.
- Change the time with the widget option **Next screen every (seconds, 0 = off)**.
- A small Token Monitor widget shows one card at a time. A small chart grid shows fewer, readable tiles per screen.

## Keep the official app: Custom HTML version

Don't want to replace the app? The same Stocks design also comes as a **Custom HTML** widget that you paste into the official
PhoneBox. **[Tutorial and code](custom-html/)** (US tickers only).

## Install the APK

Get the APK from [Releases](https://github.com/404raishin/phonebox/releases). It is the official 0.11.0 app with the
Stocks and News feeds widgets changed and the Token Monitor and Music player widgets added, signed with a different key.

1. Install the official PhoneBox 0.11.0 on your computer first, from the
   [original project](https://github.com/ersinkoc/phonebox).
2. Turn off automatic updates in its settings.
3. Remove the official phone app (this clears its data on the phone): `adb uninstall net.oxog.phonebox.deskpanel`
4. Install this one: `adb install PhoneBox-0.11.0-music-player.apk`

If you already have an earlier APK from this fork, skip step 3 and run `adb install -r PhoneBox-0.11.0-music-player.apk`.

This build does not update itself.

## PC program (Windows x64)

You need this for the Token Monitor and Music player widgets and for the pre-market, post-market and overnight prices. It also makes the **Live preview** in PhoneBox
Settings match the phone. Replace the program on your computer with this fork's build
(`PhoneBoxAgent-0.11.0-music-player-win-x64.zip` in [Releases](https://github.com/404raishin/phonebox/releases)):

1. Install the official PhoneBox 0.11.0 first and keep automatic updates off.
2. Quit PhoneBox from its tray icon.
3. Open `%LOCALAPPDATA%\PhoneBox\app` and copy `PhoneBoxAgent.exe` somewhere safe, so you can go back.
4. Copy `PhoneBoxAgent.exe` from the zip into that folder, then start PhoneBox again.

> [!WARNING]
> **Windows will warn you about this program.** It is not code-signed, so you may see "Windows protected your PC" or an
> unknown publisher message. If you trust this fork, click **More info**, then **Run anyway**. If you do not, skip this
> step: the phone app works with the official PC program, without the extended-hours prices, Token Monitor and Music player.

To check your download, run this in PowerShell and compare the result with `SHA256SUMS.txt`:

```powershell
Get-FileHash PhoneBoxAgent-0.11.0-music-player-win-x64.zip
```

This is the official 0.11.0 source built with the widget changes above, the extended-hours prices, and a shorter wait after a failed Antigravity
quota read (3 minutes instead of 30, unless `agy` asks you to sign in). A PhoneBox update replaces it with the official
program.

## AI quotas without opening a CLI

**[Setup for Codex, Antigravity and Claude](claude-token/)** (Windows, works with the official app too). Includes an
experimental script that renews Claude Code's sign-in so you should not have to open the CLI yourself; renewal after
expiry is not yet confirmed.

## License

MIT, same as the original. See [LICENSE](LICENSE).
