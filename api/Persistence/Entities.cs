namespace JobRadar.Api.Persistence;

public enum Stage
{
    Saved, Preparing, Ready, Submitted, UnderReview, InitialContact, HrInterview,
    TechnicalTest, TechnicalInterview, FinalInterview, OfferReceived, Hired,
    Rejected, Withdrawn, NoReply, VacancyClosed
}

public sealed class Company
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Domain { get; set; }
}

public sealed class Source
{
    public int Id { get; set; }
    public required string SourceKey { get; set; }
    public required string Kind { get; set; }
    public bool Enabled { get; set; }
    public DateTime? LastAttemptAt { get; set; }
    public DateTime? LastSuccessAt { get; set; }
    public DateTime? NextRunAt { get; set; }
    public string? Cursor { get; set; }
    public string? LastErrorCode { get; set; }
}

public sealed class Job
{
    public int Id { get; set; }
    public int CompanyId { get; set; }
    public int? PreviousJobId { get; set; }
    public required string Title { get; set; }
    public string? Area { get; set; }
    public string? Seniority { get; set; }
    public string? Location { get; set; }
    public string? WorkMode { get; set; }
    public string? Contract { get; set; }
    public string? WorkLanguage { get; set; }
    public bool? BrazilEligible { get; set; }
    public required DateTime FirstSeenAt { get; set; }
    public DateTime? ViewedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public DateTime? DiscardedAt { get; set; }
    public string? DiscardReason { get; set; }
    public string? Note { get; set; }
    public long? SalaryMinMinor { get; set; }
    public long? SalaryMaxMinor { get; set; }
    public string? Currency { get; set; }
    public string? PayPeriod { get; set; }
    public long? GrossMonthlyBrlMinCents { get; set; }
    public long? GrossMonthlyBrlMaxCents { get; set; }
    public string? Description { get; set; }
    public string? RequirementsJson { get; set; }
    public string? ApplyUrl { get; set; }
    public decimal? OverallScore { get; set; }
    public decimal? TechnicalPercent { get; set; }
    public string? BreakdownJson { get; set; }
    public string? ScoringVersion { get; set; }
    public DateTime? ScoredAt { get; set; }
}

public sealed class Listing
{
    public int Id { get; set; }
    public int JobId { get; set; }
    public int SourceId { get; set; }
    public required string ExternalKey { get; set; }
    public string? RequisitionKey { get; set; }
    public string? OriginalUrl { get; set; }
    public DateTime? PublishedAt { get; set; }
    public required DateTime FirstSeenAt { get; set; }
    public required DateTime LastSeenAt { get; set; }
    public DateTime? ClosedAt { get; set; }
}

public sealed class Application
{
    public int JobId { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? FirstReplyAt { get; set; }
    public string? Note { get; set; }
}

public sealed class StageChange
{
    public int Id { get; set; }
    public int JobId { get; set; }
    public required Stage Stage { get; set; }
    public required DateTime AtUtc { get; set; }
}

public sealed class Profile
{
    public int Id { get; set; }
    public required string ContactJson { get; set; }
    public required string ExperienceJson { get; set; }
    public required string EducationJson { get; set; }
    public required string ProjectsJson { get; set; }
    public required string CertificationsJson { get; set; }
    public required string LanguagesJson { get; set; }
    public required string AvailabilityJson { get; set; }
}

public sealed class Skill
{
    public required string SkillKey { get; set; }
    public required string Category { get; set; }
    public required string DisplayName { get; set; }
    public int Level { get; set; }
}

public sealed class Preferences
{
    public int Id { get; set; }
    public required string Theme { get; set; }
    public int PageSize { get; set; }
    public required string ReportingPeriod { get; set; }
    public required string AreaWeightsJson { get; set; }
    public required string SalaryRulesJson { get; set; }
    public required string LocationRulesJson { get; set; }
    public required string TimeZoneId { get; set; }
}

public sealed class ResumeBase
{
    public int Id { get; set; }
    public required string Area { get; set; }
    public required string Language { get; set; }
    public required string TemplateKey { get; set; }
    public required string BaseContentJson { get; set; }
}

public sealed class AnswerTemplate
{
    public int Id { get; set; }
    public required string Prompt { get; set; }
    public required string Language { get; set; }
    public required string Text { get; set; }
}
