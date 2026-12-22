using System.Text.Json;
using System.Text.Json.Nodes;
using Base.Core;
using Base.Data;
using Base.Service;

namespace Kita.Entries;

/// <summary>
/// The themes of the person in their order. Another person's themes are never read (DATA-01). A person who has none yet sees the built-in ones, without a write (a GET never writes): the first write of an entry stores them under the same ids.
/// </summary>
[NoTool("the themes of the pages; list_themes is the tool")]
public sealed class ReadThemes : Service<None, List<ThemeRow>>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<List<ThemeRow>>> Run(Call<None> c) => await Themes.ReadAsync(c.Sql, c.UserId, c.Ct);
}

/// <summary>The themes of the person with the number of live entries of each, for the year and the list of themes. Without a write, like <see cref="ReadThemes"/>.</summary>
[NoTool("the themes of the pages; list_themes is the tool")]
public sealed class ReadThemesCounted : Service<None, List<ThemeRow>>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<List<ThemeRow>>> Run(Call<None> c)
    {
        var rows = await c.Sql.QueryAsync(Themes.Counted, Themes.CountedRow, c.Ct, c.UserId);
        return rows.Count > 0 ? rows : ThemeSeed.BuiltIn(c.UserId);
    }
}

internal static class Themes
{
    public const int MaxThemes = 60, MaxName = 40;

    public const string Counted = $"select {ThemeSeed.Columns}, (select count(*)::int from kt_entries e where e.user_id = t.user_id and e.theme_id = t.id and e.deleted_at is null) from kt_themes t where user_id = $1 order by position, name";

    public static ThemeRow CountedRow(Npgsql.NpgsqlDataReader r) => ThemeSeed.Row(r) with { Count = r.GetInt32(7) };

    public static async ValueTask<List<ThemeRow>> ReadAsync(SqlScope sql, Guid person, CancellationToken ct)
    {
        var rows = await sql.QueryAsync($"select {ThemeSeed.Columns} from kt_themes where user_id = $1 order by position, name", ThemeSeed.Row, ct, person);
        return rows.Count > 0 ? rows : ThemeSeed.BuiltIn(person);
    }

    public static Error BuiltInError() => Error.Conflict("theme.builtin", "A built-in theme keeps its name and cannot be deleted.");

    public static (string Name, string? Season, int[] Months, int Colour) Clean(Validator v, string? name, string? season, IReadOnlyList<int>? months, int colour)
    {
        var n = v.Text("name", name, MaxName);
        var s = string.IsNullOrWhiteSpace(season) ? null : season;
        if (s is not null && !KitaWords.Seasons.Contains(s)) v.Fail("season", Validator.NotValid);
        var m = (months ?? []).Distinct().Order().ToArray();
        if (months?.Count > 12 || m.Any(x => x is < 1 or > 12)) v.Fail("months", Validator.OutOfRange);
        if (colour is < 0 or > 9) v.Fail("colour", Validator.OutOfRange);
        return (n, s, m, colour);
    }

    public static JsonObject Shown(string name, string? season, int[] months, int colour, bool ritual) =>
        new() { ["name"] = name, ["season"] = season, ["months"] = new JsonArray([.. months.Select(m => (JsonNode)m)]), ["colour"] = colour, ["ritual"] = ritual };
}

/// <summary>A theme as a tool says it (no member is named "key": the tool door takes such a member out of an answer).</summary>
public sealed record ThemeAnswer(Guid Id, string Name, string? Season, int[] Months, int Colour, bool Ritual);

[Tool(Main = true)]
public sealed class ListThemes : Service<None, List<ThemeAnswer>>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<List<ThemeAnswer>>> Run(Call<None> c) =>
        (await Themes.ReadAsync(c.Sql, c.UserId, c.Ct)).Select(t => new ThemeAnswer(t.Id, t.Name, t.Season, t.Months ?? [], t.Colour, t.IsRitual)).ToList();
}

public sealed record NewTheme(string Name, string? Season = null, IReadOnlyList<int>? Months = null, int Colour = 0, bool Ritual = false);

[Tool]
public sealed class AddTheme : Service<NewTheme, Guid>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoThemeChange) };

    protected override async ValueTask<Result<Guid>> Run(Call<NewTheme> c)
    {
        var v = new Validator();
        var (name, season, months, colour) = Themes.Clean(v, c.In.Name, c.In.Season, c.In.Months, c.In.Colour);
        if (v.Error is { } wrong) return wrong;
        await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
        var id = Ids.New();
        var made = await c.Tx.ExecAsync("""
            insert into kt_themes (id, user_id, name, season, months, colour, is_ritual, position, undo)
            select $1, $2, $3, $4, $5, $6, $7, coalesce(max(position), 0) + 1, case when $9 then '{"added": true}'::jsonb end from kt_themes where user_id = $2 having count(*) < $8
            """, c.Ct, id, c.UserId, name, season, months, colour, c.In.Ritual, Themes.MaxThemes, c.Recording);
        if (made != 1) return Error.Conflict("theme.too_many", "There are too many themes.");
        if (c.Recording) c.Changed("create", "theme", id.ToString("D"), null, Themes.Shown(name, season, months, colour, c.In.Ritual));
        return id;
    }
}

