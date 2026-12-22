using Base.Service;
using Base.Ui;

namespace Kita.Entries;

/// <summary>The question before a delete: the entry's title and what happens (it goes to the bin for 30 days). Posts to the page that does it.</summary>
[Page("/entries/{id:guid}/delete", "kita.write")]
public sealed class EntryDeletePage(ReadEntry read) : Page
{
    private EntryRow? _e;

    public override async ValueTask Load(PageContext c)
    {
        var result = await c.Run(read, c.RouteGuid("id") ?? Guid.Empty);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _e = result.Value.Entry;
    }

    public override void Define(PageBody page) =>
        page.Title("entry.delete_title").AddDialog(new Confirm("entry.delete_title", "entry.delete_text", "title", _e!.Title, "common.delete", $"/entries/{_e.Id}/trash", $"/entries/{_e.Id}") { IconName = Ic.Trash });
}

/// <summary>Moves the entry to the bin; the toast says which one and offers Undo. It has no page of its own (a get answers 405).</summary>
[Page("/entries/{id:guid}/trash", "kita.write", PostOnly = true, MaxBody = 4096)]
public sealed class EntryTrashPage(DeleteEntry delete) : Page
{
    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override void Define(PageBody page) { }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var id = c.RouteGuid("id") ?? Guid.Empty;
        var result = await c.Run(delete, id);
        if (!result.Ok) return PageResult.From(result.Error!);
        return PageResult.Redirect("/", "hint.deleted", action: new HintAction($"/entries/{id}/undo", "common.undo", Post: true), item: new HintItem("entry", id));
    }
}

/// <summary>The Undo of the toast: the entry comes back out of the bin (only the person's own, within 30 days).</summary>
[Page("/entries/{id:guid}/undo", "kita.write", PostOnly = true, MaxBody = 4096)]
public sealed class EntryUndoPage(UndoDeleteEntry undo) : Page
{
    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override void Define(PageBody page) { }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var id = c.RouteGuid("id") ?? Guid.Empty;
        var result = await c.Run(undo, id);
        return result.Ok ? PageResult.Redirect("/entries/" + id.ToString("D"), "hint.restored") : PageResult.From(result.Error!);
    }
}

/// <summary>Sets or clears the heart and leads back to where the person was.</summary>
[Page("/entries/{id:guid}/favourite", "kita.write", PostOnly = true, MaxBody = 4096)]
public sealed class EntryFavouritePage(SetFavourite set) : Page
{
    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override void Define(PageBody page) { }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var id = c.RouteGuid("id") ?? Guid.Empty;
        var result = await c.Run(set, new FavouriteChange(id, form.Get("on") == "1"));
        return result.Ok ? PageResult.Redirect(RequestChecks.LocalOrNull(form.Get("next")) ?? "/entries/" + id.ToString("D")) : PageResult.From(result.Error!);
    }
}
