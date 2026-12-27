# Rules used, and where they come from

Private sector only. Source: Kol Zchut guides, read on 22 December 2026. They are guides, not the law itself.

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
| Minimum wage, adults | 35.40 an hour since April 2026. Under 18 it is lower, and the app only says so | [Minimum wage][F] |

Tests named `KolZchut_*` copy the inputs and results of worked examples on these pages.

## Deductions, 2026

| Rule | Value |
|---|---|
| Income tax, monthly | 10% to 7,010; 14% to 10,060; 20% to 19,000; 31% to 25,100; 35% to 46,690; 47% to 60,130; then 50% |
| Credit point | 242 a month. The app starts at 2.25 points |
| Pension taken from the pay | 6% of normal pay without overtime, up to 13,769 ([Kol Zchut][E]). An agreement can give more |
| Pension credit | 35% of the pension paid, counted up to 7% of a salary of up to 9,700 |
| National insurance | 1.04% to 7,703, then 7% up to 51,910 |
| Health insurance | 3.23% to 7,703, then 5.17% up to 51,910 |

Sources are Israeli calculators and accountants, not the Tax Authority: [simplecalc](https://simplecalc.co.il/guides/tax-brackets),
[findlaw](https://findlaw.co.il/calc/income-tax), [bizportal](https://www.bizportal.co.il/additives/3176/nw-tax.html),
[adircpa](https://adircpa.com/numbers/bituach-leumi-rates). The tests copy their worked examples.

The estimate looks at one month alone. Tax is really corrected over the year, and benefits such as meals raise the taxed sum.

## Assumptions we made

- A shift that crosses midnight belongs to the day and week in which it starts. The guides do not say.
- With two shifts in a day, one of them at night, the whole day gets the 7-hour limit. The guides do not say.
- The break is unpaid and falls in the middle of the shift.
- Rest starts and ends at the same hours every week. The user sets both; the end starts at 36 hours, and a shorter rest shows a warning.
  The rest that was really taken is saved too, but does not change the pay. Real Shabbat entry times move, so Friday-evening pay can be off.
- The rest day can be Friday, Saturday or Sunday, for workers of different faiths. The guides we read do not list the days.
- A paid day off counts as one full day of the chosen week type. It is not priced. In a 5-day week with no short day chosen it counts as
  the short one (7:36), so a day off never creates overtime by itself.
- The hour at which overtime starts is told in advance with the break of the latest long shift, 30 minutes if there was none.
- A shift that has not ended yet is a plan. It is shown apart and is not in the month total or the payslip check.

## Not covered

Public sector, hotels, entertainment halls, sector agreements (some pay a night premium), holidays, monthly salaried workers,
managers and others excluded from the law, travel, clock-change nights.

[A]: https://www.kolzchut.org.il/he/גמול_עבור_שעות_נוספות
[B]: https://www.kolzchut.org.il/he/עבודה_במשמרת_לילה
[C]: https://www.kolzchut.org.il/he/יום_עבודה_ושבוע_עבודה
[D]: https://www.kolzchut.org.il/he/תגמול_עבור_העסקה_ביום_המנוחה
[E]: https://www.kolzchut.org.il/he/חובת_ביטוח_פנסיוני_לעובדים
[F]: https://www.kolzchut.org.il/he/שכר_מינימום
