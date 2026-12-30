using Emhip.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Emhip.Infrastructure.Persistence.Configurations;

public class MigrationReviewItemConfiguration : IEntityTypeConfiguration<MigrationReviewItem>
{
    public void Configure(EntityTypeBuilder<MigrationReviewItem> builder)
    {
        builder.ToTable("MigrationReviewItems");
        builder.HasKey(i => i.Id);
        builder.HasIndex(i => new { i.HubId, i.Status });
        builder.Property(i => i.Kind).HasConversion<string>().HasMaxLength(30);
        // Two people deciding the same item at once: the second save fails instead of merging twice.
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(30).IsConcurrencyToken();
        builder.Property(i => i.Title).HasMaxLength(200).IsRequired();
        builder.Property(i => i.Reference).HasMaxLength(100);
        builder.Property(i => i.GuestIds).HasMaxLength(1000);
    }
}
