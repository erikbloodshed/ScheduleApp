# Payroll Policy

Every pay rule ScheduleApp applies, written down so it can be checked against how
the company actually pays people. **Part 1** is what the app does today. **Part 2**
is where that still diverges from Philippine labor law.

`src/ScheduleApp.ApplicationCore/Payroll/PayrollCalculator.cs` is the authority for Part 1: where this document and that file
disagree, the file wins, and this document is to be put right.

---

# Part 1 — Current policy

## 1.1 What payroll is computed from

Per employee, per period, from three inputs: the period's attendance summaries
(one row per scheduled day, or one per segment for a split shift), the period's
manually-entered adjustment rows, and the company holiday list.

The computation is pure and stateless — re-run from scratch every time a payroll
is opened. Nothing about the result is stored except the adjustment rows
(1.9).

| Section | Lines |
|---|---|
| Computed Gross Pay | Basic Pay, Overtime, Night Diff, *(Rest Day Pay — only if eligible)* |
| Gross Pay adjustments | Premium Pay, Allowance, Incentive |
| Computed Deductions | Undertime |
| Deduction adjustments | SSS, PhilHealth, Pag-IBIG, Cash Advance, Charges |

**Net Pay** = Total Gross Pay − Total Deductions, rounded to the nearest
`NetPayRoundingMultiple` (default ₱0.01, i.e. effectively no rounding).

## 1.2 Pay types

Every employee is either **Daily-rated** or **Monthly-rated**. This affects only
Basic Pay; every other line behaves identically for both.

**Daily-rated.** Basic Pay is a flat `DailyRate` for each credited day.

```
hourly rate = DailyRate ÷ StandardHoursPerDay        (default 8)
```

**Monthly-rated.** Basic Pay is `effectiveDailyRate` times a day count —
`basicPayDays` — the same "rate × days present" shape as Daily-rated above, just
with a per-period rate instead of a fixed one:

```
divisor             = 15 − (rest days falling in the period's first 15 calendar days)
effectiveDailyRate  = (MonthlyRate ÷ 2) ÷ divisor
hourly rate         = effectiveDailyRate ÷ StandardHoursPerDay

basicPayDays = divisor
             − (uncredited days inside the first 15)
             + (credited days beyond the first 15)

Basic Pay = effectiveDailyRate × basicPayDays
```

Three company decisions are baked into `basicPayDays`:

- The divisor always assumes a **nominal 15-day period**, never the period's real
  calendar length. In a 16-day second half (Aug 16–31), day 31 sits outside the
  nominal window and never affects the divisor.
- A day worked **beyond** the nominal 15 still earns a prorated extra day's pay
  (`basicPayDays` gains one), rather than being treated as free work the flat
  salary already covers.
- An **uncredited** day beyond the nominal 15 is neutral — it forfeits that day's
  bonus but does not additionally subtract from `basicPayDays`.

