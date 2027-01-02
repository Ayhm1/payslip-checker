# Payslip Checker · كاشف نقص الراتب

**[Open the app](https://ayhm1.github.io/payslip-checker/)**

Shift workers in Israel are owed 125% to 200% for overtime, night shifts and rest days. Tap a day in the calendar, enter
your shift, and see at once what it is worth and why. At the end of the month, compare the total with your payslip. Arabic and English. It runs in the browser, and installs on the phone like an app, works offline, and keeps your data on the device.

It is an estimate before tax, not legal advice. Hebrew overtime calculators already exist. This one speaks Arabic, handles a whole
month with weeks that cross into it, and compares the result with the payslip.

- **First open:** choose Arabic or English, enter the hourly pay, and start.
- **Clock:** one tap starts the day, the next one ends it and saves the shift. The Android app has a home screen widget that
  does the same without opening the app, and shows the month's pay and when overtime starts.
- **Next step:** under the clock the app asks one thing at most, such as a workday with nothing saved, or last month's payslip. It sends
  no notifications.
- **Repeat:** save the same shift on many days at once.
- **Reader:** choose a photo or PDF of a payslip or an hours sheet. It is read on the phone and never uploaded.
- **Letter:** if the payslip is short, a message to payroll is ready in Hebrew, with the hours that differ.
- **Deductions:** income tax, national insurance and health insurance are compared with what the 2026 rates give.

## Run it

Needs the .NET 10 SDK.

```
dotnet run --project src/Payslip.App
dotnet test
```

The Android app also needs the Android SDK and `dotnet workload install android`. Then `./build-android.sh` packs the APK.
`tests/android.sh` installs it on an emulator, taps the widget and checks the result. GitHub Actions runs both.

## How it works

| Part | Job |
|---|---|
| `src/Payslip.Core/LaborRules.cs` | The legal numbers, what counts as a night shift, when rest time is |
| `src/Payslip.Core/OvertimeCalculator.cs` | Walks each worked minute and picks its percent |
| `src/Payslip.Core/PayslipComparer.cs` | Compares hours owed with hours on the payslip |
| `src/Payslip.Core/PayslipReader.cs` | Finds hours and deductions in the text of a payslip. Hours count only when hours x rate = amount |
| `src/Payslip.Core/TimesheetReader.cs` | Finds shifts in the text of an hours sheet |
| `src/Payslip.Core/TaxRules.cs` | Expected income tax, national and health insurance |
| `src/Payslip.Core/AppState.cs` | What the app saves, shared by the app and the widget |
| `src/Payslip.Android` | The same app inside an APK with no internet permission, plus the widget |
| `src/Payslip.App` | The phone app, in Arabic and English (Blazor WebAssembly) |

Photos are read with two Tesseract models: Hebrew for the words, English for the numbers, because the Hebrew model misread most
digits in our samples. The samples were invented payslips. Real ones have not been tried, so check what was read.

Rules, sources, assumptions and gaps are in [docs/rules.md](docs/rules.md).

## Privacy and license

What the app keeps and what it promises: [privacy policy and terms](https://ayhm1.github.io/payslip-checker/privacy.html), also inside the app.

© 2026–2027 Ayhm1. You are welcome to read the code. Ask before you use it somewhere else. The libraries and the fonts keep their own
[licenses](https://ayhm1.github.io/payslip-checker/licenses.html).
