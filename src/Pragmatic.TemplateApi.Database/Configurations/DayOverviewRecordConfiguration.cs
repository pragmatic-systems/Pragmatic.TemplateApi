using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pragmatic.TemplateApi.Database.Model;

namespace Pragmatic.TemplateApi.Database.Configurations;

public class DayOverviewRecordConfiguration : IEntityTypeConfiguration<DayOverviewRecord>
{
    public void Configure(EntityTypeBuilder<DayOverviewRecord> entity)
    {
        entity
            .HasKey(e => e.Id);

        entity
            .ToTable("day_overview_cache");

        entity
            .Property(e => e.UserId)
            .HasColumnName("user_id")
            .HasMaxLength(255)
            .IsRequired();

        entity
            .Property(e => e.DayKey)
            .HasColumnName("day_key")
            .IsRequired();

        entity
            .Property(e => e.TaskListHash)
            .HasColumnName("task_list_hash")
            .HasColumnType("char(64)")
            .IsFixedLength()
            .IsRequired();

        entity
            .Property(e => e.Status)
            .HasColumnName("status")
            .HasMaxLength(16)
            .IsRequired();

        entity
            .Property(e => e.Overview)
            .HasColumnName("overview");

        entity
            .Property(e => e.Attempts)
            .HasColumnName("attempts")
            .IsRequired();

        entity
            .Property(e => e.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        entity
            .Property(e => e.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();

        entity
            .HasIndex(e => new { e.UserId, e.DayKey, e.TaskListHash })
            .IsUnique();

        entity
            .HasIndex(e => new { e.UserId, e.DayKey })
            .HasDatabaseName("idx_day_overview_cache_user_day");
    }
}
