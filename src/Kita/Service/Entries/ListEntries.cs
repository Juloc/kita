using Base.Core;
using Base.Data;
using Base.Service;
using Npgsql;

namespace Kita.Entries;

/// <summary>What narrows the list: several themes, kinds and age bands at once (empty: all), a search, the order and the place to go on from.</summary>
public sealed record EntryFilter(IReadOnlyList<Guid>? Themes = null, IReadOnlyList<string>? Kinds = null, IReadOnlyList<string>? Bands = null, string? Search = null,
    string Sort = "changed", bool Descending = true, string? After = null, int Limit = PageRequest.DefaultLimit);

/// <summary>The one query of the collection (LIST-01): one bounded page, by cursor over the sort key and the id.</summary>
internal static class EntryQuery
{
    private const int MaxCursor = 1000;

    public static async ValueTask<Page<EntryRow>> RunAsync(SqlScope sql, Guid person, EntryFilter f, bool withNotes, CancellationToken ct)
    {
        var limit = Math.Clamp(f.Limit, 1, PageRequest.MaxLimit);
        var sort = KitaWords.Sorts.Contains(f.Sort) ? f.Sort : "changed";
        var search = (f.Search ?? "").Trim();
        if (search.Length > KitaWords.MaxSearch) search = search[..KitaWords.MaxSearch];
        string? afterKey = null;
        var afterId = Guid.Empty;
        if (f.After is { Length: <= MaxCursor } && Cursor.TryDecode(f.After, 2, out var parts) && Guid.TryParseExact(parts[1], "N", out afterId)) afterKey = parts[0];
        var themes = (f.Themes ?? []).Take(100).ToArray();
        var kinds = (f.Kinds ?? []).Where(k => KitaWords.Kinds.Contains(k)).Distinct().ToArray();
        var krippe = f.Bands?.Contains("krippe") == true;
        var kindergarten = f.Bands?.Contains("kindergarten") == true;
        // a note is searched only for the person's own pages: an AI that could find by a note could read it
        var vector = withNotes ? "search" : "search_open";
        var (step, way) = f.Descending ? ("<", "desc") : (">", "asc");
        var rows = await sql.QueryAsync($$"""
            select * from (
              select {{EntryStore.Columns}},
                (case $8 when 'title' then lower(left(e.title, 60)) when 'kind' then e.kind when 'theme' then coalesce(lower(left(t.name, 60)), '') when 'age' then lpad(coalesce(e.age_from, 0)::text, 3, '0')
                 else to_char(e.changed_at at time zone 'utc', 'YYYYMMDDHH24MISSUS') end) collate "C" as sk
              from kt_entries e left join kt_themes t on t.id = e.theme_id and t.user_id = e.user_id
              where e.user_id = $1 and e.deleted_at is null
                and (cardinality($2::uuid[]) = 0 or e.theme_id = any($2)) and (cardinality($3::text[]) = 0 or e.kind = any($3))
                and ($4::text is null or e.title ilike $4 escape '\' or e.{{vector}} @@ websearch_to_tsquery('german', $5))
                and ((not $6 and not $7) or ($6 and coalesce(e.age_from, 0) < 3) or ($7 and (e.age_to is null or e.age_to >= 3)))
            ) x
            where ($9::text is null or (x.sk, x.id) {{step}} ($9::text, $10::uuid))
            order by x.sk {{way}}, x.id {{way}} limit $11
            """, r => (Entry: EntryStore.Row(r), Key: r.GetString(18)), ct,
            person, themes, kinds, KitaWords.SearchPattern(search), search, krippe, kindergarten, sort, afterKey, afterId, limit + 1);
        if (rows.Count <= limit) return new Page<EntryRow>([.. rows.Select(x => x.Entry)], null);
        var last = rows[limit - 1];
        return new Page<EntryRow>([.. rows.Take(limit).Select(x => x.Entry)], Cursor.Encode(last.Key, last.Entry.Id.ToString("N")));
    }
}

/// <summary>The list of the pages: the person's entries, filtered and sorted.</summary>
[NoTool("holds the notes; search_entries is the tool")]
public sealed class ListEntries : Service<EntryFilter, Page<EntryRow>>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<Page<EntryRow>>> Run(Call<EntryFilter> c) => await EntryQuery.RunAsync(c.Sql, c.UserId, c.In, withNotes: true, c.Ct);
}

public sealed record Collection(IReadOnlyList<ThemeRow> Themes, IReadOnlyList<EntryRow> Recent);

/// <summary>The start of the collection in one trip: the themes with how many entries each holds, and the entries changed last.</summary>
[NoTool("the start page of the person")]
public sealed class ReadCollection : Service<None, Collection>
{
    private const int Recent = 8;

    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<Collection>> Run(Call<None> c)
    {
        var batch = c.Sql.Batch();
        var themes = batch.Add($"select {ThemeSeed.Columns}, (select count(*)::int from kt_entries e where e.user_id = t.user_id and e.theme_id = t.id and e.deleted_at is null) from kt_themes t where user_id = $1 order by position, name",
            r => ThemeSeed.Row(r) with { Count = r.GetInt32(7) }, c.UserId);
        var recent = batch.Add($"select {EntryStore.Columns} from kt_entries e left join kt_themes t on t.id = e.theme_id and t.user_id = e.user_id where e.user_id = $1 and e.deleted_at is null order by e.changed_at desc, e.id desc limit $2", EntryStore.Row, c.UserId, Recent);
        await batch.RunAsync(c.Ct);
        return new Collection(themes.Items.Count > 0 ? themes.Items : ThemeSeed.BuiltIn(c.UserId), recent.Items);
    }
}
