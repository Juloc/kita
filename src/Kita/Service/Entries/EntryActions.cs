using System.Text.Json;
using System.Text.Json.Nodes;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Ui;

namespace Kita.Entries;

internal static class AiMarks
{
    /// <summary>The thing's name on the page "what my AI did" (text <c>aiact.entity.entry</c>).</summary>
    public const string Entity = "entry";

    /// <summary>The error of a tool that would change nothing, so its undo can never flip something it left as it was (TOOL-03).</summary>
    public static Error Unchanged() => Error.Conflict("entry.unchanged", "Nothing to change.");
}

/// <summary>Moves an entry of the person to the bin (30 days, pattern P4). Another person's entry is 404.</summary>
[Tool]
public sealed class MoveToBin(TimeProvider clock) : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(Restore) };

    protected override async ValueTask<Result<None>> Run(Call<Guid> c)
    {
        if (!await Bin.DeleteAsync(c.Tx, "kt_entries", c.In, c.UserId, clock.GetUtcNow(), c.Ct)) return Error.NotFound();
        if (c.Recording) c.Changed("update", AiMarks.Entity, c.In.ToString("D"), new JsonObject { ["inBin"] = false }, new JsonObject { ["inBin"] = true });
        return new None();
    }
}

/// <summary>Takes an entry of the person out of the bin (the Undo of the toast, and the tool).</summary>
[Tool]
public sealed class Restore(TimeProvider clock) : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<Guid> c)
    {
        if (!await Bin.RestoreAsync(c.Tx, "kt_entries", c.In, c.UserId, clock.GetUtcNow(), c.Ct)) return Error.NotFound();
        if (c.Recording) c.Changed("update", AiMarks.Entity, c.In.ToString("D"), new JsonObject { ["inBin"] = true }, new JsonObject { ["inBin"] = false });
        return new None();
    }
}

public sealed record FavouriteChange(Guid Id, bool Favourite);

/// <summary>Sets or clears the heart of an entry of the person.</summary>
[Tool]
public sealed class SetFavourite : Service<FavouriteChange, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoSetFavourite) };

    protected override async ValueTask<Result<None>> Run(Call<FavouriteChange> c)
    {
        var changed = await c.Tx.ExecAsync("update kt_entries set undo_favourite = case when $4 then favourite else undo_favourite end, favourite = $3 where id = $1 and user_id = $2 and deleted_at is null and favourite <> $3", c.Ct, c.In.Id, c.UserId, c.In.Favourite, c.Recording);
        if (changed == 1)
        {
            if (c.Recording) c.Changed("update", AiMarks.Entity, c.In.Id.ToString("D"), new JsonObject { ["favourite"] = !c.In.Favourite }, new JsonObject { ["favourite"] = c.In.Favourite });
            return new None();
        }
        var there = (await c.Tx.QueryAsync("select 1 from kt_entries where id = $1 and user_id = $2 and deleted_at is null", static r => r.GetInt32(0), c.Ct, c.In.Id, c.UserId)).Count == 1;
        if (!there) return Error.NotFound();
        // the page's heart pressed twice is fine; a tool that changed nothing says so
        return c.Recording ? AiMarks.Unchanged() : new None();
    }
}

[Tool]
public sealed class UndoSetFavourite : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<Guid> c) =>
        await c.Tx.ExecAsync("update kt_entries set favourite = undo_favourite, undo_favourite = null where id = $1 and user_id = $2 and deleted_at is null and undo_favourite is not null", c.Ct, c.In, c.UserId) == 1 ? new None() : AiMarks.Unchanged();
}

public sealed record MaterialChange(Guid Id, int Position, bool Ready);

/// <summary>Ticks or unticks one line of the material of an offer of the person.</summary>
[Tool]
public sealed class SetMaterialReady : Service<MaterialChange, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Undo = typeof(UndoSetMaterialReady) };

    protected override async ValueTask<Result<None>> Run(Call<MaterialChange> c)
    {
        var rows = await c.Tx.QueryAsync("select p.ready from kt_offer_parts p join kt_entries e on e.id = p.entry_id where e.id = $1 and e.user_id = $2 and e.deleted_at is null and p.kind = 'material' and p.position = $3 for update of p",
            static r => r.GetBoolean(0), c.Ct, c.In.Id, c.UserId, c.In.Position);
        if (rows.Count != 1) return Error.NotFound();
        if (rows[0] == c.In.Ready) return c.Recording ? AiMarks.Unchanged() : new None();
        await c.Tx.ExecAsync("update kt_offer_parts p set ready = $4 from kt_entries e where p.entry_id = e.id and e.id = $1 and e.user_id = $2 and p.kind = 'material' and p.position = $3", c.Ct, c.In.Id, c.UserId, c.In.Position, c.In.Ready);
        if (!c.Recording) return new None();
        await c.Tx.ExecAsync("update kt_entries set undo_material = jsonb_build_object('position', $3::int, 'ready', $4::boolean) where id = $1 and user_id = $2", c.Ct, c.In.Id, c.UserId, c.In.Position, rows[0]);
        c.Changed("update", AiMarks.Entity, c.In.Id.ToString("D"), new JsonObject { ["material"] = c.In.Position + 1, ["ready"] = rows[0] }, new JsonObject { ["material"] = c.In.Position + 1, ["ready"] = c.In.Ready });
        return new None();
    }
}

