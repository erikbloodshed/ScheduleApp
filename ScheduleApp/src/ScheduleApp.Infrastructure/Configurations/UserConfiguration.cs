using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.Infrastructure.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property(u => u.UserName).HasMaxLength(User.UserNameMaxLength);
        builder.HasIndex(u => u.UserName).IsUnique();
        builder.Property(u => u.FullName).HasMaxLength(User.FullNameMaxLength);
        builder.Property(u => u.PasswordHash).HasMaxLength(64);
        builder.Property(u => u.PasswordSalt).HasMaxLength(64);
        builder.HasMany(u => u.Rights).WithOne().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class UserAccessRightConfiguration : IEntityTypeConfiguration<UserAccessRight>
{
    public void Configure(EntityTypeBuilder<UserAccessRight> builder)
    {
        builder.Property(r => r.Area).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(r => new { r.UserId, r.Area }).IsUnique();
    }
}

public sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.Property(s => s.TokenHash).HasMaxLength(UserSession.TokenHashLength);
        builder.HasIndex(s => s.TokenHash).IsUnique();
        builder.Property(s => s.PcName).HasMaxLength(UserSession.PcNameMaxLength);
        builder.HasOne(s => s.User).WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SecuritySettingsConfiguration : IEntityTypeConfiguration<SecuritySettings>
{
    public void Configure(EntityTypeBuilder<SecuritySettings> builder)
    {
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_SecuritySettings_SessionHours", "session_hours BETWEEN 1 AND 168");
            table.HasCheckConstraint("CK_SecuritySettings_AutoLockMinutes", "auto_lock_minutes BETWEEN 0 AND 240");
        });
    }
}
