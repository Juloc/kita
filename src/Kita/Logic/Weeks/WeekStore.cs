using System.Text.Json;
using Base.Core;
using Base.Data;
using Npgsql;

namespace Kita.Weeks;

/// <summary>A line as the undo keeps it.</summary>
public sealed record StoredLine(Guid Id, int Day, string Slot, int Position, Guid? Entry, string Text);

/// <summary>A week or template before a change. <paramref name="Rev"/> is the rev the change left, so a later change is never overwritten; <paramref name="Ai"/> says the change came through the tool door; <paramref name="Created"/>: the change made the template.</summary>
public sealed record WeekState(int Rev, bool Ai, bool Created, Guid? Theme, string Title, IReadOnlyList<StoredLine> Items);

/// <summary>
/// Writing weeks and templates. Every statement names the person (DATA-03). A write service first locks the person's row (<see cref="LockAsync"/>), so two calls never make two rows of one week or pass a limit together.
/// </summary>
public static class WeekStore
{
    public static async ValueTask LockAsync(SqlTx tx, Guid person, CancellationToken ct) =>
        await tx.ExecAsync("select 1 from users where id = $1 for update", ct, person);

    /// <summary>The id of the person's week of this Monday, or null when nothing was stored for it.</summary>
    public static async ValueTask<Guid?> FindAsync(SqlTx tx, Guid person, DateOnly monday, CancellationToken ct)
    {
        var rows = await tx.QueryAsync("select id from kt_weeks where user_id = $1 and monday = $2", static r => r.GetGuid(0), ct, person, monday);
        return rows.Count == 1 ? rows[0] : null;
    }

    /// <summary>The week of this Monday, made when there is none (after <see cref="LockAsync"/>).</summary>
    public static async ValueTask<Guid> EnsureAsync(SqlTx tx, Guid person, DateOnly monday, CancellationToken ct)
    {
        if (await FindAsync(tx, person, monday, ct) is { } found) return found;
        var id = Ids.New();
        await tx.ExecAsync("insert into kt_weeks (id, user_id, monday) values ($1, $2, $3)", ct, id, person, monday);
        return id;
    }

    public static async ValueTask<IReadOnlyList<StoredLine>> LinesAsync(SqlTx tx, Guid week, Guid person, CancellationToken ct) =>
        await tx.QueryAsync("select id, day, slot, position, entry_id, text from kt_week_items where week_id = $1 and user_id = $2 order by day, slot, position",
            r => new StoredLine(r.GetGuid(0), r.GetInt32(1), r.GetString(2), r.GetInt32(3), r.IsDBNull(4) ? null : r.GetGuid(4), r.GetString(5)), ct, week, person);

    public static async ValueTask<WeekState> StateAsync(SqlTx tx, Guid week, Guid person, CancellationToken ct)
    {
        var head = (await tx.QueryAsync("select theme_id, title, rev from kt_weeks where id = $1 and user_id = $2",
            r => (Theme: r.IsDBNull(0) ? (Guid?)null : r.GetGuid(0), Title: r.GetString(1), Rev: r.GetInt32(2)), ct, week, person))[0];
        return new WeekState(head.Rev, false, false, head.Theme, head.Title, await LinesAsync(tx, week, person, ct));
    }

    /// <summary>Closes a change: raises the rev and keeps the state before it for the Undo. Returns the new rev.</summary>
    public static async ValueTask<int> DoneAsync(SqlTx tx, Guid week, Guid person, WeekState before, bool created, bool ai, CancellationToken ct)
    {
        var rev = before.Rev + 1;
        await tx.ExecAsync("update kt_weeks set rev = $3, undo = $4::jsonb, changed_at = clock_timestamp() where id = $1 and user_id = $2",
            ct, week, person, rev, JsonSerializer.Serialize(before with { Rev = rev, Created = created, Ai = ai }));
        return rev;
    }

