namespace ThesisManagement.Domain.Entities;

// UC18: phần chung của các danh mục. Thêm danh mục mới thì kế thừa lớp này.
public abstract class CatalogItem : Entity
{
    private protected CatalogItem() { }

    private protected CatalogItem(string? code, string name)
    {
        Code = code is null ? null : Required(code);
        Name = Required(name);
    }

    // Bộ môn tạo trước UC18 chưa có mã; quản trị bổ sung khi sửa.
    public string? Code { get; private set; }
    public string Name { get; private set; } = null!;
    public bool IsRetired { get; private set; }

    public void Edit(string code, string name)
    {
        (Code, Name) = (Required(code), Required(name));
    }

    // S2: mục đang được sử dụng không xóa mà chuyển sang Ngừng sử dụng.
    public void Retire() => IsRetired = true;
    public void Restore() => IsRetired = false;
}

public sealed class Faculty : CatalogItem
{
    private Faculty() { }
    public Faculty(string code, string name) : base(code, name) { }
}

public sealed class Department : CatalogItem
{
    private Department() { }
    public Department(string name) : base(null, name) { }
    public Department(string code, string name, Faculty faculty) : base(code, name) => MoveTo(faculty);

    public Faculty? Faculty { get; private set; }

    public void MoveTo(Faculty faculty)
    {
        ArgumentNullException.ThrowIfNull(faculty);
        Ensure(!faculty.IsRetired || faculty.Id == Faculty?.Id, "Retired catalog item.");
        Faculty = faculty;
    }
}