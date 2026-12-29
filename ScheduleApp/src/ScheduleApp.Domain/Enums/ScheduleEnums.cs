namespace ScheduleApp.Domain.Enums;

/// <summary>What a day of someone's schedule is. Kept by number: one is added at the end, never moved.</summary>
public enum ScheduleType
{
    /// <summary>A start and its hours.</summary>
    Normal = 0,

    /// <summary>Paid or unpaid; no punch is looked for.</summary>
    Leave = 1,

    /// <summary>In and out any number of times, for the day's hours in all.</summary>
    Flexible = 2,

    /// <summary>Out on the company's business: paid as worked, and no punch is looked for.</summary>
    OfficialBusiness = 3,

    /// <summary>Several windows in a day, each with its own punches.</summary>
    SplitShift = 4,

    /// <summary>Not a day to work, though one may be worked, and paid as such.</summary>
    RestDay = 5,
}

/// <summary>Which rate pays an employee. Kept by number.</summary>
public enum EmployeeType
{
    Daily = 0,
    Monthly = 1,
}
