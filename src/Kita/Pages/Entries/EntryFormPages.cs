using Base.Core;
using Base.Service;
using Base.Ui;

namespace Kita.Entries;

/// <summary>The form of an entry, shared by the new page and the edit page: title, theme, ages and areas for every kind, then the fields of the kind, and the notes.</summary>
internal static class EntryForm
{
    public static IComponent Build(string action, string cancelHref, FormState state, IReadOnlyList<ThemeRow> themes, EntryInput start, string saveKey, bool aiDraft = false)
    {
        var kind = start.Kind;
        var choices = new List<Choice> { new("", "entry.no_theme") };
        choices.AddRange(themes.Select(t => t.Key is { } key ? new Choice(t.Id.ToString("D"), "theme." + key) : new Choice(t.Id.ToString("D"), "", Text: t.Name)));
        var areas = KitaWords.Areas.Select(a => (IComponent)new FormCheck("area_" + a, "area." + a, state, start.Areas?.Contains(a) == true)).ToArray();
        var title = new FormControl("title", "entry.title", state, maxLength: EntryChecks.MaxTitle, start: start.Title).Hints("off");
        // a song may take its title from the imported sheet, so the browser does not insist on one
        if (kind != "song") title.Required();
        var fields = new List<IComponent>
        {
            new HiddenField("kind", kind),
            title,
            new FormSelect("theme", "entry.theme", state, [.. choices], start.Theme ?? ""),
            new FormControl("age_from", "entry.age_from", state, ControlKind.Number, start: start.AgeFrom ?? "").Range("0", "18"),
            new FormControl("age_to", "entry.age_to", state, ControlKind.Number, start: start.AgeTo ?? "").Range("0", "18"),
        };
        switch (kind)
        {
            case "offer":
                fields.Add(new FormControl("duration", "entry.duration", state, ControlKind.Number, start: start.Duration ?? "").Range("1", "480"));
                fields.Add(new FormControl("group_size", "entry.group_size", state, maxLength: EntryChecks.MaxGroupSize, start: start.GroupSize).Hint("entry.group_size_hint"));
                fields.Add(new FormControl("place", "entry.place", state, maxLength: EntryChecks.MaxPlace, start: start.Place));
                fields.Add(new FormControl("goal", "entry.goal", state, ControlKind.Multiline, maxLength: EntryChecks.MaxGoal, start: start.Goal));
                fields.Add(new FormControl("material", "entry.material", state, ControlKind.Multiline, start: start.Material).Hint("entry.material_hint"));
                fields.Add(new FormControl("steps", "entry.steps", state, ControlKind.Multiline, start: start.Steps).Hint("entry.steps_hint"));
                break;
            case "song":
                fields.Add(new FormControl("tonality", "entry.tonality", state, maxLength: EntryChecks.MaxTonality, start: start.Tonality).Raw("characters").Hints("off"));
                fields.Add(new FormControl("capo", "entry.capo", state, ControlKind.Number, start: start.Capo ?? "").Range("0", "12"));
                fields.Add(new FormControl("chordpro", "entry.chordpro", state, ControlKind.Code, start: start.Chordpro).Hint("entry.chordpro_hint"));
                fields.Add(new FormControl("import", "entry.import", state, ControlKind.Code).Hint("entry.import_hint"));
                break;
            case "fingergame":
                fields.Add(new FormSelect("form", "entry.form", state, [.. KitaWords.Forms.Select(f => new Choice(f, "form." + f))], start.Form.Length > 0 ? start.Form : "finger"));
                fields.Add(new FormControl("lines", "entry.lines", state, ControlKind.Multiline, start: start.Lines).Hint("entry.lines_hint"));
                break;
            default:
                fields.Add(new FormControl("author", "entry.author", state, maxLength: EntryChecks.MaxAuthor, start: start.Author));
                break;
        }
        fields.Add(new El(Tag.Div, areas).Class("cluster"));
        fields.Add(new FormControl("notes", "entry.notes", state, ControlKind.Multiline, maxLength: EntryChecks.MaxNotes, start: start.Notes).Hint("entry.notes_hint"));
        if (aiDraft) fields.Add(new HiddenField("ai_draft", "1"));
        var form = new Form(action, [.. fields]) { Id = "entry-form" };
        var bar = new ActionBar(null, null, new LinkButton(cancelHref, "common.cancel", ButtonKind.Quiet) { IconName = Ic.X }, new Button(saveKey, ButtonKind.Primary) { FormId = "entry-form", IconName = Ic.Check }) { Pill = true };
        return new El(Tag.Div, form, bar);
    }

