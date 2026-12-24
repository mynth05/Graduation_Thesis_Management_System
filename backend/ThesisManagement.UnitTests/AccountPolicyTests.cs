using ThesisManagement.Application.Authentication;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.UnitTests;

public sealed class AccountPolicyTests
{
    private readonly CampusEmailPolicy _policy = new(["campus.test", "student.campus.test"]);

    [Theory]
    [InlineData("s@STUDENT.campus.test", true)]
    [InlineData("a@campus.test", true)]
    [InlineData("s@other.campus.test", false)]
    [InlineData("s@campus.test.example", false)]
    [InlineData("s@fakecampus.test", false)]
    [InlineData("X <s@campus.test>", false)]
    [InlineData("not-an-email", false)]
    [InlineData(null, false)]
    public void OnlyExplicitSchoolDomainsAreAccepted(string? email, bool allowed) =>
        Assert.Equal(allowed, _policy.Accepts(email));

    [Fact]
    public void PolymorphicRolesMatchJwtPolicies()
    {
        var admin = new Admin("a", "A");
        User[] users = [admin, admin.CreateStudent("s", "S", "01"),
            admin.CreateLecturer("l", "L", new Department("IT"))];
        Assert.Equal(new[] { AccountRoles.AdminRole, AccountRoles.StudentRole, AccountRoles.LecturerRole },
            users.Select(user => user.GetRole().ToString()));
    }

    [Fact]
    public void DomainUserIsTheSourceOfAccountRole()
    {
        var admin = new Admin("admin", "Administrator");
        Assert.Equal("Admin", AccountRoles.For(admin));
        Assert.Equal("Lecturer", AccountRoles.For(admin.CreateLecturer("l", "L", new Department("IT"))));
        Assert.Equal("Student", AccountRoles.For(admin.CreateStudent("s", "S", "001")));
    }
}
