using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ThesisManagement.Infrastructure.Persistence;

public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<ThesisDbContext>
{
    public ThesisDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Thesis")
            ?? throw new InvalidOperationException("Cần cấu hình ConnectionStrings__Thesis.");
        var validated = PersistenceRegistration.ValidateConnection(connection);
        return new ThesisDbContext(new DbContextOptionsBuilder<ThesisDbContext>().UseMySQL(validated).Options);
    }
}