    /// <summary>
    /// Takes back the last change of a week or template. False: there is nothing to take back (none, another rev than <paramref name="rev"/>, or changed since), and with <paramref name="onlyAi"/> also when a person made the last change.
    /// </summary>
    public static async ValueTask<bool> UndoAsync(SqlTx tx, Guid week, Guid person, int? rev, bool onlyAi, CancellationToken ct)
    {
        var rows = await tx.QueryAsync("select rev, undo::text from kt_weeks where id = $1 and user_id = $2 and undo is not null",
            r => (Rev: r.GetInt32(0), State: r.GetString(1)), ct, week, person);
        if (rows.Count != 1) return false;
        var state = JsonSerializer.Deserialize<WeekState>(rows[0].State)!;
        if (state.Rev != rows[0].Rev || (rev is { } wanted && wanted != state.Rev) || (onlyAi && !state.Ai)) return false;
        if (state.Created)
        {
            await tx.ExecAsync("delete from kt_weeks where id = $1 and user_id = $2 and monday is null", ct, week, person);
            return true;
        }
        await tx.ExecAsync("delete from kt_week_items where week_id = $1 and user_id = $2", ct, week, person);
        // an entry deleted since, or a theme that is gone, becomes empty; the line keeps its title
        foreach (var l in state.Items)
            await tx.ExecAsync("insert into kt_week_items (id, week_id, user_id, day, slot, position, entry_id, text) values ($1, $2, $3, $4, $5, $6, (select id from kt_entries where id = $7 and user_id = $3), $8)",
                ct, l.Id, week, person, l.Day, l.Slot, l.Position, l.Entry, l.Text);
        await tx.ExecAsync("update kt_weeks set theme_id = (select id from kt_themes where id = $3 and user_id = $2), title = $4, rev = rev + 1, undo = null, changed_at = clock_timestamp() where id = $1 and user_id = $2",
            ct, week, person, state.Theme, state.Title);
        return true;
    }

    /// <summary>Numbers the lines of one day and group 1, 2, 3 in the order of <paramref name="ids"/>.</summary>
    public static async ValueTask OrderAsync(SqlTx tx, Guid person, int day, string slot, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        for (var i = 0; i < ids.Count; i++)
            await tx.ExecAsync("update kt_week_items set day = $3, slot = $4, position = $5 where id = $1 and user_id = $2", ct, ids[i], person, day, slot, i + 1);
    }

    /// <summary>
    /// Adds the lines of a week or template behind the lines of another week of the same person; nothing is overwritten. The target takes theme and title only where it has none. False: a day would pass its limit (nothing is written).
    /// </summary>
    public static async ValueTask<bool> AppendAsync(SqlTx tx, Guid source, Guid target, Guid person, CancellationToken ct)
    {
        var add = await LinesAsync(tx, source, person, ct);
        var have = await LinesAsync(tx, target, person, ct);
        var counts = have.GroupBy(l => (l.Day, l.Slot)).ToDictionary(g => g.Key, g => g.Count());
        if (add.GroupBy(l => (l.Day, l.Slot)).Any(g => g.Count() + counts.GetValueOrDefault(g.Key) > WeekRules.Limit(g.Key.Slot))) return false;
        foreach (var l in add)
        {
            var position = counts.GetValueOrDefault((l.Day, l.Slot)) + 1;
            counts[(l.Day, l.Slot)] = position;
            await tx.ExecAsync("insert into kt_week_items (id, week_id, user_id, day, slot, position, entry_id, text) values ($1, $2, $3, $4, $5, $6, $7, $8)",
                ct, Ids.New(), target, person, l.Day, l.Slot, position, l.Entry, l.Text);
        }
        await tx.ExecAsync("""
            update kt_weeks t set theme_id = coalesce(t.theme_id, s.theme_id), title = case when t.title = '' then s.title else t.title end
            from kt_weeks s where t.id = $1 and t.user_id = $3 and s.id = $2 and s.user_id = $3
            """, ct, target, source, person);
        return true;
    }
}