[Tool]
public sealed class UndoSetMaterialReady : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<Guid> c)
    {
        var changed = await c.Tx.ExecAsync("update kt_offer_parts p set ready = (e.undo_material->>'ready')::boolean from kt_entries e where p.entry_id = e.id and e.id = $1 and e.user_id = $2 and e.deleted_at is null and p.kind = 'material' and p.position = (e.undo_material->>'position')::int", c.Ct, c.In, c.UserId);
        if (changed != 1) return AiMarks.Unchanged();
        await c.Tx.ExecAsync("update kt_entries set undo_material = null where id = $1 and user_id = $2", c.Ct, c.In, c.UserId);
        return new None();
    }
}

/// <summary>What <see cref="DeleteForever"/> would remove: the title and the kind.</summary>
public sealed record DeletePreview(string Title, string Kind);

[NoTool("the preview of delete_forever")]
public sealed class PreviewDeleteForever : Service<Guid, DeletePreview>
{
    public override ServiceInfo Info => new(Op.Read, "kita.write");

    protected override async ValueTask<Result<DeletePreview>> Run(Call<Guid> c)
    {
        var rows = await c.Sql.QueryAsync("select title, kind from kt_entries where id = $1 and user_id = $2 and deleted_at is not null", r => new DeletePreview(r.GetString(0), r.GetString(1)), c.Ct, c.In, c.UserId);
        return rows.Count == 1 ? rows[0] : Error.NotFound();
    }
}

/// <summary>Deletes an entry that is in the bin for good. Through the tool door the whole entry goes into the base's archive first, so the person can restore it (TOOL-06).</summary>
[Tool]
public sealed class DeleteForever : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write") { Danger = Danger.Dangerous, Restore = typeof(RestoreDeletedEntry), Preview = typeof(PreviewDeleteForever) };

    protected override async ValueTask<Result<None>> Run(Call<Guid> c)
    {
        if (await EntryStore.LoadAsync(c.Tx.Batch(), c.In, c.UserId, c.Ct, binned: true) is not { } d) return Error.NotFound();
        if (c.Recording)
            c.Archive(AiMarks.Entity, c.In.ToString("D"), JsonSerializer.SerializeToNode(new Archived(EntryChecks.InputOf(d), d.Entry.Favourite, d.Entry.AiDraft, [.. d.Parts.Where(p => p.Ready).Select(p => p.Position)]))!);
        return await c.Tx.ExecAsync("delete from kt_entries where id = $1 and user_id = $2 and deleted_at is not null", c.Ct, c.In, c.UserId) == 1 ? new None() : Error.NotFound();
    }
}

/// <summary>What the archive keeps of an entry.</summary>
internal sealed record Archived(EntryInput Entry, bool Favourite, DateOnly? AiDraft, int[] Ready);

/// <summary>Puts an entry that an AI deleted back into the collection, for the person who presses Restore.</summary>
[NoTool("an AI never restores for itself")]
public sealed class RestoreDeletedEntry : Service<AiArchived, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override async ValueTask<Result<None>> Run(Call<AiArchived> c)
    {
        if (!Guid.TryParse(c.In.Id, out var id) || JsonSerializer.Deserialize<Archived>(c.In.Json) is not { } a) return Error.NotFound();
        var (o, check) = EntryChecks.Clean(a.Entry);
        if (check.Error is { } wrong) return wrong;
        await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
        if ((await c.Tx.QueryAsync("select 1 from kt_entries where id = $1", static r => r.GetInt32(0), c.Ct, id)).Count > 0) return AiMarks.Unchanged();
        if (!await EntryStore.ThemeIsOwnAsync(c.Tx, o.Theme, c.UserId, c.Ct)) o = o with { Theme = null };
        await EntryStore.InsertAsync(c.Tx, id, c.UserId, o, a.AiDraft, c.Ct);
        await c.Tx.ExecAsync("update kt_entries set favourite = $3 where id = $1 and user_id = $2", c.Ct, id, c.UserId, a.Favourite);
        await c.Tx.ExecAsync("update kt_offer_parts p set ready = true from kt_entries e where p.entry_id = e.id and e.id = $1 and e.user_id = $2 and p.kind = 'material' and p.position = any($3)", c.Ct, id, c.UserId, a.Ready);
        return new None();
    }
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
