namespace ThesisManagement.Domain.Entities;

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
    // UC17: quản trị sửa họ tên.
    public void Rename(string fullName) => FullName = Required(fullName);
    public void Disable() => Status = AccountStatus.Disabled;
    public void Activate() => Status = AccountStatus.Active;

    internal void RequireActive() => Ensure(Status == AccountStatus.Active, "Disabled account.");
}

public sealed class Student : User
{
    public override AccountRole GetRole() => AccountRole.Student;

    private Student() { }

    internal Student(string account, string name, string studentCode, Department? department) : base(account, name)
    {
        StudentCode = Required(studentCode);
        Department = department;
    }

    public string StudentCode { get; private set; } = null!;

    // Sinh viên tạo trước UC18 có thể chưa có bộ môn.
    public Department? Department { get; private set; }

    public void MoveTo(Department department) =>
        Department = department ?? throw new ArgumentNullException(nameof(department));
}

public sealed class Lecturer : User
{
    public override AccountRole GetRole() => AccountRole.Lecturer;

    private Lecturer() { }

    internal Lecturer(string account, string name, Department department) : base(account, name) =>
        Department = department ?? throw new ArgumentNullException(nameof(department));

    public Department Department { get; private set; } = null!;
    // UC17: quản trị chuyển bộ môn.
    public void MoveTo(Department department) =>
        Department = department ?? throw new ArgumentNullException(nameof(department));
}

public sealed class Admin : User
{
    public override AccountRole GetRole() => AccountRole.Admin;

    private Admin() { }

    public Admin(string account, string name) : base(account, name) { }

    public Student CreateStudent(string login, string fullName, string code, Department? department = null)
    {
        RequireActive();
        return new Student(login, fullName, code, department);
    }

    public Lecturer CreateLecturer(string login, string fullName, Department department)
    {
        RequireActive();
        return new Lecturer(login, fullName, department);
    }
}
