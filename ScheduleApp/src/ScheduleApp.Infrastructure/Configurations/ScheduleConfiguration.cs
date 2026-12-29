using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.Infrastructure.Configurations;

public sealed class ScheduleEntryConfiguration : IEntityTypeConfiguration<ScheduleEntry>
{
    public void Configure(EntityTypeBuilder<ScheduleEntry> builder)
    {
        // Worked out from the start and the hours.
        builder.Ignore(e => e.TimeOut);
        builder.Ignore(e => e.CrossesMidnight);
        builder.HasOne(e => e.Employee).WithMany(e => e.ScheduleEntries)
            .HasForeignKey(e => e.EmployeeId).HasPrincipalKey(e => e.Pin).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(e => new { e.EmployeeId, e.Date }).IsUnique();
        builder.HasIndex(e => e.Date);
    }
}

public sealed class FlexibleSegmentConfiguration : IEntityTypeConfiguration<FlexibleSegment>
{
    public void Configure(EntityTypeBuilder<FlexibleSegment> builder)
    {
        builder.Ignore(s => s.CrossesMidnight);
        builder.HasOne(s => s.ScheduleEntry).WithMany(e => e.FlexibleSegments).HasForeignKey(s => s.ScheduleEntryId).OnDelete(DeleteBehavior.Cascade);
    }
}
