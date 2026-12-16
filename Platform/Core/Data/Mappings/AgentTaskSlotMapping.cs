using GenHTTP.Lambda.Data.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GenHTTP.Lambda.Data;

/// <summary>
/// Maps <see cref="AgentTaskSlotEntity"/> onto <c>agent_task_slots</c>.
/// </summary>
internal sealed class AgentTaskSlotMapping : IEntityTypeConfiguration<AgentTaskSlotEntity>
{

    public void Configure(EntityTypeBuilder<AgentTaskSlotEntity> slots)
    {
        slots.ToTable("agent_task_slots");

        slots.HasKey(s => s.LambdaId);

        slots.Property(s => s.LambdaId).HasColumnName("lambda_id");
        slots.Property(s => s.TaskId).HasColumnName("task_id");
        slots.Property(s => s.Owner).HasColumnName("owner");
        slots.Property(s => s.Started).HasColumnName("started");
        slots.Property(s => s.Expires).HasColumnName("expires");

        slots.HasOne(s => s.Lambda)
             .WithMany()
             .HasForeignKey(s => s.LambdaId)
             .OnDelete(DeleteBehavior.Cascade);
    }

}
