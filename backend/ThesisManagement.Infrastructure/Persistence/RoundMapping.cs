using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Persistence;

internal sealed class RoundMapping : IEntityTypeConfiguration<ThesisRound>, IEntityTypeConfiguration<StudentRound>,
    IEntityTypeConfiguration<SupervisionQuota>, IEntityTypeConfiguration<RoundChange>
{
    public void Configure(EntityTypeBuilder<ThesisRound> b)
    {
        b.ToTable("Rounds", t => t.HasCheckConstraint("CK_Rounds_Limits", "CreditLimit >= 0 AND MaxPdfBytes > 0"));
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(255);
        b.Property(x => x.AcademicYear).HasMaxLength(32);
        b.Property<long>("Revision").IsConcurrencyToken();
        // Danh sách tính từ Enrollments, không phải quan hệ riêng.
        b.Ignore(x => x.Theses);
        b.Ignore(x => x.UnsettledTheses);
        b.OwnsMany(x => x.Milestones, m =>
        {
            m.ToTable("Milestones");
            m.WithOwner().HasForeignKey("RoundId");
            m.Property(x => x.Type).HasConversion<string>().HasMaxLength(32);
            m.HasKey("RoundId", nameof(Milestone.Type));
            m.HasIndex(x => x.At);
        });
        b.Navigation(x => x.Milestones).HasField("_milestones").UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasMany(x => x.Enrollments).WithOne(x => x.Round).HasForeignKey("RoundId").IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Quotas).WithOne(x => x.Round).HasForeignKey("RoundId").IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Enrollments).HasField("_enrollments").UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Navigation(x => x.Quotas).HasField("_quotas").UsePropertyAccessMode(PropertyAccessMode.Field);
    }

    public void Configure(EntityTypeBuilder<StudentRound> b)
    {
        b.ToTable("Enrollments", t => t.HasCheckConstraint("CK_Enrollments_Credits",
            "RemainingCredits IS NULL OR RemainingCredits >= 0"));
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Eligibility).HasConversion<string>().HasMaxLength(32);
        b.HasOne(x => x.Student).WithMany().HasForeignKey("StudentId").IsRequired().OnDelete(DeleteBehavior.Restrict);
        b.HasIndex("RoundId", "StudentId").IsUnique();
        b.Ignore(x => x.LatestRequest);
        b.HasMany(x => x.Requests).WithOne(x => x.Enrollment).HasForeignKey("EnrollmentId").IsRequired();
        b.Navigation(x => x.Requests).HasField("_requests").UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasOne(x => x.Thesis).WithOne().HasForeignKey<Thesis>("EnrollmentId").IsRequired();
    }

    public void Configure(EntityTypeBuilder<SupervisionQuota> b)
    {
        b.ToTable("Quotas", t => t.HasCheckConstraint("CK_Quotas_Capacity", "Accepted >= 0 AND Capacity >= Accepted"));
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne(x => x.Lecturer).WithMany().HasForeignKey("LecturerId").IsRequired().OnDelete(DeleteBehavior.Restrict);
        b.HasIndex("RoundId", "LecturerId").IsUnique();
    }

    public void Configure(EntityTypeBuilder<RoundChange> b)
    {
        b.Property<Guid>("Id").ValueGeneratedOnAdd();
        b.HasKey("Id");
        b.Property(x => x.Action).HasConversion<string>().HasMaxLength(32);
        b.HasIndex(x => new { x.RoundId, x.At });
        b.HasOne<ThesisRound>().WithMany().HasForeignKey(x => x.RoundId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Admin>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