/// <summary>Only the given fields change. A built-in theme keeps its name.</summary>
public sealed record ThemeUpdate(Guid Id, string? Name = null, string? Season = null, IReadOnlyList<int>? Months = null, int? Colour = null, bool? Ritual = null);

internal sealed record ThemeState(string Name, string? Season, int[] Months, int Colour, bool Ritual, string? Builtin);

[Tool]
public sealed class UpdateTheme : Service<ThemeUpdate, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoThemeChange) };

    protected override async ValueTask<Result<None>> Run(Call<ThemeUpdate> c)
    {
        await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
        var rows = await c.Tx.QueryAsync($"select {ThemeSeed.Columns} from kt_themes where id = $1 and user_id = $2 for update", ThemeSeed.Row, c.Ct, c.In.Id, c.UserId);
        if (rows.Count != 1) return Error.NotFound();
        var was = rows[0];
        var v = new Validator();
        var (name, season, months, colour) = Themes.Clean(v, c.In.Name ?? was.Name, c.In.Season ?? was.Season, c.In.Months ?? was.Months, c.In.Colour ?? was.Colour);
        if (v.Error is { } wrong) return wrong;
        var ritual = c.In.Ritual ?? was.IsRitual;
        // the name of a built-in theme follows the language, so it cannot be given another one
        if (was.Key is not null && name != was.Name) return Themes.BuiltInError();
        if (name == was.Name && season == was.Season && months.SequenceEqual(was.Months!) && colour == was.Colour && ritual == was.IsRitual) return AiMarks.Unchanged();
        // the state of an AI's change only: a change of the person takes the AI's undo away, so it never flips the person's own work
        var state = c.Recording ? JsonSerializer.Serialize(new ThemeState(was.Name, was.Season, was.Months!, was.Colour, was.IsRitual, was.Key)) : null;
        await c.Tx.ExecAsync("update kt_themes set name = $3, season = $4, months = $5, colour = $6, is_ritual = $7, key = $8, undo = $9::jsonb where id = $1 and user_id = $2",
            c.Ct, c.In.Id, c.UserId, name, season, months, colour, ritual, was.Key, state);
        if (c.Recording) c.Changed("update", "theme", c.In.Id.ToString("D"), Themes.Shown(was.Name, was.Season, was.Months!, was.Colour, was.IsRitual), Themes.Shown(name, season, months, colour, ritual));
        return new None();
    }
}

/// <summary>Takes back the last change an AI made to a theme: an added theme goes (only while no entry uses it), a changed one gets its old values.</summary>
[Tool]
public sealed class UndoThemeChange : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<Guid> c)
    {
        var rows = await c.Tx.QueryAsync("select undo::text from kt_themes where id = $1 and user_id = $2 and undo is not null for update", static r => r.GetString(0), c.Ct, c.In, c.UserId);
        if (rows.Count != 1) return AiMarks.Unchanged();
        if (JsonNode.Parse(rows[0])!["added"] is not null)
            return await c.Tx.ExecAsync("delete from kt_themes t where t.id = $1 and t.user_id = $2 and not exists (select 1 from kt_entries e where e.theme_id = t.id and e.user_id = t.user_id)", c.Ct, c.In, c.UserId) == 1 ? new None() : Error.Conflict("theme.in_use", "Entries use this theme.");
        var s = JsonSerializer.Deserialize<ThemeState>(rows[0])!;
        await c.Tx.ExecAsync("update kt_themes set name = $3, season = $4, months = $5, colour = $6, is_ritual = $7, key = $8, undo = null where id = $1 and user_id = $2",
            c.Ct, c.In, c.UserId, s.Name, s.Season, s.Months, s.Colour, s.Ritual, s.Builtin);
        return new None();
    }
}

/// <summary>What <see cref="DeleteTheme"/> would remove, and how many entries stay without a theme.</summary>
public sealed record ThemeDeletePreview(string Name, int Entries);

[NoTool("the preview of delete_theme")]
public sealed class PreviewDeleteTheme : Service<Guid, ThemeDeletePreview>
{
    public override ServiceInfo Info => new(Op.Read, "kita.write");

