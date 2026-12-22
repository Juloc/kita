using Base.Core;
using Base.Data;
using Base.Service;

namespace Kita.Entries;

/// <summary>One entry of the person with the parts of its kind, for the pages (with the notes; the tools read with <see cref="ReadEntry"/>). Another person's entry is "not found".</summary>
[NoTool("holds the notes, which no tool may read; read_entry is the tool")]
public sealed class ShowEntry : Service<Guid, EntryDetail>
{
    public override ServiceInfo Info => new(Op.Read, "kita.read");

    protected override async ValueTask<Result<EntryDetail>> Run(Call<Guid> c) =>
        await EntryStore.LoadAsync(c.Sql.Batch(), c.In, c.UserId, c.Ct) is { } d ? d : Error.NotFound();
}

/// <summary>Writes one entry of any kind from a form (one transaction). The input checks itself first; the themes are made on first use.</summary>
[NoTool("the form of the page; add_entry is the tool")]
public sealed class CreateEntry(TimeProvider clock) : Service<EntryInput, Guid>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override Error? Validate(EntryInput input) => EntryChecks.Clean(input).Check.Error;

    protected override async ValueTask<Result<Guid>> Run(Call<EntryInput> c)
    {
        var o = EntryChecks.Clean(c.In).Entry;
        await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
        if (!await EntryStore.ThemeIsOwnAsync(c.Tx, o.Theme, c.UserId, c.Ct)) return Error.Invalid("invalid", "The theme is not valid.");
        var id = Ids.New();
        await EntryStore.InsertAsync(c.Tx, id, c.UserId, o, c.In.AiDraft ? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) : null, c.Ct);
        return id;
    }
}

public sealed record EntryChange(Guid Id, EntryInput Entry);

/// <summary>Changes an entry of the person from its form; the kind stays. A person's save takes the draft mark of an AI away. Another person's entry is not found.</summary>
[NoTool("the form of the page; update_entry is the tool")]
public sealed class ChangeEntry : Service<EntryChange, None>
{
    public override ServiceInfo Info => new(Op.Write, "kita.write");

    protected override Error? Validate(EntryChange input) => EntryChecks.Clean(input.Entry).Check.Error;

    protected override async ValueTask<Result<None>> Run(Call<EntryChange> c)
    {
        var o = EntryChecks.Clean(c.In.Entry).Entry;
        await ThemeSeed.EnsureAsync(c.Tx, c.UserId, c.Ct);
        if (!await EntryStore.ThemeIsOwnAsync(c.Tx, o.Theme, c.UserId, c.Ct)) return Error.Invalid("invalid", "The theme is not valid.");
        return await EntryStore.UpdateAsync(c.Tx, c.In.Id, c.UserId, o, null, c.Ct) ? new None() : Error.NotFound();
    }
}
