using System.Text.Json.Nodes;
using Base.Core;
using Base.Data;
using Base.Service;
using Kita.Entries;

namespace Kita.Weeks;

/// <summary>What a write did: the week or template (<paramref name="Id"/>), the state number to take exactly this change back, and the line it made.</summary>
public sealed record WeekDone(Guid Id, int Rev, Guid? Item = null);

/// <summary>The frame of every change of one week or template: lock, keep the state before, record it for an AI's person.</summary>
internal static class WeekChange
{
    public const string Entity = "week";

    public static DateOnly Monday<TIn>(Call<TIn> c, DateOnly? day, TimeProvider clock, Zones zones) =>
        WeekRules.MondayOf(day ?? WeekRules.Today(clock.GetUtcNow(), zones.For(c.Caller)));

    public static async ValueTask<WeekDone> DoneAsync<TIn>(Call<TIn> c, Guid week, WeekState before, Guid? item = null, bool created = false)
    {
        var rev = await WeekStore.DoneAsync(c.Tx, week, c.UserId, before, created, c.Recording, c.Ct);
        if (c.Recording)
            c.Changed(created ? "create" : "update", Entity, week.ToString("D"), created ? null : Shown(before), Shown(await WeekStore.StateAsync(c.Tx, week, c.UserId, c.Ct)));
        return new WeekDone(week, rev, item);
    }

    // what "what my AI did" shows: theme, title and the lines with their titles
    private static JsonNode Shown(WeekState s) => new JsonObject
    {
        ["theme"] = s.Theme?.ToString("D"),
        ["title"] = s.Title,
        ["items"] = new JsonArray([.. s.Items.Select(l => (JsonNode)new JsonObject { ["day"] = l.Day, ["group"] = l.Slot, ["title"] = l.Text })]),
    };
}

/// <summary>An entry of the person, or a free text (exactly one of both), for a day (1 Monday to 5 Friday) of a week in the circle or the offers.</summary>
public sealed record PlanInput(int Day, string Group, DateOnly? Week = null, Guid? Entry = null, string? Text = null);

/// <summary>Puts a line at the end of a day's group. Another person's entry, or one in the bin, is not found.</summary>
[Tool(Main = true)]
public sealed class PlanItem(TimeProvider clock, Zones zones) : Service<PlanInput, WeekDone>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoWeekChange) };

    protected override async ValueTask<Result<WeekDone>> Run(Call<PlanInput> c)
    {
        var p = c.In;
        if (p.Week is { } w && !WeekRules.InRange(w)) return WeekErrors.Date();
        var v = new Validator();
        if (p.Day is < 1 or > WeekRules.Days) v.Fail("day", Validator.OutOfRange);
        var slot = v.OneOf("group", p.Group, WeekRules.Slots);
        var text = v.OptionalText("text", p.Text, WeekRules.MaxText);
        if (v.Error is { } wrong) return wrong;
        if (p.Entry is null == (text.Length == 0)) return WeekErrors.Line();
        await WeekStore.LockAsync(c.Tx, c.UserId, c.Ct);
        if (p.Entry is { } entry)
        {
            var titles = await c.Tx.QueryAsync("select title from kt_entries where id = $1 and user_id = $2 and deleted_at is null", static r => r.GetString(0), c.Ct, entry, c.UserId);
            if (titles.Count != 1) return Error.NotFound();
            text = titles[0];
        }
        var week = await WeekStore.EnsureAsync(c.Tx, c.UserId, WeekChange.Monday(c, p.Week, clock, zones), c.Ct);
        var before = await WeekStore.StateAsync(c.Tx, week, c.UserId, c.Ct);
        var count = before.Items.Count(l => l.Day == p.Day && l.Slot == slot);
        if (count >= WeekRules.Limit(slot)) return WeekErrors.Full();
        var id = Ids.New();
        await c.Tx.ExecAsync("insert into kt_week_items (id, week_id, user_id, day, slot, position, entry_id, text) values ($1, $2, $3, $4, $5, $6, $7, $8)",
            c.Ct, id, week, c.UserId, p.Day, slot, count + 1, p.Entry, text);
        return await WeekChange.DoneAsync(c, week, before, id);
    }
}

