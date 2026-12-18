using Microsoft.Extensions.DependencyInjection;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

public sealed class PersistenceConfigurationTests
{
    [Theory]
    [InlineData("Server=localhost;Database=thesis;SslMode=Preferred")]
    [InlineData("Server=db.example.org;Database=thesis;SslMode=Required")]
    [InlineData("Server=localhost;SslMode=Required")]
    public void RejectsUnsafeOrIncompleteSettings(string connection)
    {
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => services.AddThesisPersistence(connection));
    }
}
