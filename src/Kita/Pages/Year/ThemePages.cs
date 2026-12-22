using System.Globalization;
using Base.Core;
using Base.Service;
using Base.Ui;
using Kita.Entries;

namespace Kita.Year;

/// <summary>The fields of a theme, shared by the new dialog and the edit dialog: name, colour, months and whether it is a ritual. A built-in theme has no name field, its name follows the language.</summary>
internal static class ThemeForm
{
    public static IEnumerable<IComponent> Fields(FormState state, ThemeRow start)
    {
        var fields = new List<IComponent>();
        if (start.Key is null) fields.Add(new FormControl("name", "theme.name", state, maxLength: Themes.MaxName, start: start.Name).Required().Hints("off"));
        else fields.Add(new Muted(new T("theme.builtin_note")));
        fields.Add(new FormSelect("colour", "theme.colour_label", state, [.. Enumerable.Range(0, 10).Select(i => new Choice(Number(i), "theme.colour." + Number(i)))], Number(start.Colour)));
        fields.Add(new Muted(new T("theme.months")));
        fields.Add(new El(Tag.Div, [.. Enumerable.Range(0, 12).Select(i => (JahrPage.StartMonth - 1 + i) % 12 + 1)
            .Select(m => (IComponent)new FormCheck("month_" + Number(m), "day.mon." + Number(m), state, start.Months?.Contains(m) == true))]).Class("cluster"));
        if (start.Key is null)
        {
            fields.Add(new FormCheck("ritual", "theme.ritual", state, start.IsRitual));
            fields.Add(new HiddenField("own", "1"));       // tells the post that name and ritual were on the form
        }
        return fields;
    }

    public static int[] Months(FormData f) => [.. Enumerable.Range(1, 12).Where(m => Checked(f, "month_" + Number(m)))];

    public static bool Checked(FormData f, string name) => f.Get(name) is "1" or "on";

    public static int Colour(FormData f) => int.TryParse(f.Get("colour"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
}

/// <summary>The themes of the person, each with its number of entries; a row leads to the theme's dialog.</summary>
[Page("/jahr/themen", "kita.write")]
public sealed class ThemeListPage(ReadThemesCounted read) : Page
{
    private List<ThemeRow> _themes = [];

    public override async ValueTask Load(PageContext c)
    {
        var result = await c.Run(read, default);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _themes = result.Value;
    }

    public override void Define(PageBody page)
    {
        page.Title("year.manage").Back("/jahr").Layout("narrow stack");
        page.Add(new Card(null, new RowList(_themes.Select(t => (IComponent)new ListRow(null, new ThemeTag(t), null, new Text(t.Count.ToString(CultureInfo.InvariantCulture))) { Href = "/jahr/themen/" + t.Id.ToString("D") }))));
        page.Add(new ActionBar(null, null, new LinkButton("/jahr/themen/new", "theme.new", ButtonKind.Primary) { IconName = Ic.Plus }) { Pill = true });
    }
}

[Page("/jahr/themen/new", "kita.write", MaxBody = 8192)]
public sealed class ThemeNewPage(AddTheme add) : Page
{
    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(add, new NewTheme(form.Get("name"), null, ThemeForm.Months(form), ThemeForm.Colour(form), ThemeForm.Checked(form, "ritual")));
        return result.Ok ? PageResult.Redirect("/jahr", "hint.saved") : PageResult.From(result.Error!);
    }

    public override void Define(PageBody page) =>
        page.Title("theme.new").AddDialog(new FormDialog<None>("theme.new", "/jahr/themen/new", "/jahr/themen", default, _ =>
            ThemeForm.Fields(Form, new ThemeRow(Guid.Empty, "", null, 0, false))) { SubmitKey = "theme.add" });
}

/// <summary>One theme of the person: change it, or for an own one ask to delete it. Another person's theme is not found.</summary>
[Page("/jahr/themen/{id:guid}", "kita.write", MaxBody = 8192)]
public sealed class ThemeEditPage(ReadThemes read, UpdateTheme update) : Page
{
    private ThemeRow _theme = default!;

    public override async ValueTask Load(PageContext c)
    {
        var result = await c.Run(read, default);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        var id = c.RouteGuid("id") ?? Guid.Empty;
        if (result.Value.FirstOrDefault(t => t.Id == id) is not { } theme) { c.Fail(Error.NotFound()); return; }
        _theme = theme;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var id = c.RouteGuid("id") ?? Guid.Empty;
        // a built-in theme has no name and no ritual field: null keeps them
        var own = form.Get("own") == "1";
        var result = await c.Run(update, new ThemeUpdate(id, own ? form.Get("name") : null, null, ThemeForm.Months(form), ThemeForm.Colour(form), own ? ThemeForm.Checked(form, "ritual") : null));
        return result.Ok || result.Error!.Code == "entry.unchanged" ? PageResult.Redirect("/jahr/themen", "hint.changed") : PageResult.From(result.Error!);
    }

    public override void Define(PageBody page)
    {
        var path = "/jahr/themen/" + _theme.Id.ToString("D");
        var start = _theme.Key is null ? new IComponent[] { new LinkButton(path + "/delete", "common.delete", ButtonKind.Quiet) { IconName = Ic.Trash, Dialog = true } } : [];
        page.Title("theme.edit").AddDialog(new FormDialog<ThemeRow>("theme.edit", path, "/jahr/themen", _theme, t => ThemeForm.Fields(Form, t)) { Start = start });
    }
}

/// <summary>The question before a theme is deleted: its entries stay, without a theme.</summary>
[Page("/jahr/themen/{id:guid}/delete", "kita.write", MaxBody = 4096)]
public sealed class ThemeDeletePage(PreviewDeleteTheme preview, DeleteTheme delete) : Page
{
    private ThemeDeletePreview _what = default!;
    private Guid _id;

    public override async ValueTask Load(PageContext c)
    {
        _id = c.RouteGuid("id") ?? Guid.Empty;
        var result = await c.Run(preview, _id);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _what = result.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(delete, c.RouteGuid("id") ?? Guid.Empty);
        return result.Ok ? PageResult.Redirect("/jahr/themen", "hint.deleted") : PageResult.From(result.Error!);
    }

    public override void Define(PageBody page) =>
        page.Title("theme.delete_title").AddDialog(new Confirm("theme.delete_title", "theme.delete_text", "name", _what.Name, "common.delete", $"/jahr/themen/{_id}/delete", $"/jahr/themen/{_id}") { IconName = Ic.Trash });
}
