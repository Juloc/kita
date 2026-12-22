using Base.Core;
using Base.Service;

namespace Kita.Entries;

/// <summary>One entry of the person with its material and steps. The statements name the owner (DATA-03): another person's entry is "not found".</summary>
[NoTool("the tool door of Kita comes later")]
public sealed class ReadEntry : Service<Guid, EntryDetail>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<EntryDetail>> Run(Call<Guid> c)
    {
        // one batch: the entry and its parts cost one trip (PERF-01)
        var batch = c.Sql.Batch();
        var rows = batch.Add($"select {ReadEntries.Columns} from kt_entries e left join kt_themes t on t.id = e.theme_id where e.id = $1 and e.user_id = $2 and e.deleted_at is null", ReadEntries.Row, c.In, c.UserId);
        var parts = batch.Add("select p.kind, p.position, p.title, p.text from kt_offer_parts p join kt_entries e on e.id = p.entry_id where p.entry_id = $1 and e.user_id = $2 order by p.kind desc, p.position",
            r => new OfferPart(r.GetString(0), r.GetInt32(1), r.GetString(2), r.GetString(3)), c.In, c.UserId);
        await batch.RunAsync(c.Ct);
        if (rows.Items.Count != 1) return Error.NotFound();
        return new EntryDetail(rows.Items[0], parts.Items);
    }
}
