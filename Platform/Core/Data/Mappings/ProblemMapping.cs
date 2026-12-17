using GenHTTP.Lambda.Data.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GenHTTP.Lambda.Data;

/// <summary>
/// Maps <see cref="ProblemEntity"/> onto the table <c>problems</c>.
/// </summary>
internal sealed class ProblemMapping : IEntityTypeConfiguration<ProblemEntity>
{

    public void Configure(EntityTypeBuilder<ProblemEntity> problems)
    {
        problems.ToTable("problems");

        problems.HasKey(p => p.Id);

        problems.Property(p => p.Id).HasColumnName("id");
        problems.Property(p => p.Kind).HasColumnName("kind").HasConversion<short>();
        problems.Property(p => p.Subject).HasColumnName("subject");
        problems.Property(p => p.State).HasColumnName("state").HasConversion(state => (short)state, number => StoredValues.Problem(number));
        problems.Property(p => p.LambdaId).HasColumnName("lambda_id");
        problems.Property(p => p.LambdaKey).HasColumnName("lambda_key");
        problems.Property(p => p.Version).HasColumnName("version");
        problems.Property(p => p.Summary).HasColumnName("summary");
        problems.Property(p => p.Details).HasColumnName("details");
        problems.Property(p => p.FirstSeen).HasColumnName("first_seen");
        problems.Property(p => p.LastSeen).HasColumnName("last_seen");
        problems.Property(p => p.Occurrences).HasColumnName("occurrences");
        problems.Property(p => p.NewestRelease).HasColumnName("newest_release");
        problems.Property(p => p.Releases).HasColumnName("releases");
        problems.Property(p => p.Nodes).HasColumnName("nodes");
        problems.Property(p => p.Dismissed).HasColumnName("dismissed");
        problems.Property(p => p.DismissedNote).HasColumnName("dismissed_note");
        problems.Property(p => p.Resolved).HasColumnName("resolved");
        problems.Property(p => p.Resolution).HasColumnName("resolution").HasConversion<short?>();
        problems.Property(p => p.ResolvedNote).HasColumnName("resolved_note");
        problems.Property(p => p.Revision).HasColumnName("revision").IsConcurrencyToken();

        problems.HasIndex(p => new { p.Kind, p.Subject }).IsUnique().HasFilter("state < 2");
        problems.HasIndex(p => p.LambdaId);
        problems.HasIndex(p => new { p.State, p.LastSeen });
    }

}
