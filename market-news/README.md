# Market news on PhoneBox

Put stock-market headlines on your panel with PhoneBox's own **News feeds** widget. The feeds and the tutorial below
work with the **official PhoneBox app**. The numbered layout in the screenshot needs
[this fork's APK](https://github.com/404raishin/phonebox/releases).

![Market News](../docs/fork/market-news.png)

*Sample headlines, not real news.*

## The sources

| Name | What it covers | Address |
|---|---|---|
| CNBC | Economy: Fed, inflation, rates | `https://www.cnbc.com/id/20910258/device/rss/rss.html` |
| WSJ | Markets in general (reading the full article may need a subscription) | `https://feeds.content.dowjones.io/public/rss/RSSMarketsMain` |
| Fed | Official Federal Reserve rate decisions and minutes | `https://www.federalreserve.gov/feeds/press_monetary.xml` |
| Yahoo | News about **your own tickers** (see below) | `https://feeds.finance.yahoo.com/rss/2.0/headline?s=MSFT,AMZN,META&region=US&lang=en-US` |

## Add them to PhoneBox

1. Open **PhoneBox Settings** on your computer.
2. Go to **Widgets & data › News feeds**.
3. Press **Add a feed**. Fill in the three boxes from left to right: a category (for example `Stock News`), a name
   (for example `CNBC`), and the address. Repeat for each source.
4. Go to **Layout › Pages**, pick a page, and under **Add a widget** choose **News feeds**.
5. Click the widget and set its **Title** to `Market News`.
6. Press **Save**.

## News for your own watchlist (Yahoo Finance)

The Yahoo address contains the list of tickers, right after `s=`:

```
https://feeds.finance.yahoo.com/rss/2.0/headline?s=MSFT,AMZN,META&region=US&lang=en-US
```

1. Replace `MSFT,AMZN,META` with your tickers, separated by commas, **with no spaces**.
2. Outside the US, use the ticker as Yahoo Finance writes it, with the market suffix. For example `1155.KL`
   (Malaysia), `0700.HK` (Hong Kong) or `D05.SI` (Singapore).
3. Open the address in your browser first. If you see a list of articles (or XML text), it works.
4. Paste it as the address of your Yahoo feed in **News feeds**, then press **Save**.

This list is separate from PhoneBox's **Stock watchlist**: when you change your watchlist, change the address too.

## Tip: keep the big news visible

The widget sorts by time only, so frequent stock articles push the rarer Fed and economy news out of sight. To avoid
that, use two widgets:

1. In **News feeds**, set the category of CNBC and Fed to `Macro`, and of Yahoo and WSJ to `Stocks`.
2. Add two **News feeds** widgets.
3. In each widget, fill in **Only this category** with `Macro` or `Stocks`.

## Good to know

- Your computer fetches the feeds, at most every 15 minutes, so this is not a breaking-news alert.
- The feeds belong to their publishers and their addresses can change.
- To open an article on your computer by tapping it, turn on **Open articles on the PC when tapped** in the widget.