    protected override async ValueTask<Result<ThemeDeletePreview>> Run(Call<Guid> c)
    {
        var theme = (await Themes.ReadAsync(c.Sql, c.UserId, c.Ct)).FirstOrDefault(t => t.Id == c.In);
        if (theme is null) return Error.NotFound();
        if (theme.Key is not null) return Themes.BuiltInError();
        var used = await c.Sql.QueryAsync("select count(*)::int from kt_entries where theme_id = $1 and user_id = $2 and deleted_at is null", static r => r.GetInt32(0), c.Ct, c.In, c.UserId);
        return new ThemeDeletePreview(theme.Name, used[0]);
    }
}

// what the archive keeps of a theme and of what used it; the lists are bounded so the row stays under the archive's limit
internal sealed record ArchivedTheme(string Name, string? Season, int[] Months, int Colour, bool Ritual, Guid[] Entries, Guid[] Weeks);

/// <summary>
/// Deletes a theme of the person's own; a built-in one stays. Its entries and weeks stay without a theme. Through the tool door the theme goes into the base's archive first, so the person can restore it and the entries take it back (TOOL-06).
/// </summary>
[Tool]
public sealed class DeleteTheme : Service<Guid, None>
{
    private const int MaxLinked = 3000;

    public override ServiceInfo Info => new(Op.Write, "kita.write") { Danger = Danger.Dangerous, Restore = typeof(RestoreDeletedTheme), Preview = typeof(PreviewDeleteTheme) };

    protected override async ValueTask<Result<None>> Run(Call<Guid> c)
    {
        await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
        var rows = await c.Tx.QueryAsync($"select {ThemeSeed.Columns} from kt_themes where id = $1 and user_id = $2 for update", ThemeSeed.Row, c.Ct, c.In, c.UserId);
        if (rows.Count != 1) return Error.NotFound();
        var was = rows[0];
        if (was.Key is not null) return Themes.BuiltInError();
        if (c.Recording)
        {
            var entries = await c.Tx.QueryAsync("select id from kt_entries where theme_id = $1 and user_id = $2 order by id limit $3", static r => r.GetGuid(0), c.Ct, c.In, c.UserId, MaxLinked);
            var weeks = await c.Tx.QueryAsync("select id from kt_weeks where theme_id = $1 and user_id = $2 order by id limit $3", static r => r.GetGuid(0), c.Ct, c.In, c.UserId, MaxLinked);
            c.Archive("theme", c.In.ToString("D"), JsonSerializer.SerializeToNode(new ArchivedTheme(was.Name, was.Season, was.Months!, was.Colour, was.IsRitual, [.. entries], [.. weeks]))!);
        }
        // the foreign keys of entries and weeks set their theme to nothing
        return await c.Tx.ExecAsync("delete from kt_themes where id = $1 and user_id = $2", c.Ct, c.In, c.UserId) == 1 ? new None() : Error.NotFound();
    }
}

/// <summary>Puts a theme that an AI deleted back, and gives it back to the entries and weeks that have no other one since.</summary>
[NoTool("an AI never restores for itself")]
public sealed class RestoreDeletedTheme : Service<AiArchived, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<AiArchived> c)
    {
        if (!Guid.TryParse(c.In.Id, out var id) || JsonSerializer.Deserialize<ArchivedTheme>(c.In.Json) is not { } a) return Error.NotFound();
        var v = new Validator();
        var (name, season, months, colour) = Themes.Clean(v, a.Name, a.Season, a.Months, a.Colour);
        if (v.Error is { } wrong) return wrong;
        await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
        if ((await c.Tx.QueryAsync("select 1 from kt_themes where id = $1", static r => r.GetInt32(0), c.Ct, id)).Count > 0) return AiMarks.Unchanged();
        var made = await c.Tx.ExecAsync("""
            insert into kt_themes (id, user_id, name, season, months, colour, is_ritual, position)
            select $1, $2, $3, $4, $5, $6, $7, coalesce(max(position), 0) + 1 from kt_themes where user_id = $2 having count(*) < $8
            """, c.Ct, id, c.UserId, name, season, months, colour, a.Ritual, Themes.MaxThemes);
        if (made != 1) return Error.Conflict("theme.too_many", "There are too many themes.");
        await c.Tx.ExecAsync("update kt_entries set theme_id = $1 where user_id = $2 and theme_id is null and id = any($3)", c.Ct, id, c.UserId, a.Entries);
        await c.Tx.ExecAsync("update kt_weeks set theme_id = $1 where user_id = $2 and theme_id is null and id = any($3)", c.Ct, id, c.UserId, a.Weeks);
        return new None();
    }
}