One consequence worth being explicit about: a period genuinely **shorter** than 15
real days (every month's short second half, e.g. Feb 16–28) still prices as if it
were the full nominal 15 — the days beyond the real period's end that never
happened are simply never counted against `basicPayDays` either way, the same
"forfeits the bonus, doesn't subtract" neutrality an excess-window absence gets.
A perfectly-attended 13-real-day February half reads "Basic Pay (14D)", not
"Basic Pay (13D)" — the label is `basicPayDays`, not a literal count of calendar
days that occurred.

Rest days are excluded from `basicPayDays` entirely: a rest day is neither an
absence nor a credited workday, so it only ever reduces the divisor.

The label is `Basic Pay (ND)` for both employee types now, N being `basicPayDays`
(Daily-rated) or the count above (Monthly-rated) — it used to read `Basic Pay
(Semi-Monthly[, XD deducted][, YD excess])` for Monthly-rated, spelling out the
subtract/add mechanics instead of the day count they netted out to.

## 1.3 Which days count as paid

| Day status | Credited (pays Basic Pay) |
|---|---|
| Complete | Yes |
| Official Business | Yes |
| Leave — paid | Yes |
| Leave — unpaid | No |
| Absent | No |
| Partial (an unpaired punch) | **No** |
| Rest Day | No — priced by Rest Day Pay instead |

A **Partial** day pays nothing: an odd unpaired punch means the day's hours can't
be established reliably, so it isn't credited as a work day at all.

Basic Pay is per *day*, never per hour — a day scheduled for 9 hours and a day
scheduled for 10 hours pay the same Basic Pay.

**Unscheduled days** (a calendar day with no schedule row at all) are counted and
surfaced as a caution, but don't deduct. For a Monthly-rated employee this is an
overpayment risk: a genuine day off left unscheduled instead of marked Rest Day
neither reduces the divisor nor deducts.

## 1.4 Overtime

```
Overtime pay = hourly rate × hours × (1 + overtime premium)
```

Default premium **25%** (so 125%). The premium is skipped entirely — paying
straight time — when the day's "apply rate %" toggle is off. Eligibility is
decided upstream in attendance; an ineligible day arrives with zero overtime
hours.

Rate resolution: per-day override → else company default.

Overtime is **never computed on a rest day**. Rest-day hours past the scheduled
window extend worked hours instead, and are priced by the rest-day tiers below.

## 1.5 Rest Day Pay

Applies when a day is scheduled as **Rest Day** *and* a duty was actually
recognised — a schedule window was pre-set for it, and both a clock-in and a
clock-out were matched. A rest day with no pre-set schedule pays nothing no matter
what was punched; a rest day with only one side of the pair matched also pays
nothing.

Two tiers, following Philippine labor law:

```
rest day rate = hourly rate × (1 + rest day premium)

first StandardHoursPerDay hours : rest day rate × hours
hours beyond that               : rest day rate × (1 + rest day OT premium) × hours
```

At the defaults (30% and 30%) that is **130%** for the first eight hours and
**169%** beyond. Note the second tier **compounds** — `1.30 × 1.30` — rather than
adding the two premiums to reach 160%.

**Where the premium comes from:**

| | |
|---|---|
| `Employee.RestDayWorkPremiumPercentage` | This employee's override. Blank (null) = inherit. |
| `PayrollPolicy.RestDayPremiumPercentage` | Company default, `0.30`. Set in Settings → Payroll. |

Blank and `0` mean different things: blank inherits the company's 30%, an explicit
`0` means this employee is deliberately paid straight time for rest day work.

`RestDayOvertimeRatePercentage` is global only — no per-employee or per-day
override — because a rest day never produces `AttendanceSummary.OvertimeHours` in
the first place. The split is made in Payroll, not Attendance, so there is nothing
for a per-day overtime override to attach to.

The line shows the split when there is one — `Rest Day Pay (8.00H + 3.00H OT)` —
so both tiers can be multiplied back out by hand from what's printed.

**Two separate gates:**

- `QualifiesForRestDayPay` (default **off**) — an opt-in benefit. When off, the
  Rest Day Pay line is omitted from the payslip entirely rather than shown at
  ₱0.00, and "Scheduled duty" is disabled for that employee.
- `RestDayWorkPremiumPercentage` — how much, once eligible.

Rest Day Pay is **additional to**, not a substitute for, Basic Pay: a worked rest
day still reduces the Monthly divisor exactly like an unworked one.

## 1.6 Night differential

```
Night diff pay = base rate for the day × night hours × premium
```

Default premium **10%**. Night hours are those falling between 22:00 and 06:00.
There is no "apply rate %" toggle — once eligible, the premium always applies.

The **base rate depends on the day**: on a rest day it is the 130% rest-day rate,
not the plain hourly rate. So night hours on a rest day earn 10% of 130%.

All night hours on a rest day use the **first-tier** rate, even on a day that ran
past eight hours. Attendance records only a *total* night-hours figure, with
nothing saying which of those hours fell past the eighth, so there is nothing to
allocate against; one flat rule that never over-pays beats a guess.

Rate resolution: per-day override → else company default.

## 1.7 Undertime

```
Undertime deduction = hourly rate × shortfall hours
```

No premium and no override — always the plain hourly rate. A period's undertime
can be marked **"disregarded"**, which leaves the line visible with its real
computed figure but excludes it from the deductions total.

An employee can also be marked **`ExemptFromUndertimeDeduction`** (Employees → Payroll, "No undertime deduction", off by
default), for someone whose day doesn't need to be *completed* to earn full pay, only *exceeded* to earn overtime. Their
payslip then has no Undertime line at all. Overtime is unaffected.

Pairs naturally with **`Employee.DefaultWorkTimeHours`** (Employees →
Attendance, blank = company default), a per-employee starting suggestion for
Edit Schedule's Work Time field — not a runtime resolution tier the way the
buffer defaults are (Work Time is a required, concrete value once a day is saved),
just what a brand-new entry starts showing for this employee, in place of the
company-wide default, so scheduling someone whose normal day is genuinely shorter
doesn't mean re-typing that number by hand every time.

## 1.8 Holiday Pay

By the Labor Code (Articles 93 and 94), its implementing rules (Book III, Rules III and IV), and the rate table of DOLE's
Handbook on Workers' Statutory Monetary Benefits. Each date on the Holidays screen is a **Regular Holiday** or a **Special Day**
(a special *non-working* one). A special *working* day pays as any other day, so it isn't listed.

**Worked**, the whole day comes to:

| Day | First 8 hours | Overtime | Night hours |
|---|---|---|---|
| Ordinary day | 100% | 125% | + 10% of 100% |
| Rest day | 130% | 169% | + 10% of 130% |
| Special day | 130% | 169% | + 10% of 130% |
| Special day on a rest day | 150% | 195% | + 10% of 150% |
| Regular holiday | 200% | 260% | + 10% of 200% |
| Regular holiday on a rest day | 260% | 338% | + 10% of 260% |

Basic Pay, Overtime, Night Diff and Rest Day Pay are worked out as on any day, and Holiday Pay is the rest of that figure. The
150% is the law's own number, not 130% twice. An overtime premium set on the day itself is that day's on a holiday too, and so
is having none.

**Not worked**:

| | Regular holiday | Special day |
|---|---|---|
| Paid by the day | A day's pay, if present or on paid leave on the workday before | Nothing: no work, no pay |
| Paid by the month | A day's pay | What basic pay took off for the day, as the salary covers it |
| Business, or paid leave | Nothing more: basic pay pays the day | The same |

- **The workday before** passes over rest days, days with no schedule and holidays not worked, up to 14 days back, into the
  period before if need be. Of two holidays in a row, such as Maundy Thursday and Good Friday, both then hang on the day before the
  first, and working the first earns the second. A day with a punch missing counts as present.
- A day not worked is paid at 100%, whatever the premium: the premium is for the work.
- By the month, a regular holiday on an unworked rest day, or on the 31st, still pays a day more. The law doesn't ask for it;
  it's what the company already gave.

| Premium | Default | Where |
|---|---|---|
| Regular holiday | 100% | Settings → Payroll; an employee's own in Employees |
| Special day | 30% | Settings → Payroll |
| Special day on a rest day | 50% | Settings → Payroll |
| Overtime on a rest day or a holiday | 30% | Settings → Payroll |

Holiday Pay isn't a line of its own: the **Premium Pay** line starts from it, and someone may type over it. An employee without
`QualifiesForPremiumPay` has no such line, so gets none of it. The law exempts few (managers, and field staff whose hours
aren't supervised), so the Payroll screen warns of anyone it's left out for.

## 1.9 Adjustments

Eight manually-entered categories, in two shapes:

- **Single value** (one amount per employee/period, edited inline): Premium Pay,
  Allowance, SSS, PhilHealth, Pag-IBIG, Cash Advance.
- **Itemised** (any number of description + amount rows): Incentive, Charges.

Premium Pay, Allowance and Cash Advance carry an employee-level default seeded
automatically each period, including an explicit ₱0.00 row when the default is
zero. SSS/PhilHealth/Pag-IBIG seed only when their default is non-zero — a zero
there means "not enrolled", not "zero this period".

SSS is withheld in the period that has the month's end in it, PhilHealth and Pag-IBIG in the
one that has its start; the other period's line is ₱0.00. An amount someone typed is never
changed by any of this.

## 1.10 Rounding

- **Money**: 2 decimals, ties away from zero. Applied once to each final summed
  line — never to an intermediate per-day figure.
- **Hours**: rounded to 2 decimals **per day, before** being used for anything, so
  the hours printed on a line multiplied by the rate printed next to it always
  reproduce the peso amount shown. Each day loses up to ~18 seconds to rounding.
- **Net Pay**: rounded to the nearest `NetPayRoundingMultiple` after gross and
  deductions are totalled. Individual lines always foot exactly to the untouched
  totals.

Each line's displayed rate is derived as `amount ÷ hours` rather than recomputed,
so a period mixing several per-day override rates still shows a rate that
multiplies out correctly.

Pay is worked out in decimal numbers throughout, so a figure that lies exactly on half a centavo goes up, as the first rule
says. The earlier app used binary fractions for hours, which could put such a figure just under the half and round it down.

A rate that never ends, such as ₱15,000 ÷ 13 ÷ 8, is still cut off somewhere: an 8.5-hour rest day at that rate comes to
₱1,621.87, a hair under the half.

## 1.11 Where each number is configured

| Setting | Default | Configured in |
|---|---|---|
| Standard hours per day | 8 | Settings → Payroll |
| Overtime premium | 25% | Settings → Payroll; per-day override in Edit Schedule |
| Night diff premium | 10% | Settings → Payroll; per-day override in Edit Schedule |
| **Rest day premium** | **30%** | Settings → Payroll; **per-employee override** in Employees |
| **Rest day OT premium** | **30%** | Settings → Payroll |
| Night diff window | 22:00–06:00 | Settings → Attendance |
| Net pay rounding | ₱0.01 | Settings → Payroll |
| **Regular holiday premium** | **100%** (one extra day) | Settings → Payroll; **per-employee override** in Employees |
| **Special day premium** | **30%**, and **50%** on a rest day | Settings → Payroll |
| Pay type, daily/monthly rate | — | Employees → Payroll |
| **Default work time (hours)** | **10** | Settings → Attendance; **per-employee suggestion** in Employees (a scheduling starting point, not a resolved rate) |

Eligibility flags, all per employee: `QualifiesForOvertime` (default **on**),
`QualifiesForNightDiff` (default **on**), `QualifiesForRestDayPay` (default
**off**), `QualifiesForPremiumPay`, `DefaultLeaveIsPaid` (default unpaid),
`ExemptFromUndertimeDeduction` (default **off** — see §1.7).

---

# Part 2 — Remaining gaps vs Philippine labor law

| # | Rule | Today | Should be |
|---|---|---|---|
| 1 | Night hours that are overtime | 10% of the day's first-8-hours rate: 135% on an ordinary day | 10% of the overtime rate: 137.5% |
| 2 | Two regular holidays on one date | Paid as one | 300% worked, 200% not. Type over Premium Pay |
| 3 | Official Business on a holiday | Basic pay alone | If it counts as work, the holiday's rate |

The first needs the attendance to say which of the night's hours were overtime.
