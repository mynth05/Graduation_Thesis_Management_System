using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySql.Data.MySqlClient;
using ThesisManagement.Application.Rounds;

namespace ThesisManagement.Infrastructure.Persistence;

public static class PersistenceRegistration
{
    public static IServiceCollection AddThesisPersistence(this IServiceCollection services, string connectionString)
    {
        var validated = ValidateConnection(connectionString);
        services.AddDbContext<ThesisDbContext>(options => options.UseMySQL(validated));
        services.AddScoped<IThesisRoundRepository, ThesisRoundRepository>();
        services.AddScoped<IRoundRoster, RoundRosterRepository>();
        return services;
    }

    internal static string ValidateConnection(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var settings = new MySqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(settings.Server) || string.IsNullOrWhiteSpace(settings.Database))
            throw new InvalidOperationException("Cần chỉ định máy chủ và cơ sở dữ liệu MySQL.");

        var local = settings.Server is "127.0.0.1" or "::1" or "localhost";
        if (settings.SslMode != MySqlSslMode.VerifyFull &&
            !(local && settings.SslMode is MySqlSslMode.Required or MySqlSslMode.VerifyCA))
            throw new InvalidOperationException("Cần TLS cho MySQL cục bộ và VerifyFull cho kết nối từ xa.");
        settings.PersistSecurityInfo = false;
        return settings.ConnectionString;
    }
}
