# ScheduleApp User Manual

## 1. Key ideas

- **The schedule comes first.** A punch counts only for a day that's scheduled, and payroll pays only what the schedule and the
  punches say.
- **An Employee ID is the number the person has on the punch clock.** Their schedule, punches and pay all go by it, so it can't be
  changed after they're added.
- **Nothing is worked out for good.** Change a day's schedule or its punches, and its attendance and pay follow. Only what you
  type into a payroll stays as you typed it.
- **Everyone sees the same thing.** What someone saves on another PC shows on yours at once. If you were both changing the same
  record, the second to save is told, and loads it again.

## 2. Getting around

- **Menu** (F10) lists every screen you may see. **Home** has the ones used most.
- **Find** (Ctrl+K) goes to any screen by its name.
- Each screen opens in a **tab**. Ctrl+Tab goes to the next one, and Ctrl+W closes the one showing.
- **The lock** at the top right locks the window until you sign in again. It also locks itself when it's left alone.
- If a button isn't there, you may only look at that part. An administrator gives rights in Settings → Users.

## 3. Schedule

Pick someone on the left, or tick several, or a whole department. The calendar shows their month. With several ticked, a day
they don't share shows as mixed.

**Pick days** with a click, a drag, Shift+click for a range, or Ctrl+click for one more. Then:

- **Set Schedule** or **Edit Schedule** opens the form for those days.
- **Paid Leave** marks them as such straight away.
- **Remove** takes their schedule off.
- Right-click a day for the same, and for its punches.

| Type | What it means |
|---|---|
| Normal | A start time and a number of hours |
| Flexible | So many hours, in and out at any time and as often as needed |
| Split Shift | Two or more windows in the day, each with its own start and end |
| Rest Day | A day off. Give it hours if someone who qualifies for rest day pay works it |
| Leave | Paid or unpaid |
| Official Business | Away for the company: paid, with no punches needed |

In the form, a box left empty takes the employee's own figure, or the company's: the box says which. A value typed there is for
those days alone.

Each past day has a mark: a green tick for complete, orange when a punch is missing, red for absent.

**Holidays** has its own screen, a year at a time. Say which kind each is, as the year's proclamation has it: a **Regular Holiday**
is paid even when it isn't worked, and double when it is; a **Special Day** (non-working) pays 30% more to who works it. Leave
special *working* days out. Someone is paid for holidays only with **Premium pay** ticked in Employees; Payroll warns when it
isn't.

### Excel

**Export** saves the month with a sheet for each department. Change it in Excel and bring it back with **Import from Excel**. The
days in the file replace those days, and others are left alone. If any row is wrong, you're told which, and nothing is brought in.

## 4. Employees

The list is on the left, the one you picked on the right, in three parts:

- **Information**: ID, name and department.
- **Attendance**: this person's own hours and punch windows, where they differ from the company's.
- **Payroll**: the rate, what they qualify for, and what each payroll starts with.

Someone who has left is **blacklisted**: they go from every list but this one's (tick **Show blacklisted**), and their records stay.
Deleting someone removes their schedule as well, but keeps their punches and payroll lines.

Departments are in Settings → Departments. Deleting one leaves its employees with none.

## 5. Attendance

- **Attendance Summary**: each day of a period, with hours worked, short, overtime and night. Click a day for its punches.
- **Unmatched Punches**: punches that belong to no scheduled day. Usually the schedule is missing or wrong.
- **Punch Records**: every punch, as the clock sent it. **Fetch from Clock** reads the clock now; **Import File** takes the file a
  clock wrote to a USB stick.
- **Manual Entries**: punches typed in for someone who couldn't. Each needs a reason, and keeps the name of who entered it.

### A day's punches

On a **flexible** day, punches are put in pairs, a clock-in with its clock-out. If they're paired wrongly, drag a punch to where it
belongs, or click it and then the place. What the day comes to follows as you go. **Save Pairing** keeps it, and **Pair by Time** goes
back to how the app would do it. The **+** in an empty place adds a manual entry there.

Greyed punches are too far from the day's hours to count.

## 6. Punch clocks

A clock whose server address is set to the one this screen shows sends each punch as it's made. The list says when each was last
heard from.

If punches are missing, pick the clock and use **Send Again** for the dates. **Start Over** has it send everything it holds:
nothing is added twice. Clocks do what they're asked the next time they call, usually within seconds.

## 7. Payroll

**New Payroll** goes in three steps: the period and a name, who's in it, and a look at what it comes to. **Save Payroll** then keeps
it in the list at the top.

Pick a payroll, then someone in it. Their payslip shows with the days it came from under it.

- **Type over** premium pay, allowance, contributions or cash advance. Each starts from the employee's usual amount, and once you've
  typed over it, it stays yours. SSS starts on the payroll with the month's end in it, PhilHealth and Pag-IBIG on the one with its
  start.
- **Incentive and Charges** can have any number of lines: say what for, how much, then press Enter or **+**.
- **Undertime** can be left out for this payroll with **Leave out**, and put back with **Deduct it**. Left out, it stays on the payslip, struck through.
- **Add** puts more employees in; **Take Out** removes one.

**Print** is for one payslip, and **Print Payslips** for all of them, four to a Letter page. In the preview, **Export to PDF** saves them
instead. **Excel** saves the whole payroll as a sheet.

How each amount is worked out is in the [Payroll Policy](payroll-policy.md).

## 8. Settings

| Page | What it's for |
|---|---|
| Attendance | How far from a shift a punch still counts, grace periods, night hours |
| Payroll | Premiums, the hours in a standard day, rounding, the company's name |
| Departments | Add, rename and delete them |
| My Account | Your password |
| Keyboard | Vim keys, for this PC |
| Punch Clock | The clock that Fetch reads |
| Server Certificate, Users, Sign-Ins, Backups | An administrator's |
| About | Versions, for when something has to be reported |

Settings → Attendance and Payroll change what past days and payrolls come to as well, as those are worked out each time they're
opened.

**Users**: give each person **View** or **Edit** for each part. Make someone who leaves inactive.

**Backups**: the server takes one each day. Give it a second folder, on another disk, so that one broken disk doesn't take both. If
backups stop, a banner says so to every administrator.

## 9. When something is wrong

- **"Can't reach ScheduleApp Server"**: check that the server's PC is on and on the network. The app connects again by itself.
- **The app says it's another version than the server's**: it names the PC to update.
- **It asks you to trust a certificate**: compare the fingerprint with the one in Settings → Server Certificate on a PC that works. If
  they differ, don't go on; ask an administrator.
- **A forgotten password**: an administrator sets a new one in Settings → Users.
