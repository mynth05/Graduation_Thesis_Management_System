using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Application.Catalog;

public enum CatalogKind { Faculty, Department }
public enum CatalogAction { Created, Edited, Retired, Restored, Deleted }

// FacultyId chỉ dùng cho bộ môn.
public sealed record CatalogInput(string Code, string Name, Guid? FacultyId);
public sealed record CatalogDto(Guid Id, string? Code, string Name, bool IsRetired, Guid? FacultyId, string? Faculty)
{
    public static CatalogDto From(CatalogItem item)
    {
        var faculty = (item as Department)?.Faculty;
        return new(item.Id, item.Code, item.Name, item.IsRetired, faculty?.Id, faculty?.Name);
    }
}

public sealed record CatalogEvent(CatalogKind Kind, Guid ItemId, string? Code, string Name, Guid AdminId,
    CatalogAction Action, DateTimeOffset At);

// Lỗi nghiệp vụ có thông báo hiển thị được cho quản trị.
public sealed class CatalogException(string message) : Exception(message);

// Các thao tác trong một giao dịch.
public interface ICatalogWorkspace
{
    Task<CatalogItem?> FindAsync(CatalogKind kind, Guid id, CancellationToken token);
    Task<bool> CodeTakenAsync(CatalogKind kind, string code, Guid? exceptId, CancellationToken token);
    Task<bool> InUseAsync(CatalogItem item, CancellationToken token);
    void Add(CatalogItem item);
    void Remove(CatalogItem item);
    void Record(CatalogEvent entry);
}

public interface ICatalogStore
{
    Task<IReadOnlyList<CatalogDto>> ListAsync(CatalogKind kind, CancellationToken token);
    Task<T> ChangeAsync<T>(Func<ICatalogWorkspace, Task<T>> change, CancellationToken token);
}

// UC18: quản trị thêm, sửa, ngừng sử dụng và xóa khoa, bộ môn.
public sealed class CatalogService(ICatalogStore store, ICurrentUser current, TimeProvider clock)
{
    public Task<IReadOnlyList<CatalogDto>> ListAsync(CatalogKind kind, CancellationToken token)
    {
        RoundAccess.Admin(current);
        return store.ListAsync(kind, token);
    }

    public Task<CatalogDto> AddAsync(CatalogKind kind, CatalogInput input, CancellationToken token)
    {
        var admin = RoundAccess.Admin(current);
        return store.ChangeAsync(async work =>
        {
            var (code, name) = await ValidateAsync(work, kind, input, null, token);
            CatalogItem item = kind == CatalogKind.Faculty
                ? new Faculty(code, name)
                : new Department(code, name, await FacultyAsync(work, input.FacultyId, null, token));
            work.Add(item);
            return Finish(work, kind, item, admin, CatalogAction.Created);
        }, token);
    }

    public Task<CatalogDto> EditAsync(CatalogKind kind, Guid id, CatalogInput input, CancellationToken token) =>
        ChangeAsync(kind, id, CatalogAction.Edited, async (work, item) =>
        {
            var (code, name) = await ValidateAsync(work, kind, input, id, token);
            if (item is Department department)
                department.MoveTo(await FacultyAsync(work, input.FacultyId, department.Faculty?.Id, token));
            item.Edit(code, name);
        }, token);

    public Task<CatalogDto> RetireAsync(CatalogKind kind, Guid id, CancellationToken token) =>
        ChangeAsync(kind, id, CatalogAction.Retired, (_, item) =>
        {
            item.Retire();
            return Task.CompletedTask;
        }, token);

    public Task<CatalogDto> RestoreAsync(CatalogKind kind, Guid id, CancellationToken token) =>
        ChangeAsync(kind, id, CatalogAction.Restored, (_, item) =>
        {
            item.Restore();
            return Task.CompletedTask;
        }, token);

    // S2: chỉ xóa được mục chưa ai dùng.
    public Task DeleteAsync(CatalogKind kind, Guid id, CancellationToken token) =>
        ChangeAsync(kind, id, CatalogAction.Deleted, async (work, item) =>
        {
            if (await work.InUseAsync(item, token))
                throw new CatalogException("Mục đang được sử dụng, chỉ có thể chuyển sang Ngừng sử dụng.");
            work.Remove(item);
        }, token);

    private Task<CatalogDto> ChangeAsync(CatalogKind kind, Guid id, CatalogAction action,
        Func<ICatalogWorkspace, CatalogItem, Task> change, CancellationToken token)
    {
        var admin = RoundAccess.Admin(current);
        return store.ChangeAsync(async work =>
        {
            var item = await work.FindAsync(kind, id, token) ?? throw new KeyNotFoundException();
            await change(work, item);
            return Finish(work, kind, item, admin, action);
        }, token);
    }

    // Bước 4: ghi nhật ký cùng giao dịch với thay đổi.
    private CatalogDto Finish(ICatalogWorkspace work, CatalogKind kind, CatalogItem item, Admin admin,
        CatalogAction action)
    {
        work.Record(new(kind, item.Id, item.Code, item.Name, admin.Id, action, clock.GetUtcNow()));
        return CatalogDto.From(item);
    }

    // Bước 3, S1: kiểm tra dữ liệu bắt buộc và mã không trùng trong cùng loại danh mục.
    private static async Task<(string Code, string Name)> ValidateAsync(ICatalogWorkspace work, CatalogKind kind,
        CatalogInput input, Guid? exceptId, CancellationToken token)
    {
        var code = Text(input.Code, 32, "mã");
        var name = Text(input.Name, 255, "tên");
        if (await work.CodeTakenAsync(kind, code, exceptId, token))
            throw new CatalogException("Mã đã được sử dụng.");
        return (code, name);
    }

    private static async Task<Faculty> FacultyAsync(ICatalogWorkspace work, Guid? id, Guid? currentId,
        CancellationToken token)
    {
        if (id is null) throw new CatalogException("Bộ môn cần thuộc một khoa.");
        if (await work.FindAsync(CatalogKind.Faculty, id.Value, token) is not Faculty faculty)
            throw new CatalogException("Không tìm thấy khoa.");
        return faculty.IsRetired && faculty.Id != currentId
            ? throw new CatalogException("Khoa đã ngừng sử dụng.")
            : faculty;
    }

    private static string Text(string? value, int limit, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new CatalogException($"Thiếu {field}.");
        var text = value.Trim();
        return text.Length <= limit ? text : throw new CatalogException($"Trường {field} vượt quá {limit} ký tự.");
    }
}