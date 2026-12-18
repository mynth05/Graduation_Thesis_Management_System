using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

internal sealed class MySqlFactAttribute : FactAttribute
{
    public MySqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("THESIS_TEST_MYSQL")))
            Skip = "Cần THESIS_TEST_MYSQL trỏ tới máy chủ MySQL kiểm thử riêng.";
    }
}

internal sealed class MySqlDatabase : IAsyncDisposable
{
    private readonly string _name = $"gtms_test_{Guid.NewGuid():N}";
    private readonly MySqlConnection _server;
    private readonly DbContextOptions<ThesisDbContext> _options;
    internal string ConnectionString { get; }
    private bool _created;

    private MySqlDatabase()
    {
        var connection = new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("THESIS_TEST_MYSQL"));
        if (!string.IsNullOrEmpty(connection.Database))
            throw new InvalidOperationException("Chuỗi kiểm thử không được chỉ định database.");
        connection.Pooling = false;
        _server = new MySqlConnection(connection.ConnectionString);
        connection.Database = _name;
        ConnectionString = connection.ConnectionString;
        _options = new DbContextOptionsBuilder<ThesisDbContext>().UseMySQL(ConnectionString).Options;
    }

    public ThesisDbContext CreateContext() => new(_options);

    public static async Task<MySqlDatabase> CreateAsync()
    {
        var database = new MySqlDatabase();
        try
        {
            await database._server.OpenAsync();
            await database.ExecuteAsync($"CREATE DATABASE `{database._name}` CHARACTER SET utf8mb4");
            database._created = true;
            await using var db = database.CreateContext();
            await db.Database.MigrateAsync();
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var command = new MySqlCommand(sql, _server);
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_created)
            {
                await ExecuteAsync($"DROP DATABASE `{_name}`");
                _created = false;
            }
        }
        finally
        {
            await _server.DisposeAsync();
        }
    }
}
