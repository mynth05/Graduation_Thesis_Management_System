using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Persistence;

internal sealed class AccountMapping : IEntityTypeConfiguration<User>, IEntityTypeConfiguration<Department>,
    IEntityTypeConfiguration<Lecturer>, IEntityTypeConfiguration<Student>, IEntityTypeConfiguration<RosterEntry>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.AccountName).HasMaxLength(128);
        b.HasIndex(x => x.AccountName).IsUnique();
        b.Property(x => x.FullName).HasMaxLength(255);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        b.HasDiscriminator<string>("AccountType").HasValue<Student>("Student")
            .HasValue<Lecturer>("Lecturer").HasValue<Admin>("Admin");
    }

    public void Configure(EntityTypeBuilder<Department> b)
    {
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(255);
    }

    public void Configure(EntityTypeBuilder<Student> b)
    {
        b.Property(x => x.StudentCode).HasMaxLength(64);
        b.HasIndex(x => x.StudentCode).IsUnique();
    }

    public void Configure(EntityTypeBuilder<Lecturer> b)
    {
        b.HasOne(x => x.Department).WithMany().HasForeignKey("DepartmentId").IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<RosterEntry> b)
    {
        b.HasKey(x => new { x.AdminId, x.AcademicYear, x.UserId });
        b.Property(x => x.AcademicYear).HasMaxLength(32);
        b.HasOne<Admin>().WithMany().HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
