using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Base.Core;
using Base.Data;
using Base.Service;
using Kita.Songs;

namespace Kita.Entries;

// The tools a model uses (TOOL-01). Their answers never hold the notes of an entry (docs/PLAN.md, "What is never stored", point 6), no input writes them, and no member is named "key" (the tool door takes such a member out of an answer).

/// <summary>An entry in the list of a tool.</summary>
public sealed record EntrySummary(Guid Id, string Kind, string Title, Guid? Theme, string? ThemeName, int? AgeFrom, int? AgeTo, bool Favourite, bool AiDraft);

public sealed record EntrySearch(string? Search = null, string? Kind = null, Guid? Theme = null, string? Age = null, string? After = null, int Limit = 50);

[Tool(Main = true)]
public sealed class SearchEntries : Service<EntrySearch, Page<EntrySummary>>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<Page<EntrySummary>>> Run(Call<EntrySearch> c)
    {
        var q = c.In;
        var filter = new EntryFilter(q.Theme is { } t ? [t] : null, q.Kind is { Length: > 0 } k ? [k] : null, q.Age is { Length: > 0 } a ? [a] : null, q.Search, After: q.After, Limit: Math.Clamp(q.Limit, 1, 100));
        if (q.Kind is { Length: > 0 } && !KitaWords.Kinds.Contains(q.Kind)) return Error.Invalid("invalid", "The kind is not valid.");
        if (q.Age is { Length: > 0 } && !KitaWords.Bands.Contains(q.Age)) return Error.Invalid("invalid", "The age is not valid.");
        var page = await EntryQuery.RunAsync(c.Sql, c.UserId, filter, withNotes: false, c.Ct);
        return new Page<EntrySummary>([.. page.Items.Select(e => new EntrySummary(e.Id, e.Kind, e.Title, e.ThemeId, e.ThemeName, e.AgeFrom, e.AgeTo, e.Favourite, e.AiDraft is not null))], page.Next);
    }
}

public sealed record EntryRead(Guid Id, int Transpose = 0);

public sealed record MaterialAnswer(int Position, string Title, string Detail, bool Ready);

public sealed record StepAnswer(string Title, string Detail);

public sealed record EntryAnswer(Guid Id, string Kind, string Title, Guid? Theme, string? ThemeName, int? AgeFrom, int? AgeTo, string[] Areas, bool Favourite, bool AiDraft,
    int? Duration, string GroupSize, string Place, string Goal, IReadOnlyList<MaterialAnswer> Material, IReadOnlyList<StepAnswer> Steps,
    string Tonality, int? Capo, string Chordpro, string Form, IReadOnlyList<FingerLine> Lines, string Author);

[Tool(Main = true)]
public sealed class ReadEntry : Service<EntryRead, EntryAnswer>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<EntryAnswer>> Run(Call<EntryRead> c)
    {
        if (await EntryStore.LoadAsync(c.Sql.Batch(), c.In.Id, c.UserId, c.Ct) is not { } d) return Error.NotFound();
        var e = d.Entry;
        var (tonality, capo, chordpro) = ("", (int?)null, "");
        if (d.Song is { } song)
        {
            var sheet = EntryChecks.SheetOf(e.Title, song, c.In.Transpose);
            (tonality, capo, chordpro) = (sheet.Key ?? "", sheet.Capo, ChordPro.Write(sheet with { Title = null, Key = null, Capo = null }));
        }
        return new EntryAnswer(e.Id, e.Kind, e.Title, e.ThemeId, e.ThemeName, e.AgeFrom, e.AgeTo, e.Areas, e.Favourite, e.AiDraft is not null,
            e.DurationMin, e.GroupSize, e.Place, e.Goal,
            [.. d.Parts.Where(p => p.Kind == "material").Select(p => new MaterialAnswer(p.Position, p.Title, p.Text, p.Ready))],
            [.. d.Parts.Where(p => p.Kind == "step").Select(p => new StepAnswer(p.Title, p.Text))],
            tonality, capo, chordpro, d.Form, d.Lines, d.Author);
    }
}

