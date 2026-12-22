using Base.Core;
using Base.Service;
using Base.Ui;

namespace Kita.Entries;

/// <summary>The form of an offer, shared by the new page and the edit page: title, theme, ages, duration, group, place, goal, areas, material lines, step lines, notes.</summary>
internal static class OfferForm
{
    public static IComponent Build(string action, string cancelHref, FormState state, IReadOnlyList<ThemeRow> themes, OfferInput start, string saveKey)
    {
        var choices = new List<Choice> { new("", "entry.no_theme") };
        choices.AddRange(themes.Select(t => t.Key is { } key ? new Choice(t.Id.ToString("D"), "theme." + key) : new Choice(t.Id.ToString("D"), "", Text: t.Name)));
        var areas = KitaWords.Areas.Select(a => (IComponent)new FormCheck("area_" + a, "area." + a, state, start.Areas.Contains(a))).ToArray();
        var form = new Form(action,
            new FormControl("title", "entry.title", state, maxLength: 200, start: start.Title).Required().Hints("off"),
            new FormSelect("theme", "entry.theme", state, [.. choices], start.Theme ?? ""),
            new FormControl("age_from", "entry.age_from", state, ControlKind.Number, start: start.AgeFrom ?? "").Range("0", "18"),
            new FormControl("age_to", "entry.age_to", state, ControlKind.Number, start: start.AgeTo ?? "").Range("0", "18"),
            new FormControl("duration", "entry.duration", state, ControlKind.Number, start: start.Duration ?? "").Range("1", "480"),
            new FormControl("group_size", "entry.group_size", state, maxLength: 20, start: start.GroupSize).Hint("entry.group_size_hint"),
            new FormControl("place", "entry.place", state, maxLength: 100, start: start.Place),
            new FormControl("goal", "entry.goal", state, ControlKind.Multiline, maxLength: 1000, start: start.Goal),
            new El(Tag.Div, areas).Class("cluster"),
            new FormControl("material", "entry.material", state, ControlKind.Multiline, start: start.Material).Hint("entry.material_hint"),
            new FormControl("steps", "entry.steps", state, ControlKind.Multiline, start: start.Steps).Hint("entry.steps_hint"),
            new FormControl("notes", "entry.notes", state, ControlKind.Multiline, maxLength: 4000, start: start.Notes)) { Id = "offer-form" };
        var bar = new ActionBar(null, null, new LinkButton(cancelHref, "common.cancel", ButtonKind.Quiet) { IconName = Ic.X }, new Button(saveKey, ButtonKind.Primary) { FormId = "offer-form", IconName = Ic.Check }) { Pill = true };
        return new El(Tag.Div, form, bar);
    }

    public static OfferInput Read(FormData f) => new(f.Get("title"), f.Get("theme"), f.Get("age_from"), f.Get("age_to"), f.Get("duration"), f.Get("group_size"), f.Get("place"), f.Get("goal"), f.Get("notes"),
        [.. KitaWords.Areas.Where(a => f.Get("area_" + a) == "1" || f.Get("area_" + a) == "on")], f.Get("material"), f.Get("steps"));
}

/// <summary>"New offer": the form with the themes (the built-in ones until the first write) and the default ages of the person's group. A good post leads to the new entry.</summary>
[Page("/entries/new", "kita.write")]
public sealed class EntryNewPage(ReadThemes readThemes, Settings.ReadGroup readGroup, CreateOffer create) : Page
{
    private IReadOnlyList<ThemeRow> _themes = [];
    private string _group = "both";

    public override async ValueTask Load(PageContext c)
    {
        var themes = await c.Run(readThemes, default);
        if (!themes.Ok) { c.Fail(themes.Error!); return; }
        _themes = themes.Value;
        var group = await c.Run(readGroup, default);
        if (group.Ok) _group = group.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(create, OfferForm.Read(form));
        if (result.Ok) return PageResult.Redirect("/entries/" + result.Value.ToString("D"), "hint.saved");
        await Load(c);
        return PageResult.From(result.Error!);
    }

    public override void Define(PageBody page)
    {
        var (from, to) = KitaWords.DefaultAges(_group);
        var start = new OfferInput("", null, from?.ToString(), to?.ToString(), null, "", "", "", "", [], "", "");
        page.Title("entry.new").Back("/").Layout("narrow stack");
        page.Add(new Card(null, OfferForm.Build("/entries/new", "/", Form, _themes, start, "entry.add")));
    }
}

/// <summary>"Edit offer". Another person's entry (or one that does not exist) is 404 for the page and for the post.</summary>
[Page("/entries/{id:guid}/edit", "kita.write")]
public sealed class EntryEditPage(ReadEntry read, ReadThemes readThemes, UpdateOffer update) : Page
{
    private EntryDetail? _d;
    private IReadOnlyList<ThemeRow> _themes = [];

    public override async ValueTask Load(PageContext c)
    {
        var result = await c.Run(read, c.RouteGuid("id") ?? Guid.Empty);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _d = result.Value;
        var themes = await c.Run(readThemes, default);
        if (!themes.Ok) { c.Fail(themes.Error!); return; }
        _themes = themes.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var id = c.RouteGuid("id") ?? Guid.Empty;
        var result = await c.Run(update, new OfferChange(id, OfferForm.Read(form)));
        if (result.Ok) return PageResult.Redirect("/entries/" + id.ToString("D"), "hint.changed");
        await Load(c);
        return PageResult.From(result.Error!);
    }

    public override void Define(PageBody page)
    {
        var e = _d!.Entry;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string Joined(string kind) => string.Join('\n', _d.Parts.Where(p => p.Kind == kind).Select(OfferChecks.Line));
        var start = new OfferInput(e.Title, e.ThemeId?.ToString("D"), e.AgeFrom?.ToString(inv), e.AgeTo?.ToString(inv), e.DurationMin?.ToString(inv), e.GroupSize, e.Place, e.Goal, e.Notes, e.Areas, Joined("material"), Joined("step"));
        page.Title("entry.edit").Back("/entries/" + e.Id.ToString("D")).Layout("narrow stack");
        page.Add(new Card(null, OfferForm.Build($"/entries/{e.Id}/edit", $"/entries/{e.Id}", Form, _themes, start, "common.save")));
    }
}
