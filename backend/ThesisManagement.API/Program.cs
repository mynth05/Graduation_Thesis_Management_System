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

var app = builder.Build();

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Quản lý đồ án v1"));
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

if (app.Environment.IsDevelopment() && args.Contains("--seed-dev"))
{
    await DevelopmentSeed.RunAsync(app.Services);
    return;
}

app.Run();

public partial class Program;