public sealed record NewEntry(string Kind, string Title, Guid? Theme = null, int? AgeFrom = null, int? AgeTo = null, IReadOnlyList<string>? Areas = null,
    int? Duration = null, string? GroupSize = null, string? Place = null, string? Goal = null, string? Material = null, string? Steps = null,
    string? Tonality = null, int? Capo = null, string? Chordpro = null, string? Form = null, string? Lines = null, string? Author = null);

internal static class ToolEntries
{
    public static string? Text(int? n) => n?.ToString(CultureInfo.InvariantCulture);

    /// <summary>What the page "what my AI did" shows of an entry: never the notes.</summary>
    public static JsonNode Shown(EntryInput input) => JsonSerializer.SerializeToNode(input with { Notes = "", Import = "" })!;

    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
}

[Tool(Main = true)]
public sealed class AddEntry(TimeProvider clock) : Service<NewEntry, Guid>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoAddEntry) };

    protected override async ValueTask<Result<Guid>> Run(Call<NewEntry> c)
    {
        var n = c.In;
        var input = new EntryInput(n.Kind, n.Title ?? "", n.Theme?.ToString("D"), ToolEntries.Text(n.AgeFrom), ToolEntries.Text(n.AgeTo), n.Areas, "",
            ToolEntries.Text(n.Duration), n.GroupSize ?? "", n.Place ?? "", n.Goal ?? "", n.Material ?? "", n.Steps ?? "",
            n.Tonality ?? "", ToolEntries.Text(n.Capo), n.Chordpro ?? "", "", n.Form ?? "", n.Lines ?? "", n.Author ?? "");
        var (o, check) = EntryChecks.Clean(input);
        if (check.Error is { } wrong) return wrong;
        await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
        if (!await EntryStore.ThemeIsOwnAsync(c.Tx, o.Theme, c.UserId, c.Ct)) return Error.Invalid("invalid", "The theme is not valid.");
        var id = Ids.New();
        await EntryStore.InsertAsync(c.Tx, id, c.UserId, o, ToolEntries.Today(clock), c.Ct);
        if (c.Recording) c.Changed("create", AiMarks.Entity, id.ToString("D"), null, ToolEntries.Shown(input));
        return id;
    }
}

/// <summary>Takes back add_entry: the new entry goes to the bin, so nothing is lost.</summary>
[Tool]
public sealed class UndoAddEntry(TimeProvider clock) : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<Guid> c) =>
        await Bin.DeleteAsync(c.Tx, "kt_entries", c.In, c.UserId, clock.GetUtcNow(), c.Ct) ? new None() : AiMarks.Unchanged();
}

/// <summary>Only the given fields change; an empty text clears a text.</summary>
public sealed record EntryUpdate(Guid Id, string? Title = null, string? Theme = null, int? AgeFrom = null, int? AgeTo = null, IReadOnlyList<string>? Areas = null,
    int? Duration = null, string? GroupSize = null, string? Place = null, string? Goal = null, string? Material = null, string? Steps = null,
    string? Tonality = null, int? Capo = null, string? Chordpro = null, string? Form = null, string? Lines = null, string? Author = null);

// the state before an AI's change; After is the changed_at it left, so a later change of the person is never overwritten by an undo
internal sealed record EntryState(EntryInput Entry, DateOnly? AiDraft, DateTimeOffset After);

