namespace ThesisManagement.Domain.Entities;

public sealed class Department(string name) : Entity
{
    public string Name { get; private set; } = Required(name);
}

public abstract class User : Entity
{
    private protected User() { }

    private protected User(string accountName, string fullName)
    {
        AccountName = Required(accountName);
        FullName = Required(fullName);
    }

    public string AccountName { get; private set; } = null!;
    public string FullName { get; private set; } = null!;
    public AccountStatus Status { get; private set; }
    public abstract AccountRole GetRole();
    public void Disable() => Status = AccountStatus.Disabled;
    public void Activate() => Status = AccountStatus.Active;

    internal void RequireActive() => Ensure(Status == AccountStatus.Active, "Disabled account.");
}

public sealed class Student : User
{
    public override AccountRole GetRole() => AccountRole.Student;

    private Student() { }

    internal Student(string account, string name, string studentCode) : base(account, name) =>
        StudentCode = Required(studentCode);

    public string StudentCode { get; private set; } = null!;
}

public sealed class Lecturer : User
{
    public override AccountRole GetRole() => AccountRole.Lecturer;

    private Lecturer() { }

    internal Lecturer(string account, string name, Department department) : base(account, name) =>
        Department = department ?? throw new ArgumentNullException(nameof(department));

    public Department Department { get; private set; } = null!;
}

public sealed class Admin : User
{
    public override AccountRole GetRole() => AccountRole.Admin;

    private Admin() { }

    public Admin(string account, string name) : base(account, name) { }

    public Student CreateStudent(string login, string fullName, string code)
    {
        RequireActive();
        return new Student(login, fullName, code);
    }

    public Lecturer CreateLecturer(string login, string fullName, Department department)
    {
        RequireActive();
        return new Lecturer(login, fullName, department);
    }
}
