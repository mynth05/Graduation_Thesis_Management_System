using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Catalog;

namespace ThesisManagement.API.Controllers;

// UC18: kind là Faculty (khoa) hoặc Department (bộ môn).
[ApiController]
[Authorize(Policy = AccountRoles.AdminRole)]
[Route("api/catalog/{kind}")]
public sealed class CatalogController(CatalogService service) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<CatalogDto>> List(CatalogKind kind, CancellationToken token) =>
        service.ListAsync(kind, token);

    [HttpPost]
    public Task<CatalogDto> Add(CatalogKind kind, CatalogInput input, CancellationToken token) =>
        service.AddAsync(kind, input, token);

    [HttpPut("{id:guid}")]
    public Task<CatalogDto> Edit(CatalogKind kind, Guid id, CatalogInput input, CancellationToken token) =>
        service.EditAsync(kind, id, input, token);

    [HttpPost("{id:guid}/retire")]
    public Task<CatalogDto> Retire(CatalogKind kind, Guid id, CancellationToken token) =>
        service.RetireAsync(kind, id, token);

    [HttpPost("{id:guid}/restore")]
    public Task<CatalogDto> Restore(CatalogKind kind, Guid id, CancellationToken token) =>
        service.RestoreAsync(kind, id, token);

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(CatalogKind kind, Guid id, CancellationToken token)
    {
        await service.DeleteAsync(kind, id, token);
        return NoContent();
    }
}