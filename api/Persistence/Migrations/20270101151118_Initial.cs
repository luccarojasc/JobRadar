using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRadar.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AnswerTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Prompt = table.Column<string>(type: "TEXT", nullable: false),
                    Language = table.Column<string>(type: "TEXT", nullable: false),
                    Text = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnswerTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Companies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Domain = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Companies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Preferences",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    Theme = table.Column<string>(type: "TEXT", nullable: false),
                    PageSize = table.Column<int>(type: "INTEGER", nullable: false),
                    ReportingPeriod = table.Column<string>(type: "TEXT", nullable: false),
                    AreaWeightsJson = table.Column<string>(type: "TEXT", nullable: false),
                    SalaryRulesJson = table.Column<string>(type: "TEXT", nullable: false),
                    LocationRulesJson = table.Column<string>(type: "TEXT", nullable: false),
                    TimeZoneId = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Preferences", x => x.Id);
                    table.CheckConstraint("CK_AreaWeightsJson", "AreaWeightsJson IS NULL OR (json_valid(AreaWeightsJson) AND json_type(AreaWeightsJson) IN ('object','array'))");
                    table.CheckConstraint("CK_LocationRulesJson", "LocationRulesJson IS NULL OR (json_valid(LocationRulesJson) AND json_type(LocationRulesJson) IN ('object','array'))");
                    table.CheckConstraint("CK_PageSize", "PageSize IN (10,20,25,50)");
                    table.CheckConstraint("CK_Preferences", "Id = 1");
                    table.CheckConstraint("CK_SalaryRulesJson", "SalaryRulesJson IS NULL OR (json_valid(SalaryRulesJson) AND json_type(SalaryRulesJson) IN ('object','array'))");
                });

            migrationBuilder.CreateTable(
                name: "Profile",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    ContactJson = table.Column<string>(type: "TEXT", nullable: false),
                    ExperienceJson = table.Column<string>(type: "TEXT", nullable: false),
                    EducationJson = table.Column<string>(type: "TEXT", nullable: false),
                    ProjectsJson = table.Column<string>(type: "TEXT", nullable: false),
                    CertificationsJson = table.Column<string>(type: "TEXT", nullable: false),
                    LanguagesJson = table.Column<string>(type: "TEXT", nullable: false),
                    AvailabilityJson = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Profile", x => x.Id);
                    table.CheckConstraint("CK_AvailabilityJson", "AvailabilityJson IS NULL OR (json_valid(AvailabilityJson) AND json_type(AvailabilityJson) IN ('object','array'))");
                    table.CheckConstraint("CK_CertificationsJson", "CertificationsJson IS NULL OR (json_valid(CertificationsJson) AND json_type(CertificationsJson) IN ('array'))");
                    table.CheckConstraint("CK_ContactJson", "ContactJson IS NULL OR (json_valid(ContactJson) AND json_type(ContactJson) IN ('object'))");
                    table.CheckConstraint("CK_EducationJson", "EducationJson IS NULL OR (json_valid(EducationJson) AND json_type(EducationJson) IN ('array'))");
                    table.CheckConstraint("CK_ExperienceJson", "ExperienceJson IS NULL OR (json_valid(ExperienceJson) AND json_type(ExperienceJson) IN ('array'))");
                    table.CheckConstraint("CK_LanguagesJson", "LanguagesJson IS NULL OR (json_valid(LanguagesJson) AND json_type(LanguagesJson) IN ('array'))");
                    table.CheckConstraint("CK_Profile", "Id = 1");
                    table.CheckConstraint("CK_ProjectsJson", "ProjectsJson IS NULL OR (json_valid(ProjectsJson) AND json_type(ProjectsJson) IN ('array'))");
                });

            migrationBuilder.CreateTable(
                name: "ResumeBases",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Area = table.Column<string>(type: "TEXT", nullable: false),
                    Language = table.Column<string>(type: "TEXT", nullable: false),
                    TemplateKey = table.Column<string>(type: "TEXT", nullable: false),
                    BaseContentJson = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResumeBases", x => x.Id);
                    table.CheckConstraint("CK_BaseContentJson", "BaseContentJson IS NULL OR (json_valid(BaseContentJson) AND json_type(BaseContentJson) IN ('object','array'))");
                });

            migrationBuilder.CreateTable(
                name: "Skills",
                columns: table => new
                {
                    SkillKey = table.Column<string>(type: "TEXT", nullable: false),
                    Category = table.Column<string>(type: "TEXT", nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", nullable: false),
                    Level = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Skills", x => x.SkillKey);
                    table.CheckConstraint("CK_Level", "Level BETWEEN 0 AND 5");
                });

            migrationBuilder.CreateTable(
                name: "Sources",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SourceKey = table.Column<string>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    LastAttemptAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastSuccessAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    NextRunAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Cursor = table.Column<string>(type: "TEXT", nullable: true),
                    LastErrorCode = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sources", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Jobs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CompanyId = table.Column<int>(type: "INTEGER", nullable: false),
                    PreviousJobId = table.Column<int>(type: "INTEGER", nullable: true),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    Area = table.Column<string>(type: "TEXT", nullable: true),
                    Seniority = table.Column<string>(type: "TEXT", nullable: true),
                    Location = table.Column<string>(type: "TEXT", nullable: true),
                    WorkMode = table.Column<string>(type: "TEXT", nullable: true),
                    Contract = table.Column<string>(type: "TEXT", nullable: true),
                    WorkLanguage = table.Column<string>(type: "TEXT", nullable: true),
                    BrazilEligible = table.Column<bool>(type: "INTEGER", nullable: true),
                    FirstSeenAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ViewedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    DiscardedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    DiscardReason = table.Column<string>(type: "TEXT", nullable: true),
                    Note = table.Column<string>(type: "TEXT", nullable: true),
                    SalaryMinMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    SalaryMaxMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    Currency = table.Column<string>(type: "TEXT", nullable: true),
                    PayPeriod = table.Column<string>(type: "TEXT", nullable: true),
                    GrossMonthlyBrlMinCents = table.Column<long>(type: "INTEGER", nullable: true),
                    GrossMonthlyBrlMaxCents = table.Column<long>(type: "INTEGER", nullable: true),
                    Description = table.Column<string>(type: "TEXT", nullable: true),
                    RequirementsJson = table.Column<string>(type: "TEXT", nullable: true),
                    ApplyUrl = table.Column<string>(type: "TEXT", nullable: true),
                    OverallScore = table.Column<decimal>(type: "TEXT", nullable: true),
                    TechnicalPercent = table.Column<decimal>(type: "TEXT", nullable: true),
                    BreakdownJson = table.Column<string>(type: "TEXT", nullable: true),
                    ScoringVersion = table.Column<string>(type: "TEXT", nullable: true),
                    ScoredAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Jobs", x => x.Id);
                    table.CheckConstraint("CK_BreakdownJson", "BreakdownJson IS NULL OR (json_valid(BreakdownJson) AND json_type(BreakdownJson) IN ('object','array'))");
                    table.CheckConstraint("CK_Brl", "Currency IS 'BRL' OR (GrossMonthlyBrlMinCents IS NULL AND GrossMonthlyBrlMaxCents IS NULL)");
                    table.CheckConstraint("CK_Pay", "SalaryMinMinor >= 0 AND SalaryMaxMinor >= 0 AND SalaryMinMinor <= SalaryMaxMinor");
                    table.CheckConstraint("CK_RequirementsJson", "RequirementsJson IS NULL OR (json_valid(RequirementsJson) AND json_type(RequirementsJson) IN ('object','array'))");
                    table.CheckConstraint("CK_Scores", "CAST(OverallScore AS REAL) BETWEEN 0 AND 100 AND CAST(TechnicalPercent AS REAL) BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "FK_Jobs_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Jobs_Jobs_PreviousJobId",
                        column: x => x.PreviousJobId,
                        principalTable: "Jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Applications",
                columns: table => new
                {
                    JobId = table.Column<int>(type: "INTEGER", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    FirstReplyAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Note = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Applications", x => x.JobId);
                    table.CheckConstraint("CK_Reply", "FirstReplyAt IS NULL OR (SubmittedAt IS NOT NULL AND FirstReplyAt >= SubmittedAt)");
                    table.ForeignKey(
                        name: "FK_Applications_Jobs_JobId",
                        column: x => x.JobId,
                        principalTable: "Jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Listings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    JobId = table.Column<int>(type: "INTEGER", nullable: false),
                    SourceId = table.Column<int>(type: "INTEGER", nullable: false),
                    ExternalKey = table.Column<string>(type: "TEXT", nullable: false),
                    OriginalUrl = table.Column<string>(type: "TEXT", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    FirstSeenAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Listings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Listings_Jobs_JobId",
                        column: x => x.JobId,
                        principalTable: "Jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Listings_Sources_SourceId",
                        column: x => x.SourceId,
                        principalTable: "Sources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StageChanges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    JobId = table.Column<int>(type: "INTEGER", nullable: false),
                    Stage = table.Column<string>(type: "TEXT", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StageChanges", x => x.Id);
                    table.CheckConstraint("CK_Stage", "Stage IN ('Saved','Preparing','Ready','Submitted','UnderReview','InitialContact','HrInterview','TechnicalTest','TechnicalInterview','FinalInterview','OfferReceived','Hired','Rejected','Withdrawn','NoReply','VacancyClosed')");
                    table.ForeignKey(
                        name: "FK_StageChanges_Applications_JobId",
                        column: x => x.JobId,
                        principalTable: "Applications",
                        principalColumn: "JobId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Applications_SubmittedAt",
                table: "Applications",
                column: "SubmittedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_CompanyId",
                table: "Jobs",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_Jobs_PreviousJobId",
                table: "Jobs",
                column: "PreviousJobId");

            migrationBuilder.CreateIndex(
                name: "IX_Listings_JobId",
                table: "Listings",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_Listings_SourceId_ExternalKey",
                table: "Listings",
                columns: new[] { "SourceId", "ExternalKey" },
                unique: true,
                filter: "ClosedAt IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ResumeBases_Area_Language",
                table: "ResumeBases",
                columns: new[] { "Area", "Language" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sources_SourceKey",
                table: "Sources",
                column: "SourceKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StageChanges_JobId_Id",
                table: "StageChanges",
                columns: new[] { "JobId", "Id" });

            foreach (var operation in new[] { "INSERT", "UPDATE OF CompanyId, PreviousJobId" })
            {
                var suffix = operation.Split(' ')[0];
                migrationBuilder.Sql($"""
                    CREATE TRIGGER CheckCycle_{suffix} AFTER {operation} ON Jobs
                    BEGIN
                        SELECT RAISE(ABORT, 'Invalid hiring cycle')
                        WHERE EXISTS (
                            WITH RECURSIVE ancestors(Id, CompanyId, PreviousJobId) AS (
                                SELECT Id, CompanyId, PreviousJobId FROM Jobs WHERE Id = NEW.PreviousJobId
                                UNION
                                SELECT j.Id, j.CompanyId, j.PreviousJobId FROM Jobs j
                                JOIN ancestors a ON j.Id = a.PreviousJobId
                            )
                            SELECT 1 FROM ancestors WHERE Id = NEW.Id OR CompanyId <> NEW.CompanyId
                        ) OR EXISTS (
                            SELECT 1 FROM Jobs WHERE PreviousJobId = NEW.Id AND CompanyId <> NEW.CompanyId
                        );
                    END;
                    """);
            }

            migrationBuilder.Sql("""
                CREATE TRIGGER PreventStageUpdate BEFORE UPDATE ON StageChanges
                BEGIN SELECT RAISE(ABORT, 'Stage history is append-only'); END;
                CREATE TRIGGER PreventStageDelete BEFORE DELETE ON StageChanges
                WHEN EXISTS (SELECT 1 FROM Applications WHERE JobId = OLD.JobId)
                BEGIN SELECT RAISE(ABORT, 'Stage history is append-only'); END;
                CREATE TRIGGER PreserveSubmission BEFORE UPDATE OF SubmittedAt ON Applications
                WHEN OLD.SubmittedAt IS NOT NULL AND NEW.SubmittedAt IS NOT OLD.SubmittedAt
                BEGIN SELECT RAISE(ABORT, 'Submission already confirmed'); END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AnswerTemplates");

            migrationBuilder.DropTable(
                name: "Listings");

            migrationBuilder.DropTable(
                name: "Preferences");

            migrationBuilder.DropTable(
                name: "Profile");

            migrationBuilder.DropTable(
                name: "ResumeBases");

            migrationBuilder.DropTable(
                name: "Skills");

            migrationBuilder.DropTable(
                name: "StageChanges");

            migrationBuilder.DropTable(
                name: "Sources");

            migrationBuilder.DropTable(
                name: "Applications");

            migrationBuilder.DropTable(
                name: "Jobs");

            migrationBuilder.DropTable(
                name: "Companies");
        }
    }
}
