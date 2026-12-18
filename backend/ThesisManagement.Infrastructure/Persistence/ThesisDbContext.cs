using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Persistence;

public sealed class ThesisDbContext(DbContextOptions<ThesisDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<ThesisRound> Rounds => Set<ThesisRound>();
    public DbSet<StudentRound> Enrollments => Set<StudentRound>();
    public DbSet<SupervisionQuota> Quotas => Set<SupervisionQuota>();
    public DbSet<RosterEntry> Roster => Set<RosterEntry>();
    public DbSet<RoundChange> RoundChanges => Set<RoundChange>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<DateTimeOffset>().HaveConversion<UtcConverter>().HaveColumnType("datetime(6)");
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.ApplyConfigurationsFromAssembly(typeof(ThesisDbContext).Assembly);
        model.Entity<FinalReport>().HasIndex("ThesisId", nameof(Submission.Version)).IsUnique();
        model.Entity<ProgressComment>().ToTable("ProgressComments").Property(x => x.Id).ValueGeneratedNever();
    }

    private sealed class UtcConverter() : ValueConverter<DateTimeOffset, DateTime>(
        value => value.UtcDateTime,
        value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)));
}

public sealed record RosterEntry(Guid AdminId, string AcademicYear, Guid UserId);