/// <summary>Moves a line: another day, another group, another position (1 is first). What is not given stays; a line that changes day or group goes to the end unless a position is given.</summary>
public sealed record MoveInput(Guid Item, int? Day = null, string? Group = null, int? Position = null);

// the week of a line, only for a week (not a template) of the person
internal static class WeekLines
{
    public static async ValueTask<Guid?> WeekOfAsync(SqlTx tx, Guid item, Guid person, CancellationToken ct)
    {
        var rows = await tx.QueryAsync("select w.id from kt_week_items i join kt_weeks w on w.id = i.week_id and w.user_id = i.user_id where i.id = $1 and i.user_id = $2 and w.monday is not null",
            static r => r.GetGuid(0), ct, item, person);
        return rows.Count == 1 ? rows[0] : null;
    }
}

[Tool(Main = true)]
public sealed class MoveItem : Service<MoveInput, WeekDone>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoWeekChange) };

    protected override async ValueTask<Result<WeekDone>> Run(Call<MoveInput> c)
    {
        var m = c.In;
        var v = new Validator();
        if (m.Day is < 1 or > WeekRules.Days) v.Fail("day", Validator.OutOfRange);
        if (m.Group is not null) v.OneOf("group", m.Group, WeekRules.Slots);
        if (m.Position is < 1) v.Fail("position", Validator.OutOfRange);
        if (v.Error is { } wrong) return wrong;
        await WeekStore.LockAsync(c.Tx, c.UserId, c.Ct);
        if (await WeekLines.WeekOfAsync(c.Tx, m.Item, c.UserId, c.Ct) is not { } week) return Error.NotFound();
        var before = await WeekStore.StateAsync(c.Tx, week, c.UserId, c.Ct);
        var line = before.Items.First(l => l.Id == m.Item);
        var (day, slot) = (m.Day ?? line.Day, m.Group ?? line.Slot);
        var same = day == line.Day && slot == line.Slot;
        var target = before.Items.Where(l => l.Day == day && l.Slot == slot && l.Id != m.Item).Select(l => l.Id).ToList();
        if (!same && target.Count >= WeekRules.Limit(slot)) return WeekErrors.Full();
        var position = Math.Min(m.Position ?? (same ? line.Position : target.Count + 1), target.Count + 1);
        if (same && position == line.Position) return c.Recording ? WeekErrors.Unchanged() : new WeekDone(week, before.Rev, m.Item);
        target.Insert(position - 1, m.Item);
        await WeekStore.OrderAsync(c.Tx, c.UserId, day, slot, target, c.Ct);
        if (!same) await WeekStore.OrderAsync(c.Tx, c.UserId, line.Day, line.Slot, [.. before.Items.Where(l => l.Day == line.Day && l.Slot == line.Slot && l.Id != m.Item).Select(l => l.Id)], c.Ct);
        return await WeekChange.DoneAsync(c, week, before, m.Item);
    }
}

public sealed record RemoveInput(Guid Item);

/// <summary>Takes a line off its week; the entry stays in the collection.</summary>
[Tool(Main = true)]
public sealed class RemoveItem : Service<RemoveInput, WeekDone>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoWeekChange) };

    protected override async ValueTask<Result<WeekDone>> Run(Call<RemoveInput> c)
    {
        await WeekStore.LockAsync(c.Tx, c.UserId, c.Ct);
        if (await WeekLines.WeekOfAsync(c.Tx, c.In.Item, c.UserId, c.Ct) is not { } week) return Error.NotFound();
        var before = await WeekStore.StateAsync(c.Tx, week, c.UserId, c.Ct);
        var line = before.Items.First(l => l.Id == c.In.Item);
        await c.Tx.ExecAsync("delete from kt_week_items where id = $1 and user_id = $2", c.Ct, c.In.Item, c.UserId);
        await WeekStore.OrderAsync(c.Tx, c.UserId, line.Day, line.Slot, [.. before.Items.Where(l => l.Day == line.Day && l.Slot == line.Slot && l.Id != line.Id).Select(l => l.Id)], c.Ct);
        return await WeekChange.DoneAsync(c, week, before);
    }
}

