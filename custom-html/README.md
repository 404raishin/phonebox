# Stocks as a Custom HTML widget

Use this if you want the new look but want to **keep the official PhoneBox app**. Nothing to build or reinstall, and it
stays when PhoneBox updates.

Pick a version. Each file is a complete widget.

| Price list | Intraday charts |
|---|---|
| ![Price list](../docs/fork/price-list.png) | ![Intraday charts](../docs/fork/intraday-charts.png) |
| [**price-list.html**](price-list.html) | [**intraday-charts.html**](intraday-charts.html) |
| Turn **No card background** off | Turn **No card background** on |

## Add it to PhoneBox

1. Open [price-list.html](price-list.html) or [intraday-charts.html](intraday-charts.html) and copy the whole file (the copy button is at the top right of the code).
2. Open **PhoneBox Settings** on your computer.
3. Go to **Layout › Pages** and pick the page you want.
4. Under **Add a widget**, choose **Custom HTML** (in *Web & data*).
5. Click the new widget on the page to edit it, and replace everything in the **HTML** box with what you copied.
6. Turn **No card background** on for intraday charts. Leave it off for the price list.
7. Set **Width** to `8` and **Height** to `6`, or any size you like. If you had the built-in Stocks widget there,
   remove it first to make room.
8. Press **Save**. The phone updates by itself.

## Change the tickers or colours

Edit these lines near the top of the script, in the same HTML box, then press **Save**:

```js
const SYMBOLS = ['MSFT', 'AMZN', 'META', 'TSLA', 'AMD', 'NFLX', 'SPY', 'DIA'];   // US tickers only
const UP = '#4ade80', DOWN = '#f87171';   // swap them for red-on-rise
```

Eight tickers fit the 8 × 6 size best. To have both views, add two widgets on different pages.

## Good to know

- **US tickers only.**
- The **Stock watchlist** in PhoneBox settings does not affect this widget. The tickers are in the code.
- The phone needs internet access: it asks Tencent's quote feed (`qt.gtimg.cn` and `web.ifzq.gtimg.cn`) directly, so
  Tencent sees the tickers you list.
- Outside market hours it shows the last session.
- A dimmed tile means the latest data could not be fetched.
