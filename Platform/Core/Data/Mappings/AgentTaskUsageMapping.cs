using GenHTTP.Lambda.Data.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GenHTTP.Lambda.Data;

/// <summary>
/// Maps <see cref="AgentTaskUsageEntity"/> onto <c>agent_task_usage</c>.
/// </summary>
internal sealed class AgentTaskUsageMapping : IEntityTypeConfiguration<AgentTaskUsageEntity>
{

    public void Configure(EntityTypeBuilder<AgentTaskUsageEntity> usage)
    {
        usage.ToTable("agent_task_usage");

        usage.HasKey(u => new { u.LambdaId, u.Day });

        usage.Property(u => u.LambdaId).HasColumnName("lambda_id");
        usage.Property(u => u.Day).HasColumnName("day");
        usage.Property(u => u.Used).HasColumnName("used");
        usage.Property(u => u.Completed).HasColumnName("completed");
        usage.Property(u => u.Failed).HasColumnName("failed");
        usage.Property(u => u.DurationMs).HasColumnName("duration_ms");

        usage.HasOne(u => u.Lambda)
             .WithMany()
             .HasForeignKey(u => u.LambdaId)
             .OnDelete(DeleteBehavior.Cascade);

        usage.HasIndex(u => u.Day);
    }

}