    public static EntryInput Read(FormData f) => new(f.Get("kind"), f.Get("title"), f.Get("theme"), f.Get("age_from"), f.Get("age_to"),
        [.. KitaWords.Areas.Where(a => f.Get("area_" + a) == "1" || f.Get("area_" + a) == "on")], f.Get("notes"),
        f.Get("duration"), f.Get("group_size"), f.Get("place"), f.Get("goal"), f.Get("material"), f.Get("steps"),
        f.Get("tonality"), f.Get("capo"), f.Get("chordpro"), f.Get("import"), f.Get("form"), f.Get("lines"), f.Get("author"), f.Get("ai_draft") == "1");
}

/// <summary>
/// "New entry": a choice of the kind, then its form with the themes (the built-in ones until the first write) and the default ages of the person's group. A good post leads to the new entry.
/// A post with <c>draft=view</c> (from the ideas page) only shows the form filled with a draft of the AI and stores nothing; the form's own save does.
/// </summary>
[Page("/entries/new", "kita.write", MaxBody = 512 * 1024)]
public sealed class EntryNewPage(ReadThemes readThemes, Settings.ReadGroup readGroup, CreateEntry create) : Page
{
    private IReadOnlyList<ThemeRow> _themes = [];
    private string _group = "both", _kind = "offer";
    private EntryInput? _draft;

    public override async ValueTask Load(PageContext c)
    {
        _kind = c.Query("kind") is { } k && KitaWords.Kinds.Contains(k) ? k : "offer";
        var themes = await c.Run(readThemes, default);
        if (!themes.Ok) { c.Fail(themes.Error!); return; }
        _themes = themes.Value;
        var group = await c.Run(readGroup, default);
        if (group.Ok) _group = group.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        if (form.Get("draft") == "view")
        {
            await Load(c);
            if (c.Error is { } failed) return PageResult.From(failed);
            _draft = EntryForm.Read(form) with { AiDraft = true };
            return PageResult.Render();
        }
        var result = await c.Run(create, EntryForm.Read(form));
        if (result.Ok) return PageResult.Redirect("/entries/" + result.Value.ToString("D"), "hint.saved");
        await Load(c);
        return PageResult.From(result.Error!);
    }

    public override void Define(PageBody page)
    {
        var (from, to) = KitaWords.DefaultAges(_group);
        // a save that was refused shows the form again and keeps the mark of the draft
        var aiDraft = _draft is not null || Form.Value("ai_draft", "") == "1";
        var start = _draft ?? new EntryInput(_kind, "", AgeFrom: from?.ToString(), AgeTo: to?.ToString());
        var back = aiDraft ? "/ideen" : "/";
        page.Title("entry.new").Back(back).Layout("narrow stack");
        if (aiDraft) page.Add(Notice.Info("ideas.not_saved_yet"));
        else page.Add(new Capsule("entry.kind", [.. KitaWords.Kinds.Select(k => new NavLink("/entries/new?kind=" + k, EntryWords.Kind(k), _kind == k, EntryWords.KindIcon(k)))]));
        page.Add(new Card(null, EntryForm.Build("/entries/new?kind=" + _kind, back, Form, _themes, start, "entry.add", aiDraft)));
    }
}

/// <summary>"Edit entry". Another person's entry (or one that does not exist) is 404 for the page and for the post.</summary>
[Page("/entries/{id:guid}/edit", "kita.write", MaxBody = 512 * 1024)]
public sealed class EntryEditPage(ShowEntry read, ReadThemes readThemes, ChangeEntry change) : Page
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
        var result = await c.Run(change, new EntryChange(id, EntryForm.Read(form)));
        if (result.Ok) return PageResult.Redirect("/entries/" + id.ToString("D"), "hint.changed");
        await Load(c);
        return PageResult.From(result.Error!);
    }

    public override void Define(PageBody page)
    {
        var e = _d!.Entry;
        page.Title("entry.edit").Back("/entries/" + e.Id.ToString("D")).Layout("narrow stack");
        page.Add(new Card(null, EntryForm.Build($"/entries/{e.Id}/edit", $"/entries/{e.Id}", Form, _themes, EntryChecks.InputOf(_d), "common.save")));
    }
}