/// <summary>The theme and title of a week: what is not given stays, an empty text takes it away.</summary>
public sealed record ThemeInput(DateOnly? Week = null, string? Theme = null, string? Title = null);

[Tool(Main = true)]
public sealed class SetWeekTheme(TimeProvider clock, Zones zones) : Service<ThemeInput, WeekDone>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoWeekChange) };

    protected override async ValueTask<Result<WeekDone>> Run(Call<ThemeInput> c)
    {
        var i = c.In;
        if (i.Week is { } w && !WeekRules.InRange(w)) return WeekErrors.Date();
        var v = new Validator();
        Guid? theme = null;
        if (!string.IsNullOrWhiteSpace(i.Theme)) { if (Guid.TryParse(i.Theme, out var g)) theme = g; else v.Fail("theme", Validator.NotValid); }
        var title = i.Title is null ? null : v.OptionalText("title", i.Title, WeekRules.MaxTitle);
        if (v.Error is { } wrong) return wrong;
        await WeekStore.LockAsync(c.Tx, c.UserId, c.Ct);
        if (theme is not null)
        {
            await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
            if (!await EntryStore.ThemeIsOwnAsync(c.Tx, theme, c.UserId, c.Ct)) return Error.NotFound();
        }
        var week = await WeekStore.EnsureAsync(c.Tx, c.UserId, WeekChange.Monday(c, i.Week, clock, zones), c.Ct);
        var before = await WeekStore.StateAsync(c.Tx, week, c.UserId, c.Ct);
        var newTheme = i.Theme is null ? before.Theme : theme;
        var newTitle = title ?? before.Title;
        if (newTheme == before.Theme && newTitle == before.Title) return c.Recording ? WeekErrors.Unchanged() : new WeekDone(week, before.Rev);
        await c.Tx.ExecAsync("update kt_weeks set theme_id = $3, title = $4 where id = $1 and user_id = $2", c.Ct, week, c.UserId, newTheme, newTitle);
        return await WeekChange.DoneAsync(c, week, before);
    }
}

public sealed record TemplateInput(string Name, DateOnly? Week = null);

/// <summary>Keeps a week as a template with a name: its theme, title and lines. The week stays as it is.</summary>
[Tool(Main = true)]
public sealed class SaveTemplate(TimeProvider clock, Zones zones) : Service<TemplateInput, WeekDone>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoWeekChange) };

    protected override async ValueTask<Result<WeekDone>> Run(Call<TemplateInput> c)
    {
        if (c.In.Week is { } w && !WeekRules.InRange(w)) return WeekErrors.Date();
        var v = new Validator();
        var name = v.Text("name", c.In.Name, WeekRules.MaxName);
        if (v.Error is { } wrong) return wrong;
        await WeekStore.LockAsync(c.Tx, c.UserId, c.Ct);
        var monday = WeekChange.Monday(c, c.In.Week, clock, zones);
        if (await WeekStore.FindAsync(c.Tx, c.UserId, monday, c.Ct) is not { } source || (await WeekStore.LinesAsync(c.Tx, source, c.UserId, c.Ct)).Count == 0) return WeekErrors.Empty();
        var count = (await c.Tx.QueryAsync("select count(*)::int from kt_weeks where user_id = $1 and monday is null", static r => r.GetInt32(0), c.Ct, c.UserId))[0];
        if (count >= WeekRules.MaxTemplates) return WeekErrors.Templates();
        var id = Ids.New();
        await c.Tx.ExecAsync("insert into kt_weeks (id, user_id, name, theme_id, title) select $3, user_id, $4, theme_id, title from kt_weeks where id = $1 and user_id = $2", c.Ct, source, c.UserId, id, name);
        await WeekStore.AppendAsync(c.Tx, source, id, c.UserId, c.Ct);
        return await WeekChange.DoneAsync(c, id, new WeekState(0, false, false, null, "", []), created: true);
    }
}

