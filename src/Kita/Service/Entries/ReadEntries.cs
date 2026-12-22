using Base.Core;
using Base.Service;
using Npgsql;

namespace Kita.Entries;

/// <param name="Theme">Only entries of this theme, or null.</param>
/// <param name="Kind">Only this kind (offer, song, fingergame, book), or null.</param>
/// <param name="Band">Age band: krippe, kindergarten, all; null takes the person's setting kita.group.</param>
public sealed record EntriesQuery(Guid? Theme = null, string? Kind = null, string? Search = null, string? Band = null, string? After = null, int Limit = PageRequest.DefaultLimit);

public sealed record EntryList(Page<EntryRow> Entries, string Band);

/// <summary>
/// One bounded page of a person's entries, newest first, by cursor (LIST-01). Filters: theme, kind, age band and a search over title, goal and notes (full text, German, and a part of the title). One statement; it names the owner (DATA-03).
/// </summary>
[NoTool("the tool door of Kita comes later")]
public sealed class ReadEntries : Service<EntriesQuery, EntryList>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    internal const string Columns = "e.id, e.kind, e.title, e.theme_id, t.name, t.colour, e.age_from, e.age_to, e.duration_min, e.group_size, e.place, e.goal, e.notes, e.favourite, e.ai_draft, e.areas, e.changed_at, t.key";

    internal static EntryRow Row(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetGuid(3), r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetInt32(5),
        r.IsDBNull(6) ? null : r.GetInt32(6), r.IsDBNull(7) ? null : r.GetInt32(7), r.IsDBNull(8) ? null : r.GetInt32(8), r.GetString(9), r.GetString(10), r.GetString(11), r.GetString(12), r.GetBoolean(13),
        r.IsDBNull(14) ? null : r.GetFieldValue<DateOnly>(14), r.GetFieldValue<string[]>(15), r.GetFieldValue<DateTimeOffset>(16), r.IsDBNull(17) ? null : r.GetString(17));

    // $1 person, $2 theme, $3 kind, $4 ilike pattern, $5 search words, $6 band, $7 after (uuid), $8 first page, $9 limit
    private const string Sql = $$"""
        with f as (select coalesce($6::text, (select value #>> '{}' from user_settings where user_id = $1 and key = 'kita.group'), 'both') as band)
        select f.band, {{Columns}}
        from f left join lateral (
            select * from kt_entries e0
            where e0.user_id = $1 and e0.deleted_at is null and ($8::boolean or e0.id < $7::uuid)
              and ($2::uuid is null or e0.theme_id = $2) and ($3::text is null or e0.kind = $3)
              and ($4::text is null or e0.title ilike $4 escape '\' or e0.search @@ websearch_to_tsquery('german', $5))
              and (f.band <> 'krippe' or coalesce(e0.age_from, 0) < 3)
              and (f.band <> 'kindergarten' or e0.age_to is null or e0.age_to >= 3)
            order by e0.id desc limit $9) e on true
        left join kt_themes t on t.id = e.theme_id
        order by e.id desc
        """;

    protected override async ValueTask<Result<EntryList>> Run(Call<EntriesQuery> c)
    {
        var q = c.In;
        var limit = Math.Clamp(q.Limit, 1, PageRequest.MaxLimit);
        var first = !Cursor.TryDecode(q.After, out Guid after);
        var kind = KitaWords.Kinds.Contains(q.Kind) ? q.Kind : null;
        var band = KitaWords.Bands.Contains(q.Band) ? q.Band : null;
        var pattern = KitaWords.SearchPattern(q.Search);
        var rows = await c.Sql.QueryAsync(Sql, r => (r.GetString(0), r.IsDBNull(1) ? null : ReadEntries.RowAt(r)), c.Ct, c.UserId, q.Theme, kind, pattern, q.Search?.Trim(), band, after, first, limit + 1);
        var entries = rows.Where(x => x.Item2 is not null).Select(x => x.Item2!).ToList();
        var applied = KitaWords.BandOf(rows[0].Item1) ;
        return new EntryList(Page<EntryRow>.From(entries, limit, e => Cursor.Encode(e.Id)), applied);
    }

    // the entry columns start at 1 here (column 0 is the band)
    internal static EntryRow RowAt(NpgsqlDataReader r) => new(r.GetGuid(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetGuid(4), r.IsDBNull(5) ? null : r.GetString(5), r.IsDBNull(6) ? null : r.GetInt32(6),
        r.IsDBNull(7) ? null : r.GetInt32(7), r.IsDBNull(8) ? null : r.GetInt32(8), r.IsDBNull(9) ? null : r.GetInt32(9), r.GetString(10), r.GetString(11), r.GetString(12), r.GetString(13), r.GetBoolean(14),
        r.IsDBNull(15) ? null : r.GetFieldValue<DateOnly>(15), r.GetFieldValue<string[]>(16), r.GetFieldValue<DateTimeOffset>(17), r.IsDBNull(18) ? null : r.GetString(18));
}
