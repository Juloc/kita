using Base.Core;
using Base.Data;
using Base.Service;

namespace Kita.Entries;

public sealed record OfferChange(Guid Id, OfferInput Offer);

/// <summary>Writes one offer of the person with its material and steps (one call, one transaction). The input checks itself first; the themes are made on first use; the statements name the owner (DATA-03).</summary>
[NoTool("the tool door of Kita comes later")]
public sealed class CreateOffer : Service<OfferInput, Guid>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override Error? Validate(OfferInput input) => OfferChecks.Clean(input).Check.Error;

    protected override async ValueTask<Result<Guid>> Run(Call<OfferInput> c)
    {
        var o = OfferChecks.Clean(c.In).Offer;
        await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
        if (!await OfferWrites.ThemeIsOwnAsync(c.Tx, o.Theme, c.UserId, c.Ct)) return Error.Invalid("invalid", "The theme is not valid.");
        var id = Ids.New();
        await c.Tx.ExecAsync("insert into kt_entries (id, user_id, kind, title, theme_id, age_from, age_to, duration_min, group_size, place, goal, notes, areas) values ($1, $2, 'offer', $3, $4, $5, $6, $7, $8, $9, $10, $11, $12)",
            c.Ct, id, c.UserId, o.Title, o.Theme, o.AgeFrom, o.AgeTo, o.Duration, o.GroupSize, o.Place, o.Goal, o.Notes, o.Areas);
        await OfferWrites.PartsAsync(c.Tx, id, o, c.Ct);
        return id;
    }
}

/// <summary>Changes an offer of the person. Another person's entry is not found, as if it did not exist.</summary>
[NoTool("the tool door of Kita comes later")]
public sealed class UpdateOffer : Service<OfferChange, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override Error? Validate(OfferChange input) => OfferChecks.Clean(input.Offer).Check.Error;

    protected override async ValueTask<Result<None>> Run(Call<OfferChange> c)
    {
        var o = OfferChecks.Clean(c.In.Offer).Offer;
        await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
        if (!await OfferWrites.ThemeIsOwnAsync(c.Tx, o.Theme, c.UserId, c.Ct)) return Error.Invalid("invalid", "The theme is not valid.");
        var changed = await c.Tx.ExecAsync("update kt_entries set title = $3, theme_id = $4, age_from = $5, age_to = $6, duration_min = $7, group_size = $8, place = $9, goal = $10, notes = $11, areas = $12, changed_at = now() where id = $1 and user_id = $2 and kind = 'offer' and deleted_at is null",
            c.Ct, c.In.Id, c.UserId, o.Title, o.Theme, o.AgeFrom, o.AgeTo, o.Duration, o.GroupSize, o.Place, o.Goal, o.Notes, o.Areas);
        if (changed != 1) return Error.NotFound();
        await c.Tx.ExecAsync("delete from kt_offer_parts where entry_id = $1", c.Ct, c.In.Id);
        await OfferWrites.PartsAsync(c.Tx, c.In.Id, o, c.Ct);
        return new None();
    }
}

internal static class OfferWrites
{
    public static async ValueTask<bool> ThemeIsOwnAsync(SqlTx tx, Guid? theme, Guid person, CancellationToken ct) =>
        theme is null || (await tx.QueryAsync("select 1 from kt_themes where id = $1 and user_id = $2", static r => r.GetInt32(0), ct, theme, person)).Count == 1;

    public static async ValueTask PartsAsync(SqlTx tx, Guid entry, CleanOffer o, CancellationToken ct)
    {
        var pos = 0;
        foreach (var (title, text) in o.Material) await tx.ExecAsync("insert into kt_offer_parts (entry_id, kind, position, title, text) values ($1, 'material', $2, $3, $4)", ct, entry, pos++, title, text);
        pos = 0;
        foreach (var (title, text) in o.Steps) await tx.ExecAsync("insert into kt_offer_parts (entry_id, kind, position, title, text) values ($1, 'step', $2, $3, $4)", ct, entry, pos++, title, text);
    }
}
