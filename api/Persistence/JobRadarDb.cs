using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace JobRadar.Api.Persistence;

public sealed class JobRadarDb(DbContextOptions<JobRadarDb> options) : DbContext(options)
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Source> Sources => Set<Source>();
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<Application> Applications => Set<Application>();
    public DbSet<StageChange> StageChanges => Set<StageChange>();
    public DbSet<Profile> Profile => Set<Profile>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<Preferences> Preferences => Set<Preferences>();
    public DbSet<ResumeBase> ResumeBases => Set<ResumeBase>();
    public DbSet<AnswerTemplate> AnswerTemplates => Set<AnswerTemplate>();

    public static void Configure(DbContextOptionsBuilder options, string path)
    {
        options.UseSqlite(new SqliteConnectionStringBuilder
        {
            DataSource = path, ForeignKeys = true, Pooling = false
        }.ToString());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<DateTime>().HaveConversion<UtcConverter>();
    }

    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        value => RequireUtc(value), value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static DateTime RequireUtc(DateTime value) => value.Kind == DateTimeKind.Utc
        ? value : throw new ArgumentException("Expected a UTC timestamp.");

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Source>().HasIndex(x => x.SourceKey).IsUnique();
        var jobs = model.Entity<Job>();
        jobs.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        jobs.HasOne<Job>().WithMany().HasForeignKey(x => x.PreviousJobId).OnDelete(DeleteBehavior.Restrict);
        jobs.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Pay", "SalaryMinMinor >= 0 AND SalaryMaxMinor >= 0 AND SalaryMinMinor <= SalaryMaxMinor");
            t.HasCheckConstraint("CK_Brl", "Currency IS 'BRL' OR (GrossMonthlyBrlMinCents IS NULL AND GrossMonthlyBrlMaxCents IS NULL)");
            t.HasCheckConstraint("CK_Scores", "CAST(OverallScore AS REAL) BETWEEN 0 AND 100 AND CAST(TechnicalPercent AS REAL) BETWEEN 0 AND 100");
        });

        var listings = model.Entity<Listing>();
        listings.HasOne<Job>().WithMany().HasForeignKey(x => x.JobId);
        listings.HasOne<Source>().WithMany().HasForeignKey(x => x.SourceId).OnDelete(DeleteBehavior.Restrict);
        listings.HasIndex(x => x.RequisitionKey);
        listings.HasIndex(x => x.OriginalUrl);
        listings.HasIndex(x => new { x.SourceId, x.ExternalKey }).IsUnique().HasFilter("ClosedAt IS NULL");

        var applications = model.Entity<Application>();
        applications.HasKey(x => x.JobId);
        applications.HasOne<Job>().WithOne().HasForeignKey<Application>(x => x.JobId);
        applications.HasIndex(x => x.SubmittedAt);
        applications.ToTable(t => t.HasCheckConstraint("CK_Reply",
            "FirstReplyAt IS NULL OR (SubmittedAt IS NOT NULL AND FirstReplyAt >= SubmittedAt)"));

        var stages = model.Entity<StageChange>();
        stages.HasOne<Application>().WithMany().HasForeignKey(x => x.JobId);
        stages.HasIndex(x => new { x.JobId, x.Id });
        stages.Property(x => x.Stage).HasConversion<string>();
        var codes = string.Join("','", Enum.GetNames<Stage>());
        stages.ToTable(t => t.HasCheckConstraint("CK_Stage", $"Stage IN ('{codes}')"));

        model.Entity<Skill>().HasKey(x => x.SkillKey);
        model.Entity<Skill>().ToTable(t => t.HasCheckConstraint("CK_Level", "Level BETWEEN 0 AND 5"));
        model.Entity<ResumeBase>().HasIndex(x => new { x.Area, x.Language }).IsUnique();
        model.Entity<Profile>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<Profile>().ToTable(t => t.HasCheckConstraint("CK_Profile", "Id = 1"));
        model.Entity<Preferences>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<Preferences>().ToTable(t =>
        {
            t.HasCheckConstraint("CK_Preferences", "Id = 1");
            t.HasCheckConstraint("CK_PageSize", "PageSize IN (10,20,25,50)");
        });

        foreach (var entity in model.Model.GetEntityTypes().ToArray())
        {
            foreach (var field in entity.GetProperties().Where(p => p.Name.EndsWith("Json")).ToArray())
            {
                var name = field.Name;
                var types = name == "ContactJson" ? "('object')" :
                    entity.ClrType == typeof(Profile) && name != "AvailabilityJson" ? "('array')" : "('object','array')";
                model.Entity(entity.ClrType).ToTable(t => t.HasCheckConstraint($"CK_{name}",
                    $"{name} IS NULL OR (json_valid({name}) AND json_type({name}) IN {types})"));
            }
        }
    }
}

public sealed class DesignFactory : IDesignTimeDbContextFactory<JobRadarDb>
{
    public JobRadarDb CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<JobRadarDb>();
        JobRadarDb.Configure(builder, ":memory:");
        return new(builder.Options);
    }
}
