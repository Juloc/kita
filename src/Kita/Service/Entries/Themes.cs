using System.Security.Cryptography;
using System.Text;
using Base.Core;
using Base.Data;
using Base.Service;

namespace Kita.Entries;

/// <summary>
/// The themes of the person in their order. Another person's themes are never read (DATA-01). A person who has none yet sees the built-in ones, without a write (a GET never writes): the first write of an entry stores them under the same ids.
/// </summary>
[NoTool("the tool door of Kita comes later")]
public sealed class ReadThemes : Service<None, List<ThemeRow>>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<List<ThemeRow>>> Run(Call<None> c)
    {
        var rows = await c.Sql.QueryAsync("select id, name, season, colour, is_ritual, key from kt_themes where user_id = $1 order by position, name", ThemeSeed.Row, c.Ct, c.UserId);
        return rows.Count > 0 ? rows : ThemeSeed.BuiltIn(c.UserId);
    }
}

/// <summary>The built-in themes: the four seasons and the six rituals. They are stored on the person's first write of an entry.</summary>
public static class ThemeSeed
{
    private sealed record Built(string Key, string Name, string? Season, int[] Months, int Colour, bool Ritual);

    // the name is what the row stores; a page shows the text theme.<key> instead
    private static readonly Built[] All =
    [
        new("spring", "Frühling", "spring", [3, 4, 5], 4, false),
        new("summer", "Sommer", "summer", [6, 7, 8], 2, false),
        new("autumn", "Herbst", "autumn", [9, 10, 11], 1, false),
        new("winter", "Winter", "winter", [12, 1, 2], 6, false),
        new("greeting", "Begrüßung", null, [], 8, true),
        new("farewell", "Abschied", null, [], 9, true),
        new("birthday", "Geburtstag", null, [], 3, true),
        new("changing", "Wickeln", null, [], 5, true),
        new("sleeping", "Schlafen", null, [], 7, true),
        new("settling", "Eingewöhnung", null, [], 0, true),
    ];

    public static ThemeRow Row(Npgsql.NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetInt32(3), r.GetBoolean(4), r.IsDBNull(5) ? null : r.GetString(5));

    /// <summary>The id of a built-in theme of a person: the same before and after it is stored, so a form that was shown from the built-ins posts an id that exists after the write. Not a secret; a hash only to make an id from two values.</summary>
    public static Guid IdOf(Guid person, string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes(person.ToString("N") + ":" + key)).AsSpan(0, 16));

    public static List<ThemeRow> BuiltIn(Guid person) => [.. All.Select(t => new ThemeRow(IdOf(person, t.Key), t.Name, t.Season, t.Colour, t.Ritual, t.Key))];

    public static async ValueTask EnsureAsync(SqlTx tx, Guid person, CancellationToken ct)
    {
        // the person's row in users is locked first so two first writes do not both seed
        await tx.ExecAsync("select 1 from users where id = $1 for update", ct, person);
        if ((await tx.QueryAsync("select 1 from kt_themes where user_id = $1 limit 1", static r => r.GetInt32(0), ct, person)).Count > 0) return;
        for (var i = 0; i < All.Length; i++)
        {
            var t = All[i];
            await tx.ExecAsync("insert into kt_themes (id, user_id, name, season, months, colour, is_ritual, position, key) values ($1, $2, $3, $4, $5, $6, $7, $8, $9)",
                ct, IdOf(person, t.Key), person, t.Name, t.Season, t.Months, t.Colour, t.Ritual, i + 1, t.Key);
        }
    }
}
