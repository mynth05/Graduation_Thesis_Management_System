using ThesisManagement.API;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

if (builder.Configuration.GetConnectionString("Thesis") is { } connection)
{
    builder.Services.AddThesisPersistence(connection);
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICurrentUser, RequestUser>();
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddSingleton<ICreditFileReader, CsvCreditFileReader>();
    builder.Services.AddScoped<CreditService>();
    builder.Services.AddScoped<IEligibilityChecker, EligibilityChecker>();

    var options = builder.Configuration.GetSection("Rounds").Get<RoundOptions>()
        ?? throw new InvalidOperationException("Cần cấu hình hạn mức hướng dẫn mặc định.");
    builder.Services.AddSingleton(options);
    builder.Services.AddScoped<ThesisRoundService>();
    builder.Services.AddScoped<IRoundSchedule>(provider => provider.GetRequiredService<ThesisRoundService>());
}

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
