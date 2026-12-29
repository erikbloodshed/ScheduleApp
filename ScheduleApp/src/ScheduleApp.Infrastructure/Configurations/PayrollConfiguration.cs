using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.Infrastructure.Configurations;

public sealed class PayrollAdjustmentConfiguration : IEntityTypeConfiguration<PayrollAdjustment>
{
    public void Configure(EntityTypeBuilder<PayrollAdjustment> builder)
    {
        builder.Property(a => a.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Description).HasMaxLength(PayrollAdjustment.DescriptionMaxLength);
        builder.Property(a => a.EnteredBy).HasMaxLength(PayrollAdjustment.EnteredByMaxLength);
        builder.HasIndex(a => new { a.EmployeeId, a.PeriodStart, a.PeriodEnd });
    }
}

public sealed class PayrollUndertimeWaiverConfiguration : IEntityTypeConfiguration<PayrollUndertimeWaiver>
{
    public void Configure(EntityTypeBuilder<PayrollUndertimeWaiver> builder) =>
        builder.HasIndex(w => new { w.EmployeeId, w.PeriodStart, w.PeriodEnd }).IsUnique();
}

public sealed class PayrollRunConfiguration : IEntityTypeConfiguration<PayrollRun>
{
    public void Configure(EntityTypeBuilder<PayrollRun> builder)
    {
        builder.Property(r => r.Label).HasMaxLength(PayrollRun.LabelMaxLength);
        builder.Property(r => r.CreatedBy).HasMaxLength(PayrollRun.CreatedByMaxLength);
        builder.HasIndex(r => r.CreatedAt);
        builder.HasMany(r => r.Employees).WithOne().HasForeignKey(e => e.PayrollRunId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PayrollRunEmployeeConfiguration : IEntityTypeConfiguration<PayrollRunEmployee>
{
    public void Configure(EntityTypeBuilder<PayrollRunEmployee> builder) =>
        builder.HasIndex(e => new { e.PayrollRunId, e.EmployeeId }).IsUnique();
}
