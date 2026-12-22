# Payslip Checker · كاشف نقص الراتب

**[Open the app](https://ayhm1.github.io/payslip-checker/)**

Shift workers in Israel are owed 125% to 200% for overtime, night shifts and rest days. Tap a day in the calendar, enter
your shift, and see at once what it is worth and why. At the end of the month, compare the total with your payslip. Arabic and English. It runs in the browser, and installs on the phone like an app, works offline, and keeps your data on the device.

It is an estimate before tax, not legal advice. Hebrew overtime calculators already exist. This one speaks Arabic, handles a whole
month with weeks that cross into it, and compares the result with the payslip.

## Run it

Needs the .NET 10 SDK.

```
dotnet run --project src/Payslip.App
dotnet test
```

## How it works

| Part | Job |
|---|---|
| `src/Payslip.Core/LaborRules.cs` | The legal numbers, what counts as a night shift, when rest time is |
| `src/Payslip.Core/OvertimeCalculator.cs` | Walks each worked minute and picks its percent |
| `src/Payslip.Core/PayslipComparer.cs` | Compares hours owed with hours on the payslip |
| `src/Payslip.App` | The phone app, in Arabic and English (Blazor WebAssembly) |

Rules, sources, assumptions and gaps are in [docs/rules.md](docs/rules.md).
