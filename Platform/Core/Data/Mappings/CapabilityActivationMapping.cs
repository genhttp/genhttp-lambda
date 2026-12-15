using GenHTTP.Lambda.Data.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GenHTTP.Lambda.Data;

/// <summary>
/// Maps <see cref="CapabilityActivationEntity"/> onto the table <c>capability_activations</c>.
/// </summary>
internal sealed class CapabilityActivationMapping : IEntityTypeConfiguration<CapabilityActivationEntity>
{

    public void Configure(EntityTypeBuilder<CapabilityActivationEntity> activations)
    {
        activations.ToTable("capability_activations");

        activations.HasKey(a => new { a.LambdaId, a.Capability });

        activations.Property(a => a.LambdaId).HasColumnName("lambda_id");
        activations.Property(a => a.Capability).HasColumnName("capability");
        activations.Property(a => a.Active).HasColumnName("active");
        activations.Property(a => a.Changed).HasColumnName("changed");

        activations.HasOne(a => a.Lambda)
                   .WithMany()
                   .HasForeignKey(a => a.LambdaId)
                   .OnDelete(DeleteBehavior.Cascade);
    }

}
