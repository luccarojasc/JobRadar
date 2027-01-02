using JobRadar.Api.Features.Outlook;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class RecruitmentTests
{
    private const string Link = "https://jobs.lever.co/example/role";
    private static readonly DateTime At = new(2025, 1, 2, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task UpdatesRequireAnExactUniqueLinkAndPreserveChronology()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: root.FullName);
            await Program.MigrateAsync(app);
            var factory = app.Services.GetRequiredService<IDbContextFactory<JobRadarDb>>();
            await using var db = await factory.CreateDbContextAsync();
            var company = new Company { Name = "Example" };
            db.Companies.Add(company);
            await db.SaveChangesAsync();
            async Task<Job> Track(string url)
            {
                var job = new Job { CompanyId = company.Id, Title = "Analyst", ApplyUrl = url, FirstSeenAt = At.AddDays(-1) };
                db.Jobs.Add(job);
                await db.SaveChangesAsync();
                db.Applications.Add(new Application { JobId = job.Id });
                db.StageChanges.Add(new StageChange { JobId = job.Id, Stage = Stage.Saved, AtUtc = At.AddHours(-1) });
                await db.SaveChangesAsync();
                return job;
            }
            var tracked = await Track(Link);
            var service = app.Services.GetRequiredService<RecruitmentUpdates>();
            var receipt = new RecruitmentMessage("lever.co", At, Stage.Submitted, false, [Link]);
            Assert.Equal(0, await service.Apply([receipt with { SenderDomain = "example.invalid" }], default));
            Assert.Equal(0, await service.Apply([receipt with { Links = [Link + "-different"] }], default));
            var invitation = receipt with { ReceivedAt = At.AddMinutes(2), Target = Stage.TechnicalTest, Substantive = true };
            Assert.Equal(0, await service.Apply([invitation], default));
            Assert.Equal(2, await service.Apply([invitation, receipt], default));
            Assert.Equal(0, await service.Apply([receipt, invitation,
                invitation with { ReceivedAt = At.AddMinutes(1), Target = Stage.FinalInterview }], default));
            var rejection = invitation with { ReceivedAt = At.AddMinutes(3), Target = Stage.Rejected, Substantive = false };
            await Track(Link);
            Assert.Equal(0, await service.Apply([rejection], default));
            await db.Jobs.Where(j => j.Id != tracked.Id).ExecuteUpdateAsync(s =>
                s.SetProperty(j => j.ApplyUrl, "https://jobs.lever.co/example/other"));
            Assert.Equal(1, await service.Apply([rejection], default));
            var application = await db.Applications.AsNoTracking().SingleAsync(a => a.JobId == tracked.Id);
            Assert.Equal(At, application.SubmittedAt);
            Assert.Equal(invitation.ReceivedAt, application.FirstReplyAt);
            Assert.Equal(new[] { Stage.Saved, Stage.Submitted, Stage.TechnicalTest, Stage.Rejected },
                await db.StageChanges.Where(s => s.JobId == tracked.Id).OrderBy(s => s.Id).Select(s => s.Stage).ToArrayAsync());

        }
        finally { root.Delete(true); }
    }

    [Theory]
    [InlineData("Application rejected", "Thank you for applying.", false)]
    [InlineData("Application rejected", "After reviewing your application, we will not proceed.", true)]
    public void DistinguishesRejectionWithReview(string subject, string text, bool substantive)
    {
        var update = RecruitmentUpdates.Parse(subject, "jobs@lever.co", "jobs@lever.co", At, "text", text + "\n" + Link);
        Assert.NotNull(update);
        Assert.Equal(Stage.Rejected, update.Target);
        Assert.Equal(substantive, update.Substantive);
        Assert.Null(RecruitmentUpdates.Parse("Re: " + subject, "jobs@lever.co", "jobs@lever.co", At, "text", Link));
        Assert.Null(RecruitmentUpdates.Parse(subject, "jobs@lever.co", "other@example.invalid", At, "text", Link));
    }
}
