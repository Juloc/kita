using Base.Core;
using Base.Service;
using Kita.Entries;

namespace Kita.Settings;

/// <summary>The group the person works with (<c>kita.group</c>: krippe, kindergarten or both; both when not set). Any signed-in person reads their own setting. The statement names the person (DATA-03).</summary>
[NoTool("a page setting, not for an AI")]
public sealed class ReadGroup : Service<None, string>
{
    public override ServiceInfo Info => new(Op.Read, Permissions.Session);

    protected override async ValueTask<Result<string>> Run(Call<None> c)
    {
        var rows = await c.Sql.QueryAsync("select value #>> '{}' from user_settings where user_id = $1 and key = 'kita.group'", static r => r.GetString(0), c.Ct, c.UserId);
        return rows.Count == 1 && KitaWords.Groups.Contains(rows[0]) ? rows[0] : "both";
    }
}
