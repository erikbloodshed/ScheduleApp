# 0019. Usual payroll lines are entered at the first look at a period

**Status:** Accepted 2026-12-29. ScheduleApp's own.

## Decision

- Working out a payroll enters each employee's usual lines for the period (contributions, premium pay, allowance, cash
  advance), as the earlier app did. That's why it's a POST, and it's done for someone who may only view payroll too:
  otherwise two people would see two net pays.
- A line follows the employee's usual amount until someone types over it. From then on it's left alone.
- No change is told of for it, as every screen would work out the same lines.
