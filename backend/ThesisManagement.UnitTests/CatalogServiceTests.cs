using ThesisManagement.Application.Catalog;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.UnitTests;

public sealed class CatalogServiceTests
{
    private readonly Admin _admin = new("admin", "Admin");
    private readonly FakeStore _store = new();

    private CatalogService Service(User? user = null) =>
        new(_store, new Current(user ?? _admin), TimeProvider.System);

    private Task<CatalogDto> AddFaculty(string code = "CNTT") =>
        Service().AddAsync(CatalogKind.Faculty, new(code, "Công nghệ thông tin", null), default);

    private Task<CatalogDto> AddDepartment(Guid? facultyId, string code = "KHMT") =>
        Service().AddAsync(CatalogKind.Department, new(code, "Khoa học máy tính", facultyId), default);

    [Fact]
    public async Task AddsFacultyAndDepartmentWithJournal()
    {
        var faculty = await AddFaculty();
        var department = await AddDepartment(faculty.Id);
        Assert.Equal(faculty.Id, department.FacultyId);
        Assert.Equal([CatalogAction.Created, CatalogAction.Created], _store.Journal.Select(e => e.Action));
    }

    [Fact]
    public async Task DuplicateCodeIsRejected()
    {
        await AddFaculty();
        await Assert.ThrowsAsync<CatalogException>(() => AddFaculty("cntt"));
        Assert.Single(_store.Items);
    }

    [Theory]
    [InlineData("", "Tên")]
    [InlineData("MA", " ")]
    public async Task MissingFieldIsRejected(string code, string name) =>
        await Assert.ThrowsAsync<CatalogException>(() =>
            Service().AddAsync(CatalogKind.Faculty, new(code, name, null), default));

    [Fact]
    public async Task DepartmentNeedsActiveFaculty()
    {
        await Assert.ThrowsAsync<CatalogException>(() => AddDepartment(null));
        var faculty = await AddFaculty();
        await Service().RetireAsync(CatalogKind.Faculty, faculty.Id, default);
        await Assert.ThrowsAsync<CatalogException>(() => AddDepartment(faculty.Id));
    }

    [Fact]
    public async Task EditKeepsOwnCode()
    {
        var faculty = await AddFaculty();
        var edited = await Service().EditAsync(CatalogKind.Faculty, faculty.Id, new("CNTT", "Tên mới", null), default);
        Assert.Equal("Tên mới", edited.Name);
    }

    [Fact]
    public async Task ItemInUseCanOnlyBeRetired()
    {
        var faculty = await AddFaculty();
        await AddDepartment(faculty.Id);
        await Assert.ThrowsAsync<CatalogException>(() =>
            Service().DeleteAsync(CatalogKind.Faculty, faculty.Id, default));
        Assert.True((await Service().RetireAsync(CatalogKind.Faculty, faculty.Id, default)).IsRetired);
        Assert.False((await Service().RestoreAsync(CatalogKind.Faculty, faculty.Id, default)).IsRetired);
    }

    [Fact]
    public async Task UnusedItemIsDeleted()
    {
        var faculty = await AddFaculty();
        await Service().DeleteAsync(CatalogKind.Faculty, faculty.Id, default);
        Assert.Empty(_store.Items);
        Assert.Equal(CatalogAction.Deleted, _store.Journal[^1].Action);
    }

    [Fact]
    public async Task OnlyAdminCanManage()
    {
        var student = _admin.CreateStudent("s", "S", "s");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            Service(student).AddAsync(CatalogKind.Faculty, new("A", "A", null), default));
    }

    private sealed record Current(User User) : ICurrentUser;

    private sealed class FakeStore : ICatalogStore, ICatalogWorkspace
    {
        public List<CatalogItem> Items { get; } = [];
        public List<CatalogEvent> Journal { get; } = [];

        private IEnumerable<CatalogItem> Of(CatalogKind kind) =>
            Items.Where(i => i is Faculty == (kind == CatalogKind.Faculty));

        public Task<IReadOnlyList<CatalogDto>> ListAsync(CatalogKind kind, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<CatalogDto>>(Of(kind).Select(CatalogDto.From).ToArray());
        public Task<T> ChangeAsync<T>(Func<ICatalogWorkspace, Task<T>> change, CancellationToken token) => change(this);
        public Task<CatalogItem?> FindAsync(CatalogKind kind, Guid id, CancellationToken token) =>
            Task.FromResult(Of(kind).SingleOrDefault(i => i.Id == id));
        public Task<bool> CodeTakenAsync(CatalogKind kind, string code, Guid? exceptId, CancellationToken token) =>
            Task.FromResult(Of(kind).Any(i => i.Id != exceptId &&
                string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase)));
        public Task<bool> InUseAsync(CatalogItem item, CancellationToken token) =>
            Task.FromResult(Items.OfType<Department>().Any(d => d.Faculty?.Id == item.Id));
        public void Add(CatalogItem item) => Items.Add(item);
        public void Remove(CatalogItem item) => Items.Remove(item);
        public void Record(CatalogEvent entry) => Journal.Add(entry);
    }
}