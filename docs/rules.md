# Rules used, and where they come from

Private sector only. Source: Kol Zchut guides, read on 22 December 2026. They are guides, not the law itself.
The Ministry of Labor's pages on [hours and overtime][P] and on the [weekly rest][Q], read on 1 January 2027, give the same numbers, with one
difference: their 9 hours for a day in a 5-day week belong to the 45-hour week of the law. With the 42 hours of today it is 8:36.

| Rule | Value | Source |
|---|---|---|
| Weekly base | 42 hours, Sunday to Saturday | [Working day and week][C] |
| Day, 5-day week | 8:36 net, one shortened day of 7:36 | [C] |
| Day, 6-day week | 8:00 net | [C] |
| Day before the weekly rest | at most 7:00 | [C] |
| Night shift | at least 2 hours between 22:00 and 06:00, 7-hour day | [Night shift][B] |
| Overtime | first 2 hours of the day 125%, then 150% | [Overtime][A] |
| Order | daily overtime first, the rest fills the weekly base | [A], [C] |
| Weekly rest | 36 hours, +50%, so 150 / 175 / 200% | [Weekly rest][D] |
| Paid day off | counts toward the weekly base | [C] |
| Minimum wage, adults | 35.40 an hour since April 2026. Under 18 it is lower, and the app only says so | [Minimum wage][F], [National Insurance][O] |
| Payslip | by the 9th day after the pay is due, so by the 9th when a month is paid at its end. An agreement can set another day for hourly workers, so the app says "usually" | [Payslip](https://www.kolzchut.org.il/he/תלוש_שכר), [Pay day](https://www.kolzchut.org.il/he/מועד_תשלום_השכר), read on 2 January 2027 |

Tests named `KolZchut_*` copy the inputs and results of worked examples on these pages.

## Deductions, 2026

Checked on 29 December 2026.

| Rule | Value | Source |
|---|---|---|
| Income tax, monthly | 10% to 7,010; 14% to 10,060; 20% to 19,000; 31% to 25,100; 35% to 46,690; 47% to 60,130; then 50% | [Tax Authority notice][G], [Kol Zchut][H] |
| Credit point | 242 a month. The app starts at 2.25 points | [Tax Authority booklet][I], [H] |
| Pension taken from the pay | 6% of normal pay without overtime, up to the average wage, 13,769. An agreement can give more | [Kol Zchut][E], [National Insurance][J] |
| Pension credit | 35% of the pension paid, counted up to 7% of a salary of up to 9,700 | [I], [Kol Zchut][K] |
| National insurance | 1.04% to 7,703, then 7% up to 51,910 | [National Insurance][L] |
| Health insurance | 3.23% to 7,703, then 5.17% up to 51,910 | [L] |

The tests copy worked examples of [simplecalc](https://simplecalc.co.il/guides/tax-brackets), [findlaw](https://findlaw.co.il/calc/income-tax),
[bizportal](https://www.bizportal.co.il/additives/376/brutto-netto-2026.html), [cpa-dray](https://cpa-dray.com/he/blog/חישוב-שכר-נטו/) and
[Kol Zchut](https://www.kolzchut.org.il/he/חישוב_מס_הכנסה_שנתי_לשכירים).

The estimate looks at one month alone. Tax is really corrected over the year, and benefits such as meals raise the taxed sum.

### 2027

- Income tax and the credit point stay as in 2026: [the law][M] stops their yearly update for 2025 to 2027.
- National insurance, checked again on 1 January 2027: [the page of the rates][L] still shows the limits of 2026. The 1.04% was temporary and ended with
  2026. A draft order of 17 December 2026 extends it to the end of 2027, and it still needs the Knesset's Labor and Welfare Committee. Without it the
  rate is 0.4%, up to 49 a month less. The app was not changed: it goes on with 1.04%.
- The average wage for the pension also changes in January, and the minimum wage in April.
- In months of another year the app says under the amounts that they use 2026 numbers. The numbers of 2025 and earlier are not in the app.
- To update: `TaxRules.cs`, `LaborRules.MinimumWage` with the month named in `SettingsView.razor`, and this page.

## Assumptions we made

- A shift that crosses midnight belongs to the day and week in which it starts. The guides do not say.
- With two shifts in a day, one of them at night, the whole day gets the 7-hour limit. The guides do not say.
- The break is unpaid and falls in the middle of the shift, unless the user says that it is paid. A paid break counts as working time, for overtime too, in every month.
- Rest starts and ends at the same hours every week. The user sets both; the end starts at 36 hours, and a shorter rest shows a warning.
  The rest that was really taken is saved too, but does not change the pay. Real Shabbat entry times move, so Friday-evening pay can be off.
- The rest day can be Friday, Saturday or Sunday. [The ministry][Q] gives Saturday to Jewish workers, and to others the one of the three that is their custom.
- A paid day off counts as one full day of the chosen week type. It is not priced. In a 5-day week with no short day chosen, the first
  day off of the week counts as the short one (7:36), so a day off never creates overtime by itself, and five of them are the full 42 hours.
- A night shift adds the hours that were really worked to the week. The guide calls 7 hours a full day, but does not say that they count as more.
- "The first 2 hours" of overtime start again every day, also when the week is full. One example in [A] gives 200% from the first hour
  on Saturday night, after a full week and a Friday shift that already had 4 hours in the rest. It does not say why. We give 175% for
  the first 2 hours there, so the result can be lower than the example.
- The hour at which overtime starts is told in advance with the break the shift would be saved with: none under 6 hours, and from there on
  that of the latest long shift, 30 minutes if there was none. A shift that becomes a night shift only at midnight has its overtime from
  the 7th hour on, but only if it lasts until midnight, so midnight is told.
  The money on the running clock takes the same break off from the sixth hour, so it equals what is saved when the shift ends.
- A shift is as long as the two hours on the clock say. On a night when the clocks change that is an hour off, so the app says it when it saves
  the shift, and the person moves the end.
- A shift that has not ended yet is a plan. It is shown apart and is not in the month total or the payslip check.

## Not covered

Public sector, hotels, entertainment halls, sector agreements (some pay a night premium), holidays, monthly salaried workers,
managers and others excluded from the law, travel, clock-change nights.
Workers on a second or third shift in a production plant can get [15% of that pay off the income tax][N], up to 1,045 a month in 2026. The app does not count it.

[A]: https://www.kolzchut.org.il/he/גמול_עבור_שעות_נוספות
[B]: https://www.kolzchut.org.il/he/עבודה_במשמרת_לילה
[C]: https://www.kolzchut.org.il/he/יום_עבודה_ושבוע_עבודה
[D]: https://www.kolzchut.org.il/he/תגמול_עבור_העסקה_ביום_המנוחה
[E]: https://www.kolzchut.org.il/he/חובת_ביטוח_פנסיוני_לעובדים
[F]: https://www.kolzchut.org.il/he/שכר_מינימום
[G]: https://www.gov.il/BlobFolder/dynamiccollectorresultitem/employers-info-300326-1/he/IncomeTax_IncomeTaxEmployersInfo_employers-info-300326-1.pdf
[H]: https://www.kolzchut.org.il/he/מדרגות_מס_הכנסה
[I]: https://www.capitax.co.il/Attachments/15042026.pdf
[J]: https://www.btl.gov.il/Publications/benefits_update/Documents/hozerkizba2026.pdf
[K]: https://www.kolzchut.org.il/he/זיכוי_ממס_הכנסה_בגין_הפרשות_לביטוח_פנסיוני
[L]: https://www.btl.gov.il/Insurance/Rates/Pages/לעובדים%20שכירים.aspx
[M]: https://fs.knesset.gov.il/25/law/25_lsr_5396578.pdf
[N]: https://www.kolzchut.org.il/he/זיכוי_ממס_הכנסה_לעובדים_במשמרות_בתעשייה
[O]: https://www.btl.gov.il/Mediniyut/GeneralData/Pages/שכר%20מינימום.aspx
[P]: https://www.gov.il/he/pages/overtime-and-extra-hours
[Q]: https://www.gov.il/he/pages/weekends-and-holidays
