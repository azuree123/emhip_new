using Emhip.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Emhip.Infrastructure.Persistence.Configurations;

public class CaseworkNoteConfiguration : IEntityTypeConfiguration<CaseworkNote>
{
    public void Configure(EntityTypeBuilder<CaseworkNote> builder)
    {
        builder.ToTable("CaseworkNotes");
        builder.HasKey(n => n.Id);
        builder.HasIndex(n => new { n.GuestId, n.OccurredAt }).HasDatabaseName("IX_CaseworkNotes_Guest_Occurred");
        // Drafts are looked up per author so a worker can resume their own unfinished note.
        builder.HasIndex(n => new { n.AuthorStaffId, n.Status });
        // Contact History, the overview and the Urgent Case Record look a contact's note up by ContactId.
        builder.HasIndex(n => n.ContactId);

        builder.Property(n => n.Category).HasConversion<string>().HasMaxLength(20);
        builder.Property(n => n.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(n => n.ContactMethod).HasConversion<string>().HasMaxLength(30);
        builder.Property(n => n.RiskLevel).HasConversion<string>().HasMaxLength(20);
        builder.Property(n => n.CpnSessionType).HasConversion<string>().HasMaxLength(30);
        // Also the crisis action notes that open an urgent case — the same 4000 as its intake notes.
        builder.Property(n => n.RiskNotes).HasMaxLength(4000);
        builder.Property(n => n.RiskCheck).HasConversion<string>().HasMaxLength(40);
        builder.Property(n => n.AfaContactMethod).HasConversion<string>().HasMaxLength(30);
        builder.Property(n => n.CompletedActionIds).HasMaxLength(4000);
        builder.Property(n => n.Situation).HasMaxLength(4000);
        builder.Property(n => n.Background).HasMaxLength(4000);
        // Unlimited: notes migrated from INFORM run to about 30,000 characters. The forms still cap at 4000.
        builder.Property(n => n.Assessment);
        builder.Property(n => n.Recommendation).HasMaxLength(4000);
        builder.Property(n => n.GuestReportedChanges).HasMaxLength(2000);
        builder.Property(n => n.ServiceInvolvementChanges).HasMaxLength(2000);
        builder.Property(n => n.AdditionalNotes);
        builder.Property(n => n.ActivityType).HasMaxLength(200);
        builder.Property(n => n.Occasion).HasMaxLength(500);
        builder.Property(n => n.AdviceType).HasMaxLength(200);
        builder.Property(n => n.RowVersion).IsRowVersion();
    }
}

public class PathwayChangeConfiguration : IEntityTypeConfiguration<PathwayChange>
{
    public void Configure(EntityTypeBuilder<PathwayChange> builder)
    {
        builder.ToTable("PathwayChanges");
        builder.HasKey(c => c.Id);
        builder.HasIndex(c => new { c.GuestId, c.ChangedOn }).HasDatabaseName("IX_PathwayChanges_Guest_ChangedOn");
        builder.Property(c => c.FromPathway).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.ToPathway).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.Reason).HasMaxLength(2000);
        builder.Property(c => c.AssignedByName).HasMaxLength(200);
    }
}

public class CaseloadAssignmentConfiguration : IEntityTypeConfiguration<CaseloadAssignment>
{
    public void Configure(EntityTypeBuilder<CaseloadAssignment> builder)
    {
        builder.ToTable("CaseloadAssignments");
        builder.HasKey(a => a.Id);
        builder.HasIndex(a => new { a.GuestId, a.RecordedAt }).HasDatabaseName("IX_CaseloadAssignments_Guest_Recorded");
        builder.Property(a => a.Reason).HasMaxLength(500);
    }
}
