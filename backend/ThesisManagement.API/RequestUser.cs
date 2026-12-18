using System.Security.Claims;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.API;

internal sealed class RequestUser(IHttpContextAccessor accessor, ThesisDbContext db) : ICurrentUser
{
    public User User
    {
        get
        {
            var identity = accessor.HttpContext?.User.Identity as ClaimsIdentity;
            if (identity?.IsAuthenticated != true ||
                !Guid.TryParse(identity.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id))
                throw new UnauthorizedAccessException();

            return db.DomainUsers.Find(id) ?? throw new UnauthorizedAccessException();
        }
    }
}
