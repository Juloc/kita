using Base.Core;
using Base.Service;

namespace Kita.Weeks;

/// <summary>Which week: any day of it, or null for this week of the person.</summary>
public sealed record WeekQuery(DateOnly? Week = null);

/// <summary>
/// One week of the person in one trip: theme, the five days and the names of the templates. A week nothing was stored for is an empty week, and reading never writes. An entry in the bin stays with a mark.
/// Only titles and kinds of entries are read, never their notes.
/// </summary>
[NoTool("becomes a tool with the tool lines")]
public sealed class ReadWeek(TimeProvider clock, Zones zones) : Service<WeekQuery, WeekAnswer>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<WeekAnswer>> Run(Call<WeekQuery> c)
    {
        var today = WeekRules.Today(clock.GetUtcNow(), zones.For(c.Caller));
        if (c.In.Week is { } asked && !WeekRules.InRange(asked)) return WeekErrors.Date();
        var monday = WeekRules.MondayOf(c.In.Week ?? today);
        var batch = c.Sql.Batch();
        var head = batch.Add("""
            select w.id, w.title, t.id, t.name, t.key from kt_weeks w left join kt_themes t on t.id = w.theme_id and t.user_id = w.user_id
            where w.user_id = $1 and w.monday = $2
            """, r => (Id: r.GetGuid(0), Title: r.GetString(1), Theme: r.IsDBNull(2) ? null : new WeekTheme(r.GetGuid(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4))), c.UserId, monday);
        var lines = batch.Add("""
            select i.id, i.day, i.slot, i.position, e.id, e.kind, coalesce(e.title, i.text), e.deleted_at is not null
            from kt_week_items i
            join kt_weeks w on w.id = i.week_id and w.user_id = i.user_id
            left join kt_entries e on e.id = i.entry_id and e.user_id = i.user_id
            where i.user_id = $1 and w.monday = $2 order by i.day, i.slot, i.position
            """, r => (Slot: r.GetString(2), Item: new WeekItem(r.GetGuid(0), r.GetInt32(1), r.GetString(2), r.GetInt32(3), r.IsDBNull(4) ? null : r.GetGuid(4), r.IsDBNull(5) ? null : r.GetString(5), r.GetString(6), r.GetBoolean(7))), c.UserId, monday);
        var templates = batch.Add("select id, name from kt_weeks where user_id = $1 and monday is null order by lower(name), id", static r => new TemplateRef(r.GetGuid(0), r.GetString(1)), c.UserId);
        await batch.RunAsync(c.Ct);
        var days = Enumerable.Range(1, WeekRules.Days).Select(d => new DayPlan(d, monday.AddDays(d - 1),
            [.. lines.Items.Where(l => l.Item.Day == d && l.Slot == WeekRules.Circle).Select(l => l.Item)],
            [.. lines.Items.Where(l => l.Item.Day == d && l.Slot == WeekRules.Offer).Select(l => l.Item)])).ToList();
        var row = head.Items.Count == 1 ? head.Items[0] : default;
        return new WeekAnswer(head.Items.Count == 1 ? row.Id : null, monday, today, head.Items.Count == 1 ? row.Title : "", head.Items.Count == 1 ? row.Theme : null, days, templates.Items);
    }
}

/// <summary>The failures of the week services; each code has a text (<c>err.week.*</c>).</summary>
internal static class WeekErrors
{
    public static Error Date() => Error.Invalid("week.date", "The date is not valid.");
    public static Error Full() => Error.Conflict("week.full", "A day has no room for this.");
    public static Error Filled() => Error.Conflict("week.filled", "The week already has entries; say that they should be added.");
    public static Error Empty() => Error.Conflict("week.empty", "That week has no entries.");
    public static Error Same() => Error.Invalid("week.same", "The two weeks are the same.");
    public static Error Templates() => Error.Conflict("week.templates", "There are too many templates.");
    public static Error Unchanged() => Error.Conflict("week.unchanged", "Nothing to change.");
    public static Error Line() => Error.Invalid("week.line", "Give an entry or a text of at most 100 characters.");
}