// puts the lines of a source (a template or another week) into the week of a Monday; a week that has lines only with a yes, which adds
internal static class WeekFill
{
    public static async ValueTask<Result<WeekDone>> RunAsync<TIn>(Call<TIn> c, Guid source, DateOnly monday, bool add)
    {
        if ((await WeekStore.LinesAsync(c.Tx, source, c.UserId, c.Ct)).Count == 0) return WeekErrors.Empty();
        var week = await WeekStore.EnsureAsync(c.Tx, c.UserId, monday, c.Ct);
        var before = await WeekStore.StateAsync(c.Tx, week, c.UserId, c.Ct);
        if (before.Items.Count > 0 && !add) return WeekErrors.Filled();
        if (!await WeekStore.AppendAsync(c.Tx, source, week, c.UserId, c.Ct)) return WeekErrors.Full();
        return await WeekChange.DoneAsync(c, week, before);
    }
}

/// <summary>A template into a week. <paramref name="Add"/> is the yes for a week that already has lines: then the template's lines are added behind them.</summary>
public sealed record FillInput(Guid Template, DateOnly? Week = null, bool Add = false);

[Tool(Main = true)]
public sealed class FillFromTemplate(TimeProvider clock, Zones zones) : Service<FillInput, WeekDone>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoWeekChange) };

    protected override async ValueTask<Result<WeekDone>> Run(Call<FillInput> c)
    {
        if (c.In.Week is { } w && !WeekRules.InRange(w)) return WeekErrors.Date();
        await WeekStore.LockAsync(c.Tx, c.UserId, c.Ct);
        var own = await c.Tx.QueryAsync("select 1 from kt_weeks where id = $1 and user_id = $2 and monday is null", static r => r.GetInt32(0), c.Ct, c.In.Template, c.UserId);
        if (own.Count != 1) return Error.NotFound();
        return await WeekFill.RunAsync(c, c.In.Template, WeekChange.Monday(c, c.In.Week, clock, zones), c.In.Add);
    }
}

/// <summary>Copies the lines of a week (this week when <paramref name="From"/> is not given) into another. A target with lines only with <paramref name="Add"/>.</summary>
public sealed record CopyInput(DateOnly To, DateOnly? From = null, bool Add = false);

[Tool(Main = true)]
public sealed class CopyWeek(TimeProvider clock, Zones zones) : Service<CopyInput, WeekDone>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoWeekChange) };

    protected override async ValueTask<Result<WeekDone>> Run(Call<CopyInput> c)
    {
        if (!WeekRules.InRange(c.In.To) || (c.In.From is { } f && !WeekRules.InRange(f))) return WeekErrors.Date();
        await WeekStore.LockAsync(c.Tx, c.UserId, c.Ct);
        var from = WeekChange.Monday(c, c.In.From, clock, zones);
        var to = WeekRules.MondayOf(c.In.To);
        if (from == to) return WeekErrors.Same();
        if (await WeekStore.FindAsync(c.Tx, c.UserId, from, c.Ct) is not { } source) return WeekErrors.Empty();
        return await WeekFill.RunAsync(c, source, to, c.In.Add);
    }
}

/// <summary>Exactly this change of a week, for the Undo of the toast: nothing happens when the week was changed since.</summary>
public sealed record UndoInput(Guid Id, int Rev);

[NoTool("the Undo of the page's toast; undo_week_change is the tool")]
public sealed class UndoWeek : Service<UndoInput, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<UndoInput> c)
    {
        await WeekStore.LockAsync(c.Tx, c.UserId, c.Ct);
        return await WeekStore.UndoAsync(c.Tx, c.In.Id, c.UserId, c.In.Rev, onlyAi: false, c.Ct) ? new None() : WeekErrors.Unchanged();
    }
}

/// <summary>Takes back the last change an AI made to a week or template (a template it saved goes). A later change of the person is never overwritten.</summary>
[Tool]
public sealed class UndoWeekChange : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<Guid> c)
    {
        await WeekStore.LockAsync(c.Tx, c.UserId, c.Ct);
        return await WeekStore.UndoAsync(c.Tx, c.In, c.UserId, null, onlyAi: true, c.Ct) ? new None() : WeekErrors.Unchanged();
    }
}
