global using ThesisManagement.Domain.Common;
global using ThesisManagement.Domain.Enums;
global using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.Domain.Common;

public abstract class Entity
{
    public Guid Id { get; private set; } = Guid.NewGuid();

    protected static string Required(string value) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("Value required.") : value.Trim();

    protected static void Ensure(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }
}
