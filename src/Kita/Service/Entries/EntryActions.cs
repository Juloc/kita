using Base.Core;
using Base.Data;
using Base.Service;
using Base.Ui;

namespace Kita.Entries;

/// <summary>Moves an entry of the person to the bin (30 days, pattern P4). Another person's entry is 404.</summary>
[NoTool("moving to the bin is the person's own step")]
public sealed class DeleteEntry(TimeProvider clock) : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<Guid> c) =>
        await Bin.DeleteAsync(c.Tx, "kt_entries", c.In, c.UserId, clock.GetUtcNow(), c.Ct) ? new None() : Error.NotFound();
}

/// <summary>Takes an entry of the person out of the bin (the Undo of the toast).</summary>
[NoTool("the person's own Undo")]
public sealed class UndoDeleteEntry(TimeProvider clock) : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<Guid> c) =>
        await Bin.RestoreAsync(c.Tx, "kt_entries", c.In, c.UserId, clock.GetUtcNow(), c.Ct) ? new None() : Error.NotFound();
}

public sealed record FavouriteChange(Guid Id, bool Favourite);

/// <summary>Sets or clears the heart of an entry of the person.</summary>
[NoTool("the tool door of Kita comes later")]
public sealed class SetFavourite : Service<FavouriteChange, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<FavouriteChange> c) =>
        await c.Tx.ExecAsync("update kt_entries set favourite = $3 where id = $1 and user_id = $2 and deleted_at is null", c.Ct, c.In.Id, c.UserId, c.In.Favourite) == 1 ? new None() : Error.NotFound();
}

/// <summary>The title of an entry of the person, live or in the bin, for the name in the toast of a delete. Only their own entry.</summary>
[NoTool("the name in a toast after the person's own step")]
public sealed class ReadEntryTitle : Service<Guid, string>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<string>> Run(Call<Guid> c)
    {
        var rows = await c.Sql.QueryAsync("select title from kt_entries where id = $1 and user_id = $2", r => r.GetString(0), c.Ct, c.In, c.UserId);
        return rows.Count == 1 ? rows[0] : Error.NotFound();
    }
}

public sealed class EntryHintNames(RequestScope scope, ReadEntryTitle read) : IHintNames
{
    public async ValueTask<string?> NameOf(string kind, Guid id, Caller caller, CancellationToken ct)
    {
        if (kind != "entry") return null;
        var result = await scope.Run(read, id, ct);
        return result.Ok ? result.Value : null;
    }
}
