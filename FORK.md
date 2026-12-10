# About this fork

An unofficial fork of [ersinkoc/phonebox](https://github.com/ersinkoc/phonebox) (MIT). Only the Stocks widget is changed.

## What is different

- **Price list**: ticker, intraday line, price and change, styled like the exchange-rate widget.
- **Intraday charts**: tiles styled like the CPU / GPU / RAM tiles, with the previous close as a dashed line and a
  fixed market-day time axis.
- **US charts work with the released 0.11.0 agent**: the phone reads the full session itself. Upstream has since fixed
  the same problem in the agent ([#1525](https://github.com/ersinkoc/phonebox/pull/1525)).
- The **Display mode**, **Chart grid** and **Price colours** options work as before.

Changed files: `android/app/src/main/assets/www/widgets/web.js`, `android/app/src/main/assets/www/style.css`,
`tools/ui-tests/stocks.spec.js`, `PRIVACY.md`, `README.md`.

## Installing the APK

The APK in [Releases](https://github.com/404raishin/phonebox/releases) is the official 0.11.0 APK with the two panel
files replaced, signed with a different key.

1. Turn off automatic updates in the PhoneBox settings on the computer.
2. Uninstall the official app: `adb uninstall net.oxog.phonebox.deskpanel` (this clears the app's data on the phone).
3. Install this one: `adb install <downloaded apk>`.

It does not update itself. Use the PC agent of the same version (0.11.0).
