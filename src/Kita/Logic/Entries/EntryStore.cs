using Base.Core;
using Base.Data;
using Npgsql;

namespace Kita.Entries;

/// <summary>Reading and writing an entry with the parts of its kind. Every statement names the person (DATA-03): an entry of another person is as if it did not exist.</summary>
public static class EntryStore
{
    public const string Columns = "e.id, e.kind, e.title, e.theme_id, t.name, t.colour, e.age_from, e.age_to, e.duration_min, e.group_size, e.place, e.goal, e.notes, e.favourite, e.ai_draft, e.areas, e.changed_at, t.key";

    public static EntryRow Row(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetGuid(3), r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetInt32(5),
        r.IsDBNull(6) ? null : r.GetInt32(6), r.IsDBNull(7) ? null : r.GetInt32(7), r.IsDBNull(8) ? null : r.GetInt32(8), r.GetString(9), r.GetString(10), r.GetString(11), r.GetString(12), r.GetBoolean(13),
        r.IsDBNull(14) ? null : r.GetFieldValue<DateOnly>(14), r.GetFieldValue<string[]>(15), r.GetFieldValue<DateTimeOffset>(16), r.IsDBNull(17) ? null : r.GetString(17));

    /// <summary>The entry with its parts in one batch, so it costs one trip (PERF-01). Null: not an entry of the person (live, or in the bin when <paramref name="binned"/>).</summary>
    public static async ValueTask<EntryDetail?> LoadAsync(SqlBatch batch, Guid id, Guid person, CancellationToken ct, bool binned = false)
    {
        var state = binned ? "is not null" : "is null";
        var rows = batch.Add($"select {Columns} from kt_entries e left join kt_themes t on t.id = e.theme_id and t.user_id = e.user_id where e.id = $1 and e.user_id = $2 and e.deleted_at {state}", Row, id, person);
        var parts = batch.Add("select p.kind, p.position, p.title, p.text, p.ready from kt_offer_parts p join kt_entries e on e.id = p.entry_id where p.entry_id = $1 and e.user_id = $2 order by p.kind desc, p.position",
            r => new OfferPart(r.GetString(0), r.GetInt32(1), r.GetString(2), r.GetString(3), r.GetBoolean(4)), id, person);
        var songs = batch.Add("select s.song_key, s.capo, s.chordpro from kt_songs s join kt_entries e on e.id = s.entry_id where s.entry_id = $1 and e.user_id = $2",
            r => new SongPart(r.GetString(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.GetString(2)), id, person);
        var forms = batch.Add("select f.form from kt_fingergames f join kt_entries e on e.id = f.entry_id where f.entry_id = $1 and e.user_id = $2", static r => r.GetString(0), id, person);
        var lines = batch.Add("select l.text, l.movement from kt_finger_lines l join kt_entries e on e.id = l.entry_id where l.entry_id = $1 and e.user_id = $2 order by l.position",
            r => new FingerLine(r.GetString(0), r.GetString(1)), id, person);
        var books = batch.Add("select b.author from kt_books b join kt_entries e on e.id = b.entry_id where b.entry_id = $1 and e.user_id = $2", static r => r.GetString(0), id, person);
        await batch.RunAsync(ct);
        if (rows.Items.Count != 1) return null;
        return new EntryDetail(rows.Items[0], parts.Items, songs.Items.Count > 0 ? songs.Items[0] : null, forms.Items.Count > 0 ? forms.Items[0] : "", lines.Items, books.Items.Count > 0 ? books.Items[0] : "");
    }

    public static async ValueTask<bool> ThemeIsOwnAsync(SqlTx tx, Guid? theme, Guid person, CancellationToken ct) =>
        theme is null || (await tx.QueryAsync("select 1 from kt_themes where id = $1 and user_id = $2", static r => r.GetInt32(0), ct, theme, person)).Count == 1;

    /// <summary>Writes a new entry. The caller has seeded the themes and checked the theme.</summary>
    public static async ValueTask InsertAsync(SqlTx tx, Guid id, Guid person, CleanEntry o, DateOnly? aiDraft, CancellationToken ct)
    {
        await tx.ExecAsync("insert into kt_entries (id, user_id, kind, title, theme_id, age_from, age_to, duration_min, group_size, place, goal, notes, areas, words, ai_draft) values ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14, $15)",
            ct, id, person, o.Kind, o.Title, o.Theme, o.AgeFrom, o.AgeTo, o.Duration, o.GroupSize, o.Place, o.Goal, o.Notes, o.Areas, o.Words, aiDraft);
        await PartsAsync(tx, id, person, o, [], ct);
    }

    /// <summary>Writes a changed entry of the same kind. False: no such live entry of the person of that kind. A material keeps its tick while its title stays.</summary>
    public static async ValueTask<bool> UpdateAsync(SqlTx tx, Guid id, Guid person, CleanEntry o, DateOnly? aiDraft, CancellationToken ct)
    {
        var changed = await tx.ExecAsync("update kt_entries set title = $3, theme_id = $4, age_from = $5, age_to = $6, duration_min = $7, group_size = $8, place = $9, goal = $10, notes = $11, areas = $12, words = $13, ai_draft = $14, changed_at = clock_timestamp() where id = $1 and user_id = $2 and kind = $15 and deleted_at is null",
            ct, id, person, o.Title, o.Theme, o.AgeFrom, o.AgeTo, o.Duration, o.GroupSize, o.Place, o.Goal, o.Notes, o.Areas, o.Words, aiDraft, o.Kind);
        if (changed != 1) return false;
        var ready = await tx.QueryAsync("select p.title from kt_offer_parts p join kt_entries e on e.id = p.entry_id where p.entry_id = $1 and e.user_id = $2 and p.kind = 'material' and p.ready", static r => r.GetString(0), ct, id, person);
        foreach (var table in new[] { "kt_offer_parts", "kt_songs", "kt_fingergames", "kt_finger_lines", "kt_books" })
            await tx.ExecAsync($"delete from {table} p using kt_entries e where p.entry_id = e.id and e.id = $1 and e.user_id = $2", ct, id, person);
        await PartsAsync(tx, id, person, o, ready, ct);
        return true;
    }

    // every insert selects from the person's own entry, so a part can never be written to another person's
    private static async ValueTask PartsAsync(SqlTx tx, Guid id, Guid person, CleanEntry o, IReadOnlyList<string> ready, CancellationToken ct)
    {
        const string Own = "from kt_entries where id = $1 and user_id = $2";
        var pos = 0;
        foreach (var (title, text) in o.Material)
            await tx.ExecAsync($"insert into kt_offer_parts (entry_id, kind, position, title, text, ready) select id, 'material', $3, $4, $5, $6 {Own}", ct, id, person, pos++, title, text, ready.Contains(title));
        pos = 0;
        foreach (var (title, text) in o.Steps)
            await tx.ExecAsync($"insert into kt_offer_parts (entry_id, kind, position, title, text) select id, 'step', $3, $4, $5 {Own}", ct, id, person, pos++, title, text);
        if (o.Song is { } s) await tx.ExecAsync($"insert into kt_songs (entry_id, song_key, capo, chordpro) select id, $3, $4, $5 {Own}", ct, id, person, s.Key, s.Capo, s.Chordpro);
        if (o.Kind == "fingergame")
        {
            await tx.ExecAsync($"insert into kt_fingergames (entry_id, form) select id, $3 {Own}", ct, id, person, o.Form);
            pos = 0;
            foreach (var l in o.Lines) await tx.ExecAsync($"insert into kt_finger_lines (entry_id, position, text, movement) select id, $3, $4, $5 {Own}", ct, id, person, pos++, l.Text, l.Movement);
        }
        if (o.Kind == "book") await tx.ExecAsync($"insert into kt_books (entry_id, author) select id, $3 {Own}", ct, id, person, o.Author);
    }
}
