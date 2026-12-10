# PhoneBox: Stocks and News redesign (unofficial fork)

**This is not the original PhoneBox.** The original project, with its documentation, features and official downloads,
is [ersinkoc/phonebox](https://github.com/ersinkoc/phonebox). This fork only changes the **Stocks** and **News feeds** widgets.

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

### News feeds

![Market News](docs/fork/market-news.png)

- Laid out like PhoneBox's Hacker News widget: numbered rows, with the source and age underneath
- Shows when the feeds were last updated
- The title is no longer cut off by the card's rounded corner
- Scrolling stops on a whole row

**[Market news sources and a Yahoo Finance watchlist tutorial](market-news/)** (works with the official app too).

*Sample headlines, not real news.*

## Keep the official app: Custom HTML version

Don't want to replace the app? The same Stocks design also comes as a **Custom HTML** widget that you paste into the official
PhoneBox. **[Tutorial and code](custom-html/)** (US tickers only).

## Install the APK

Get the APK from [Releases](https://github.com/404raishin/phonebox/releases). It is the official 0.11.0 app with only
the Stocks and News feeds widgets changed, signed with a different key.

1. Install the official PhoneBox 0.11.0 on your computer first, from the
   [original project](https://github.com/ersinkoc/phonebox).
2. Turn off automatic updates in its settings.
3. Remove the official phone app (this clears its data on the phone): `adb uninstall net.oxog.phonebox.deskpanel`
4. Install this one: `adb install PhoneBox-0.11.0-stocks-news.apk`

If you already have an earlier APK from this fork, skip step 3 and run `adb install -r PhoneBox-0.11.0-stocks-news.apk`.

This build does not update itself.

## PC program for the Live preview (optional, Windows x64)

The **Live preview** in PhoneBox Settings is drawn by the program on your computer, so with only the APK it still shows
the original widgets. To make it match, replace that program with this fork's build
(`PhoneBoxAgent-0.11.0-stocks-news-win-x64.zip` in [Releases](https://github.com/404raishin/phonebox/releases)):

1. Install the official PhoneBox 0.11.0 first and keep automatic updates off.
2. Quit PhoneBox from its tray icon.
3. Open `%LOCALAPPDATA%\PhoneBox\app` and copy `PhoneBoxAgent.exe` somewhere safe, so you can go back.
4. Copy `PhoneBoxAgent.exe` from the zip into that folder, then start PhoneBox again.

> [!WARNING]
> **Windows will warn you about this program.** It is not code-signed, so you may see "Windows protected your PC" or an
> unknown publisher message. If you trust this fork, click **More info**, then **Run anyway**. If you do not, skip this
> step: the phone app works with the official PC program.

To check your download, run this in PowerShell and compare the result with `SHA256SUMS.txt`:

```powershell
Get-FileHash PhoneBoxAgent-0.11.0-stocks-news-win-x64.zip
```

This is the official 0.11.0 source built with only the two widgets changed. A PhoneBox update replaces it with the
official program.

## AI quotas without opening a CLI

**[Setup for Codex, Antigravity and Claude](claude-token/)** (Windows, works with the official app too). Includes an
experimental script that renews Claude Code's sign-in so you should not have to open the CLI yourself; renewal after
expiry is not yet confirmed.

## License

MIT, same as the original. See [LICENSE](LICENSE).
