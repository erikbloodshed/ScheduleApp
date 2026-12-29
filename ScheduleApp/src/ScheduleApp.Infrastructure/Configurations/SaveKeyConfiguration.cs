using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.Infrastructure.Configurations;

public sealed class SaveKeyConfiguration : IEntityTypeConfiguration<SaveKey>
{
    public void Configure(EntityTypeBuilder<SaveKey> builder)
    {
        builder.ToTable("save_keys");
        builder.HasKey(k => k.Key);
        builder.Property(k => k.Key).ValueGeneratedNever();
        builder.Property(k => k.Result).HasMaxLength(SaveKey.ResultMaxLength);
        builder.HasIndex(k => k.SavedAt);
    }
}
