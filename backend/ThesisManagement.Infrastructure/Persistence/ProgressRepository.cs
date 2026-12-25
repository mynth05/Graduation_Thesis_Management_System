using System.Data;
using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Progress;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Persistence;

public sealed class ProgressRepository(ThesisDbContext db, ProgressPublisher publisher) : IProgressRepository
{
    public Task<ThesisItem[]> ListAsync(Guid userId, CancellationToken token) =>
        db.Set<Thesis>().Where(t => t.Student.Id == userId || t.Supervisor.Id == userId)
            .Select(t => new ThesisItem(t.Id, t.Student.FullName, t.Round.Name) { RoundId = t.Round.Id }).ToArrayAsync(token);

    public async Task<RoomDto[]> RoomsAsync(Guid userId, DateTimeOffset now, CancellationToken token)
    {
        var rooms = await db.Set<ChatBox>().AsNoTracking()
            .Where(c => c.LecturerId == userId || EF.Property<Thesis>(c, "_thesis").Student.Id == userId)
            .Include("_thesis.Round").Include("_thesis.Student").ToListAsync(token);
        var ids = rooms.Select(c => c.LecturerId).Distinct().ToArray();
        var lecturers = await db.DomainUsers.Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, token);
        return rooms.Select(c => new RoomDto(c.Id, c.GetThesisId(), c.LecturerId, c.IsClosed(now))
        {
            Partner = c.LecturerId == userId ? c.GetStudentName() : lecturers[c.LecturerId],
            Round = c.GetRoundName()
        }).ToArray();
    }

    public Task<NoticeDto[]> NoticesAsync(Guid userId, CancellationToken token) =>
        db.Set<Notification>().Where(n => n.RecipientId == userId).OrderByDescending(n => n.CreatedAt)
            .Select(n => new NoticeDto(n.Id, n.Body, n.CreatedAt, n.Type, n.ReadAt)).ToArrayAsync(token);

    public async Task MarkReadAsync(User actor, Guid id, DateTimeOffset now, CancellationToken token)
    {
        var notice = await db.Set<Notification>().SingleOrDefaultAsync(
            n => n.Id == id && n.RecipientId == actor.Id, token) ?? throw new KeyNotFoundException();
        notice.MarkRead(actor, now);
        await db.SaveChangesAsync(token);
    }

    private IQueryable<Thesis> SelectThesis(Guid id, bool room) => room
        ? db.Set<Thesis>().Where(t => db.Set<ChatBox>().Any(c => c.Id == id && EF.Property<Guid>(c, "ThesisId") == t.Id))
        : db.Set<Thesis>().Where(t => t.Id == id);

    internal static IQueryable<Thesis> WithProgress(IQueryable<Thesis> query) => query
        .Include(t => t.Round).Include(t => t.Student).Include(t => t.Supervisor)
        .Include(t => t.Progress).ThenInclude(s => s.Versions).Include("Progress._comment")
        .Include(t => t.Reports).AsSplitQuery();

    private async Task<Thesis> LoadAsync(Guid id, bool room, bool tracked, CancellationToken token)
    {
        var query = SelectThesis(id, room);
        if (!tracked) query = query.AsNoTrackingWithIdentityResolution();
        query = room ? query.Include(t => t.Round).Include(t => t.Student).Include(t => t.Supervisor)
            .Include("_chats._messages").AsSplitQuery() : WithProgress(query);
        return await query.SingleOrDefaultAsync(token) ?? throw new KeyNotFoundException();
    }

    public async Task<Thesis> ReadAsync(Guid id, bool room, CancellationToken token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var result = await LoadAsync(id, room, false, token);
        await tx.CommitAsync(token);
        return result;
    }

    public async Task<T> ChangeAsync<T>(Guid id, bool room, Func<Thesis, (T Result, ProgressEvent? Event)> update,
        CancellationToken token)
    {
        (T Result, ProgressEvent? Event) change;
        await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token))
        {
            try
            {
                var roundId = await SelectThesis(id, room).Select(t => t.Round.Id).SingleOrDefaultAsync(token);
                if (roundId == Guid.Empty) throw new KeyNotFoundException();
                await db.Database.SqlQuery<Guid>($"SELECT Id FROM Rounds WHERE Id = {roundId} FOR UPDATE")
                    .ToListAsync(token);
                // UC09 khóa Theses. Giữ thứ tự Rounds rồi Theses và đọc lại sau khi lấy khóa.
                if (!room)
                    await db.Database.SqlQuery<Guid>($"SELECT Id FROM Theses WHERE Id = {id} FOR UPDATE")
                        .ToListAsync(token);
                change = update(await LoadAsync(id, room, true, token));
                if (change.Event is not null) db.Add(change.Event.Notice);
                await db.SaveChangesAsync(token);
                await tx.CommitAsync(token);
            }
            finally { db.ChangeTracker.Clear(); }
        }
        if (change.Event is not null) await publisher.PublishAsync(change.Event);
        return change.Result;
    }
}
