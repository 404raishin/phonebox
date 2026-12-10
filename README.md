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

## License

MIT, same as the original. See [LICENSE](LICENSE).
