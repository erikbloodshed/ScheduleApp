using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.Infrastructure.Configurations;

public sealed class AttendancePolicyConfiguration : IEntityTypeConfiguration<AttendancePolicy>
{
    public void Configure(EntityTypeBuilder<AttendancePolicy> builder) => builder.Property(p => p.Id).ValueGeneratedNever();
}

public sealed class PayrollPolicyConfiguration : IEntityTypeConfiguration<PayrollPolicy>
{
    public void Configure(EntityTypeBuilder<PayrollPolicy> builder)
    {
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.CompanyName).HasMaxLength(PayrollPolicy.CompanyNameMaxLength);
    }
}

public sealed class PunchClockSettingsConfiguration : IEntityTypeConfiguration<PunchClockSettings>
{
    public void Configure(EntityTypeBuilder<PunchClockSettings> builder)
    {
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Address).HasMaxLength(PunchClockSettings.AddressMaxLength);
        builder.Property(s => s.Transport).HasConversion<string>().HasMaxLength(3);
    }
}
