using GenHTTP.Lambda.Data.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GenHTTP.Lambda.Data;

/// <summary>
/// Maps <see cref="CapabilityGrantEntity"/> onto the table <c>capability_grants</c>.
/// </summary>
internal sealed class CapabilityGrantMapping : IEntityTypeConfiguration<CapabilityGrantEntity>
{

    public void Configure(EntityTypeBuilder<CapabilityGrantEntity> grants)
    {
        grants.ToTable("capability_grants");

        grants.HasKey(g => new { g.LambdaId, g.Capability });

        grants.Property(g => g.LambdaId).HasColumnName("lambda_id");
        grants.Property(g => g.Capability).HasColumnName("capability");
        grants.Property(g => g.Status).HasColumnName("status").HasConversion<short>();
        grants.Property(g => g.Changed).HasColumnName("changed");
        grants.Property(g => g.Purpose).HasColumnName("purpose");
        grants.Property(g => g.Note).HasColumnName("note");

        grants.HasOne(g => g.Lambda)
              .WithMany()
              .HasForeignKey(g => g.LambdaId)
              .OnDelete(DeleteBehavior.Cascade);
    }

}
