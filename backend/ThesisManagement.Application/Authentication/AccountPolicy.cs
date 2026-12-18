using System.Net.Mail;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Application.Authentication;

public sealed class CampusEmailPolicy
{
    private readonly HashSet<string> _domains;

    public CampusEmailPolicy(IEnumerable<string> domains)
    {
        _domains = new HashSet<string>(domains.Select(d => d.Trim()), StringComparer.OrdinalIgnoreCase);
        if (_domains.Count == 0 || _domains.Any(d => Uri.CheckHostName(d) != UriHostNameType.Dns))
            throw new ArgumentException("Cần cấu hình tên miền email của trường.", nameof(domains));
    }

    public bool Accepts(string? email) =>
        email is { Length: > 0 and <= 254 } && MailAddress.TryCreate(email, out var address) &&
        address.Address == email && _domains.Contains(address.Host);
}

public static class AccountRoles
{
    public const string AdminRole = nameof(Admin);
    public const string LecturerRole = nameof(Lecturer);
    public const string StudentRole = nameof(Student);

    public static string For(User user) => user switch
    {
        Admin => AdminRole,
        Lecturer => LecturerRole,
        Student => StudentRole,
        _ => throw new InvalidOperationException("Loại tài khoản chưa được hỗ trợ.")
    };
}
