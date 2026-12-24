using ThesisManagement.Application.Statistics;
using ThesisManagement.Application.Catalog;
using ThesisManagement.Application.Accounts;
using ThesisManagement.Application.Results;
using ThesisManagement.Application.Grading;
using ThesisManagement.Application.Committees;
using ThesisManagement.Application.PeerReview;
using ThesisManagement.Application.Progress;
using ThesisManagement.Application.Supervision;
using ThesisManagement.API;
using ThesisManagement.API.Authentication;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Infrastructure.Persistence;
using ThesisManagement.Application.Defense;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
});

if (builder.Configuration.GetConnectionString("Thesis") is { } connection)
{
    builder.Services.AddThesisPersistence(connection);
    builder.Services.AddSchoolLogin(builder.Configuration);
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddSingleton<ICreditFileReader, CsvCreditFileReader>();
    var limits = builder.Configuration.GetSection("Uploads").Get<FilePolicy>() ?? new FilePolicy();
    builder.Services.AddSingleton(limits);
    builder.Services.AddScoped<IPrivateFiles, PrivateFiles>();
    builder.Services.AddScoped<IProgressRepository, ProgressRepository>();
    builder.Services.AddScoped<IReviewerRooms, ReviewerRooms>();
    builder.Services.AddScoped<ProgressPublisher>();
    var days = builder.Configuration.GetSection("ReminderDays").Get<int[]>();
    builder.Services.AddSingleton(days is null ? ReminderSchedule.Default : new ReminderSchedule(days));
    builder.Services.AddScoped<IPublishedOutcomes, PublishedOutcomes>();
    builder.Services.AddScoped<IScoreTasks, ScoreTasks>();
    builder.Services.AddScoped<ReminderPlanner>();
    builder.Services.AddScoped<IReminderJob, ReminderJob>();
    builder.Services.AddHostedService<ReminderWorker>();
    builder.Services.AddScoped<ProgressService>();
    builder.Services.AddScoped<ChatService>();
    builder.Services.AddScoped<IRoundDirectory, RoundDirectory>();
    builder.Services.AddScoped<SupervisionRepository>();
    builder.Services.AddScoped<DefenseRepository>();
    builder.Services.AddScoped<IDefenseRepository>(sp => sp.GetRequiredService<DefenseRepository>());
    builder.Services.AddScoped<IDefenseJournal>(sp => sp.GetRequiredService<DefenseRepository>());
    builder.Services.AddScoped<IDefenseObserver, DefenseAlerts>();
    builder.Services.AddScoped<IDefenseObserver, DefenseAudit>();
    builder.Services.AddScoped<DefensePublisher>();
    builder.Services.AddScoped<DefenseEligibilityService>();
    builder.Services.AddScoped<ISupervisionRepository>(sp => sp.GetRequiredService<SupervisionRepository>());
    builder.Services.AddScoped<IRegistrationJournal>(sp => sp.GetRequiredService<SupervisionRepository>());
    builder.Services.AddScoped<IRegistrationObserver, RegistrationAlerts>();
    builder.Services.AddScoped<IRegistrationObserver, RegistrationAudit>();
    builder.Services.AddScoped<RegistrationPublisher>();
    builder.Services.AddScoped<SupervisionService>();
    builder.Services.AddScoped<CreditService>();
    builder.Services.AddScoped<IEligibilityChecker, EligibilityChecker>();
    builder.Services.AddScoped<ReviewAssignmentRepository>();
    builder.Services.AddScoped<IReviewAssignmentRepository>(sp => sp.GetRequiredService<ReviewAssignmentRepository>());
    builder.Services.AddScoped<IReviewAssignmentJournal>(sp => sp.GetRequiredService<ReviewAssignmentRepository>());
    builder.Services.AddScoped<IReviewAssignmentObserver, ReviewAssignmentAlerts>();
    builder.Services.AddScoped<IReviewAssignmentObserver, ReviewAssignmentAudit>();
    builder.Services.AddScoped<ReviewAssignmentPublisher>();
    builder.Services.AddScoped<ReviewAssignmentService>();
    builder.Services.AddScoped<IReviewAccessStore, ReviewAccessRepository>();
    builder.Services.AddScoped<ReviewAccessService>();
    builder.Services.AddScoped<ReviewDossierService>();
    builder.Services.AddScoped<ReviewEvaluationRepository>();
    builder.Services.AddScoped<IReviewEvaluationRepository>(sp => sp.GetRequiredService<ReviewEvaluationRepository>());
    builder.Services.AddScoped<IReviewEvaluationJournal>(sp => sp.GetRequiredService<ReviewEvaluationRepository>());
    builder.Services.AddScoped<IReviewEvaluationObserver, ReviewEvaluationAlerts>();
    builder.Services.AddScoped<IReviewEvaluationObserver, ReviewEvaluationAudit>();
    builder.Services.AddScoped<ReviewEvaluationPublisher>();
    builder.Services.AddScoped<ReviewEvaluationService>();
    builder.Services.AddScoped<CommitteeRepository>();
    builder.Services.AddScoped<ICommitteeRepository>(sp => sp.GetRequiredService<CommitteeRepository>());
    builder.Services.AddScoped<ICommitteeJournal>(sp => sp.GetRequiredService<CommitteeRepository>());
    builder.Services.AddScoped<ICommitteeObserver, CommitteeAlerts>();
    builder.Services.AddScoped<ICommitteeObserver, CommitteeAudit>();
    builder.Services.AddScoped<CommitteePublisher>();
    builder.Services.AddScoped<CommitteeService>();
    builder.Services.AddScoped<ICommitteeDossierStore, CommitteeDossierRepository>();
    builder.Services.AddScoped<CommitteeDossierService>();
    // Strategy tổng hợp điểm hội đồng; đổi sang MedianOfThreeSheets nếu khoa quy định lấy trung vị.
    builder.Services.AddSingleton<ThesisManagement.Domain.Entities.IDefenseScoreStrategy,
        ThesisManagement.Domain.Entities.AverageOfThreeSheets>();
    builder.Services.AddScoped<GradingRepository>();
    builder.Services.AddScoped<IGradingRepository>(sp => sp.GetRequiredService<GradingRepository>());
    builder.Services.AddScoped<IGradingJournal>(sp => sp.GetRequiredService<GradingRepository>());
    builder.Services.AddScoped<GradingService>();
    // Bước 3: trọng số đọc từ tệp cấu hình; tổng khác 1 thì không khởi động.
    var weights = builder.Configuration.GetSection("Grading:Weights").Get<WeightOptions>()
        ?? throw new InvalidOperationException("Cần cấu hình Grading:Weights.");
    builder.Services.AddSingleton(new ThesisManagement.Domain.ValueObjects.ScoreWeights(
        weights.Supervisor, weights.Reviewer, weights.Defense));
    builder.Services.AddScoped<ResultRepository>();
    builder.Services.AddScoped<IResultRepository>(sp => sp.GetRequiredService<ResultRepository>());
    builder.Services.AddScoped<IResultJournal>(sp => sp.GetRequiredService<ResultRepository>());
    builder.Services.AddScoped<ResultService>();
    builder.Services.AddScoped<IAccountStore, AccountStore>();
    builder.Services.AddSingleton(builder.Configuration.GetSection("AccountImport").Get<AccountImportLimits>()
        ?? new AccountImportLimits());
    builder.Services.AddScoped<AccountService>();
    builder.Services.AddScoped<ICatalogStore, CatalogStore>();
    builder.Services.AddScoped<CatalogService>();
    builder.Services.AddScoped<IStatisticsStore, StatisticsStore>();
    builder.Services.AddScoped<StatisticsService>();

    var options = builder.Configuration.GetSection("Rounds").Get<RoundOptions>()
        ?? throw new InvalidOperationException("Cần cấu hình hạn mức hướng dẫn mặc định.");
    builder.Services.AddSingleton(options);
    builder.Services.AddScoped<ThesisRoundService>();
    builder.Services.AddScoped<IRoundSchedule>(provider => provider.GetRequiredService<ThesisRoundService>());
}
else
{
    throw new InvalidOperationException("Cần cấu hình ConnectionStrings__Thesis để chạy API.");
}

builder.Services.AddControllers(options => options.Filters.Add<BusinessErrorFilter>());
builder.Services.AddSchoolOpenApi();
builder.Services.AddSignalR();
builder.Services.AddSingleton<Microsoft.AspNetCore.SignalR.IUserIdProvider, SubjectIdentifier>();
builder.Services.AddSingleton<IProgressObserver, LiveNotices>();

var app = builder.Build();

if (app.Environment.IsDevelopment() && args.Contains("--demo-local"))
    await DemoData.InitializeAsync(app.Services, Environment.GetEnvironmentVariable("GTMS_DEMO_PASSWORD") ?? "");

app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Quản lý đồ án v1"));
}

app.UseWebSockets();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<ChatHub>("/hubs/chat", options => options.CloseOnAuthenticationExpiration = true);

if (app.Environment.IsDevelopment() && args.Contains("--seed-dev"))
{
    var password = app.Configuration["Seed:Password"]
        ?? throw new InvalidOperationException("Cần đặt biến môi trường Seed__Password trước khi seed.");
    await DevelopmentSeed.RunAsync(app.Services, password);
    return;
}

app.Run();

public partial class Program;
