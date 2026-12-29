using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.Infrastructure.Configurations;

/// <summary>No foreign key to an employee: a clock may have someone who isn't added here yet, whose punches wait for them.</summary>
public sealed class AttendanceLogConfiguration : IEntityTypeConfiguration<AttendanceLog>
{
    public void Configure(EntityTypeBuilder<AttendanceLog> builder)
    {
        builder.Property(p => p.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.DeviceSerialNumber).HasMaxLength(AttendanceLog.DeviceSerialNumberMaxLength);

        // A manual entry's, which is kept as one.
        builder.Ignore(p => p.Reason);
        builder.Ignore(p => p.EnteredBy);
        builder.HasIndex(p => new { p.EmployeeId, p.Timestamp, p.PunchType }).IsUnique();
        builder.HasIndex(p => p.Timestamp);
    }
}

public sealed class ManualAttendanceLogConfiguration : IEntityTypeConfiguration<ManualAttendanceLog>
{
    public void Configure(EntityTypeBuilder<ManualAttendanceLog> builder)
    {
        builder.Property(p => p.Reason).HasMaxLength(ManualAttendanceLog.ReasonMaxLength);
        builder.Property(p => p.EnteredBy).HasMaxLength(ManualAttendanceLog.EnteredByMaxLength);
        builder.HasIndex(p => p.Timestamp);
    }
}

public sealed class DayPunchPairingConfiguration : IEntityTypeConfiguration<DayPunchPairing>
{
    public void Configure(EntityTypeBuilder<DayPunchPairing> builder)
    {
        builder.Property(p => p.EditedBy).HasMaxLength(DayPunchPairing.EditedByMaxLength);
        builder.HasIndex(p => new { p.EmployeeId, p.Date }).IsUnique();
        builder.HasMany(p => p.Slots).WithOne().HasForeignKey(s => s.DayPunchPairingId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class DayPunchPairingSlotConfiguration : IEntityTypeConfiguration<DayPunchPairingSlot>
{
    public void Configure(EntityTypeBuilder<DayPunchPairingSlot> builder)
    {
        builder.ToTable("day_punch_pairing_slots");
        builder.Property(s => s.Role).HasConversion<string>().HasMaxLength(3);
    }
}
