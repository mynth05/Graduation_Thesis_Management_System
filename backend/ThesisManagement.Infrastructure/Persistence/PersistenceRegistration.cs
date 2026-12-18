using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ThesisManagement.Application.Rounds;

namespace ThesisManagement.Infrastructure.Persistence;

public static class PersistenceRegistration
{
    public static IServiceCollection AddThesisPersistence(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        services.AddDbContext<ThesisDbContext>(options => options.UseMySQL(connectionString));
        services.AddScoped<IThesisRoundRepository, ThesisRoundRepository>();
        services.AddScoped<IRoundRoster, RoundRosterRepository>();
        return services;
    }
}
