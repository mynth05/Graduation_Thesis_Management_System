using ThesisManagement.Application.Progress;
using ThesisManagement.Application.Supervision;
using ThesisManagement.API;
using ThesisManagement.API.Authentication;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Infrastructure.Persistence;
using ThesisManagement.Application.Defense;

var builder = WebApplication.CreateBuilder(args);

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

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment() && args.Contains("--seed-dev"))
{
    var password = app.Configuration["Seed:Password"]
        ?? throw new InvalidOperationException("Cần đặt biến môi trường Seed__Password trước khi seed.");
    await DevelopmentSeed.RunAsync(app.Services, password);
    return;
}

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
