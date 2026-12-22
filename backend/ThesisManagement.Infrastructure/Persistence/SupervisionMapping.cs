using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Infrastructure.Persistence;

internal sealed class SupervisionMapping : IEntityTypeConfiguration<SupervisionRequest>,
    IEntityTypeConfiguration<Thesis>, IEntityTypeConfiguration<ProgressStage>,
    IEntityTypeConfiguration<Submission>, IEntityTypeConfiguration<ChatBox>,
    IEntityTypeConfiguration<Message>, IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<SupervisionRequest> b)
    {
        b.ToTable("SupervisionRequests", t =>
            t.HasCheckConstraint("CK_Requests_Sequence", "`Sequence` > 0"));
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsConcurrencyToken();
        b.HasOne(x => x.Quota).WithMany().HasForeignKey("QuotaId").IsRequired().OnDelete(DeleteBehavior.Restrict);
        b.HasIndex("EnrollmentId", nameof(SupervisionRequest.Sequence)).IsUnique();
    }

    public void Configure(EntityTypeBuilder<Thesis> b)
    {
        b.ToTable("Theses");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne(x => x.Student).WithMany().HasForeignKey("StudentId").IsRequired().OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Supervisor).WithMany().HasForeignKey("SupervisorId").IsRequired().OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Round).WithMany().HasForeignKey("RoundId").IsRequired().OnDelete(DeleteBehavior.Restrict);
        b.HasIndex("RoundId", "StudentId").IsUnique();
        b.Property<ThesisStatus>("_status").HasColumnName("Status").HasConversion<string>().HasMaxLength(32);
        b.Property(x => x.IneligibilityReason).HasMaxLength(1000);
        b.HasMany(x => x.Progress).WithOne("_thesis").HasForeignKey("ThesisId").IsRequired();
        b.Navigation(x => x.Progress).HasField("_progress").UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasMany(x => x.Reports).WithOne().HasForeignKey("ThesisId").IsRequired();
        b.Navigation(x => x.Reports).HasField("_reports").UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasMany<ChatBox>("_chats").WithOne("_thesis").HasForeignKey("ThesisId").IsRequired();
        b.Ignore(x => x.Chat);
        b.Ignore(x => x.ReviewerChat);
        b.Ignore(x => x.OfficialReport);
        // Ánh xạ phân hệ phản biện, hội đồng và điểm sẽ được tích hợp riêng.
        b.HasOne(x => x.Review).WithOne().HasForeignKey<ReviewAssignment>("ThesisId").IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Committee).WithMany().HasForeignKey("CommitteeId").IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        b.Ignore(x => x.Result);
    }

    public void Configure(EntityTypeBuilder<ProgressStage> b)
    {
        b.ToTable("ProgressStages");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Stage).HasConversion<string>().HasMaxLength(32);
        b.HasIndex("ThesisId", nameof(ProgressStage.Stage)).IsUnique();
        b.Ignore(x => x.PublishedComment);
        b.Ignore(x => x.Official);
        b.Ignore(x => x.SubmissionDeadline);
        b.Ignore(x => x.CommentDeadline);
        b.HasOne<ProgressComment>("_comment").WithOne().HasForeignKey<ProgressComment>("StageId").IsRequired();
        b.HasMany(x => x.Versions).WithOne().HasForeignKey("StageId").IsRequired(false);
        b.Navigation(x => x.Versions).HasField("_versions").UsePropertyAccessMode(PropertyAccessMode.Field);
    }

    public void Configure(EntityTypeBuilder<Submission> b)
    {
        b.ToTable("Submissions", t =>
        {
            t.HasCheckConstraint("CK_Submissions_Version", "`Version` > 0");
            t.HasCheckConstraint("CK_Submissions_Owner",
                "(Kind = 'Progress' AND StageId IS NOT NULL AND ThesisId IS NULL) OR " +
                "(Kind = 'Final' AND ThesisId IS NOT NULL AND StageId IS NULL)");
        });
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasDiscriminator<string>("Kind").HasValue<Submission>("Progress").HasValue<FinalReport>("Final");
        b.Property(x => x.Stage).HasConversion<string>().HasMaxLength(32);
        b.HasIndex("StageId", nameof(Submission.Version)).IsUnique();
        b.OwnsOne(x => x.File, f =>
        {
            f.Property(x => x.FileName).HasMaxLength(255);
            f.Property(x => x.ContentType).HasMaxLength(128);
            f.Property(x => x.StorageKey).HasMaxLength(512);
            f.Property(x => x.SizeBytes);
        });
    }

    public void Configure(EntityTypeBuilder<ChatBox> b)
    {
        b.ToTable("ChatBoxes");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne<Lecturer>().WithMany().HasForeignKey(x => x.LecturerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex("ThesisId", nameof(ChatBox.LecturerId)).IsUnique();
        b.HasMany<Message>("_messages").WithOne().HasForeignKey("ChatId").IsRequired().OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Message> b)
    {
        b.ToTable("Messages");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne<User>().WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Restrict);
        b.OwnsOne(m => m.Attachment, file =>
        {
            file.Property(x => x.FileName).HasMaxLength(255);
            file.Property(x => x.ContentType).HasMaxLength(128);
            file.Property(x => x.StorageKey).HasMaxLength(512);
            file.Property(x => x.SizeBytes);
        });
        b.HasIndex("ChatId", nameof(Message.SentAt));
    }

    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("Notifications");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne<User>().WithMany().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.ReminderKey).HasMaxLength(180);
        b.HasIndex(x => x.ReminderKey).IsUnique();
        b.HasIndex(x => new { x.RecipientId, x.CreatedAt });
    }
}