[Tool(Main = true)]
public sealed class UpdateEntry(TimeProvider clock) : Service<EntryUpdate, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoUpdateEntry) };

    protected override async ValueTask<Result<None>> Run(Call<EntryUpdate> c)
    {
        var u = c.In;
        await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
        if (await EntryStore.LoadAsync(c.Tx.Batch(), u.Id, c.UserId, c.Ct) is not { } d) return Error.NotFound();
        var was = EntryChecks.InputOf(d);
        var now = was with
        {
            Title = u.Title ?? was.Title, Theme = u.Theme ?? was.Theme, AgeFrom = ToolEntries.Text(u.AgeFrom) ?? was.AgeFrom, AgeTo = ToolEntries.Text(u.AgeTo) ?? was.AgeTo, Areas = u.Areas ?? was.Areas,
            Duration = ToolEntries.Text(u.Duration) ?? was.Duration, GroupSize = u.GroupSize ?? was.GroupSize, Place = u.Place ?? was.Place, Goal = u.Goal ?? was.Goal, Material = u.Material ?? was.Material, Steps = u.Steps ?? was.Steps,
            Tonality = u.Tonality ?? was.Tonality, Capo = ToolEntries.Text(u.Capo) ?? was.Capo, Chordpro = u.Chordpro ?? was.Chordpro, Form = u.Form ?? was.Form, Lines = u.Lines ?? was.Lines, Author = u.Author ?? was.Author,
        };
        // a new text that names its own key or capo wins over the stored ones, unless the call gives them
        if (u.Chordpro is not null && ChordPro.Parse(u.Chordpro) is { Ok: true } sheet)
            now = now with { Tonality = u.Tonality ?? sheet.Value.Key ?? now.Tonality, Capo = ToolEntries.Text(u.Capo ?? sheet.Value.Capo) ?? now.Capo };
        var (o, check) = EntryChecks.Clean(now);
        if (check.Error is { } wrong) return wrong;
        if (!await EntryStore.ThemeIsOwnAsync(c.Tx, o.Theme, c.UserId, c.Ct)) return Error.Invalid("invalid", "The theme is not valid.");
        if (!await EntryStore.UpdateAsync(c.Tx, u.Id, c.UserId, o, ToolEntries.Today(clock), c.Ct)) return Error.NotFound();
        var after = (await c.Tx.QueryAsync("select changed_at from kt_entries where id = $1 and user_id = $2", static r => r.GetFieldValue<DateTimeOffset>(0), c.Ct, u.Id, c.UserId))[0];
        await c.Tx.ExecAsync("update kt_entries set undo_change = $3::jsonb where id = $1 and user_id = $2", c.Ct, u.Id, c.UserId, JsonSerializer.Serialize(new EntryState(was, d.Entry.AiDraft, after)));
        if (c.Recording) c.Changed("update", AiMarks.Entity, u.Id.ToString("D"), ToolEntries.Shown(was), ToolEntries.Shown(now));
        return new None();
    }
}

[Tool]
public sealed class UndoUpdateEntry : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<Guid> c)
    {
        var rows = await c.Tx.QueryAsync("select undo_change::text, changed_at, notes from kt_entries where id = $1 and user_id = $2 and deleted_at is null and undo_change is not null for update",
            r => (State: r.GetString(0), Changed: r.GetFieldValue<DateTimeOffset>(1), Notes: r.GetString(2)), c.Ct, c.In, c.UserId);
        if (rows.Count != 1) return AiMarks.Unchanged();
        var s = JsonSerializer.Deserialize<EntryState>(rows[0].State)!;
        if (s.After != rows[0].Changed) return AiMarks.Unchanged();
        // the notes are the person's and no tool writes them: they stay as they are now
        var (o, check) = EntryChecks.Clean(s.Entry with { Notes = rows[0].Notes });
        if (check.Error is { } wrong) return wrong;
        if (!await EntryStore.ThemeIsOwnAsync(c.Tx, o.Theme, c.UserId, c.Ct)) o = o with { Theme = null };
        if (!await EntryStore.UpdateAsync(c.Tx, c.In, c.UserId, o, s.AiDraft, c.Ct)) return Error.NotFound();
        await c.Tx.ExecAsync("update kt_entries set undo_change = null where id = $1 and user_id = $2", c.Ct, c.In, c.UserId);
        return new None();
    }
}
