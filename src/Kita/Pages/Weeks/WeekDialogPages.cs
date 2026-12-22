using Base.Core;
using Base.Ui;
using Kita.Entries;

namespace Kita.Weeks;

/// <summary>The dialog pages of one week: which week the address names, and where they lead back.</summary>
public abstract class WeekDialogPage : Page
{
    protected DateOnly Monday { get; private set; }
    protected string Back => WeekWords.WeekHref(Monday);
    protected string Path(string last) => "/week/" + WeekRules.Text(Monday) + "/" + last;

    protected bool Named(PageContext c)
    {
        if (WeekRules.Parse(c.Route("date")) is not { } date) { c.Fail(Error.NotFound()); return false; }
        Monday = WeekRules.MondayOf(date);
        return true;
    }
}

[Page("/week/{date}/theme", "kita.write", MaxBody = 4096)]
public sealed class WeekThemePage(ReadWeek read, ReadThemes themes, SetWeekTheme set) : WeekDialogPage
{
    private WeekAnswer _w = default!;
    private IReadOnlyList<ThemeRow> _themes = [];

    public override async ValueTask Load(PageContext c)
    {
        if (!Named(c)) return;
        var week = await c.Run(read, new WeekQuery(Monday));
        if (!week.Ok) { c.Fail(week.Error!); return; }
        var all = await c.Run(themes, default);
        if (!all.Ok) { c.Fail(all.Error!); return; }
        (_w, _themes) = (week.Value, all.Value);
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        if (!Named(c)) return PageResult.From(Error.NotFound());
        var result = await c.Run(set, new ThemeInput(Monday, form.Get("theme"), form.Get("title")));
        return result.Ok ? WeekWords.Done(Back, "week.theme_saved", result.Value) : WeekWords.Failed(result.Error!);
    }

    public override void Define(PageBody page)
    {
        var choices = new List<Choice> { new("", "week.no_theme") };
        choices.AddRange(_themes.Select(t => t.Key is { } key ? new Choice(t.Id.ToString("D"), "theme." + key) : new Choice(t.Id.ToString("D"), "", Text: t.Name)));
        page.Title("week.theme_edit").AddDialog(new FormDialog<WeekAnswer>("week.theme_edit", Path("theme"), Back, _w, w =>
        [
            new FormSelect("theme", "week.theme", Form, [.. choices], w.Theme?.Id.ToString("D") ?? ""),
            new FormControl("title", "week.week_title", Form, maxLength: WeekRules.MaxTitle, start: w.Title),
        ]));
    }
}

[Page("/week/{date}/template", "kita.write", MaxBody = 4096)]
public sealed class WeekTemplatePage(SaveTemplate save) : WeekDialogPage
{
    public override ValueTask Load(PageContext c)
    {
        Named(c);
        return ValueTask.CompletedTask;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        if (!Named(c)) return PageResult.From(Error.NotFound());
        var result = await c.Run(save, new TemplateInput(form.Get("name"), Monday));
        return result.Ok ? WeekWords.Done(Back, "week.template_saved", result.Value) : WeekWords.Failed(result.Error!);
    }

    public override void Define(PageBody page) =>
        page.Title("week.save_template").AddDialog(new FormDialog<None>("week.save_template", Path("template"), Back, default, _ =>
            [new FormControl("name", "week.template_name", Form, maxLength: WeekRules.MaxName).Required()]));
}

[Page("/week/{date}/fill", "kita.write", MaxBody = 4096)]
public sealed class WeekFillPage(ReadWeek read, FillFromTemplate fill) : WeekDialogPage
{
    private WeekAnswer _w = default!;

    public override async ValueTask Load(PageContext c)
    {
        if (!Named(c)) return;
        var week = await c.Run(read, new WeekQuery(Monday));
        if (!week.Ok) { c.Fail(week.Error!); return; }
        _w = week.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        if (!Named(c)) return PageResult.From(Error.NotFound());
        if (!Guid.TryParse(form.Get("template"), out var template)) return PageResult.From(Error.NotFound());
        var result = await c.Run(fill, new FillInput(template, Monday, form.Get("add") is "1" or "on"));
        return result.Ok ? WeekWords.Done(Back, "week.filled", result.Value) : WeekWords.Failed(result.Error!);
    }

    public override void Define(PageBody page)
    {
        if (_w.Templates.Count == 0)
        {
            page.Title("week.fill").Back(Back).Layout("narrow stack");
            page.Add(new EmptyState(Ic.Bookmark, "week.no_templates", "week.no_templates_text"));
            return;
        }
        page.Title("week.fill").AddDialog(new FormDialog<WeekAnswer>("week.fill", Path("fill"), Back, _w, w =>
        {
            var fields = new List<IComponent> { new FormSelect("template", "week.template", Form, [.. w.Templates.Select(t => new Choice(t.Id.ToString("D"), "", Text: t.Name))]) };
            if (!w.Empty) fields.Add(new FormCheck("add", "week.add_to_filled", Form));
            return fields;
        }) { SubmitKey = "week.fill_do" });
    }
}

[Page("/week/{date}/copy", "kita.write", MaxBody = 4096)]
public sealed class WeekCopyPage(CopyWeek copy) : WeekDialogPage
{
    public override ValueTask Load(PageContext c)
    {
        Named(c);
        return ValueTask.CompletedTask;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        if (!Named(c)) return PageResult.From(Error.NotFound());
        if (WeekRules.Parse(form.Get("to")) is not { } to) return PageResult.From(Error.Invalid("invalid", "The date is not valid.") with { Fields = new Dictionary<string, string> { ["to"] = Validator.NotValid } });
        var result = await c.Run(copy, new CopyInput(to, Monday, form.Get("add") is "1" or "on"));
        return result.Ok ? WeekWords.Done(WeekWords.WeekHref(WeekRules.MondayOf(to)), "week.copied", result.Value) : WeekWords.Failed(result.Error!);
    }

    public override void Define(PageBody page) =>
        page.Title("week.copy").AddDialog(new FormDialog<None>("week.copy", Path("copy"), Back, default, _ =>
        [
            new FormControl("to", "week.copy_to", Form, ControlKind.Date, start: WeekRules.Text(Monday.AddDays(7))).Hint("week.copy_hint"),
            new FormCheck("add", "week.add_to_filled", Form),
        ]) { SubmitKey = "week.copy_do", SubmitIcon = Ic.Copy });
}

/// <summary>"Put into a week" from an entry: the week (this one or one of the next two), the day and the group; a dialog that is also a page.</summary>
[Page("/entries/{id:guid}/week", "kita.write", MaxBody = 4096)]
public sealed class EntryWeekPage(ShowEntry show, PlanItem plan, TimeProvider clock, Base.Service.Zones zones) : Page
{
    private static readonly string[] Weeks = ["week.this", "week.next_one", "week.after_next"];

    private EntryRow _e = default!;
    private DateOnly _today;

    public override async ValueTask Load(PageContext c)
    {
        _today = WeekRules.Today(clock.GetUtcNow(), zones.For(c.Caller));
        var result = await c.Run(show, c.RouteGuid("id") ?? Guid.Empty);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _e = result.Value.Entry;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var id = c.RouteGuid("id") ?? Guid.Empty;
        var day = int.TryParse(form.Get("day"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
        if (WeekRules.Parse(form.Get("week")) is not { } week) return PageResult.From(Error.NotFound());
        var result = await c.Run(plan, new PlanInput(day, form.Get("group"), week, id));
        return result.Ok ? WeekWords.Done("/entries/" + id.ToString("D"), "week.planned", result.Value) : WeekWords.Failed(result.Error!);
    }

    public override void Define(PageBody page)
    {
        var monday = WeekRules.MondayOf(_today);
        var weekend = _today.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        var weeks = Weeks.Select((key, i) => new Choice(WeekRules.Text(monday.AddDays(7 * i)), key)).ToArray();
        var day = weekend ? 1 : (int)_today.DayOfWeek;
        var back = "/entries/" + _e.Id.ToString("D");
        page.TitleOf(_e.Title).AddDialog(new FormDialog<EntryRow>("week.put", back + "/week", back, _e, e =>
        [
            new FormSelect("week", "week.which", Form, weeks, weeks[weekend ? 1 : 0].Value),
            new FormSelect("day", "week.day", Form, WeekWords.Days, WeekWords.Number(day)),
            new FormSelect("group", "week.group", Form, WeekWords.Slots, e.Kind == "offer" ? WeekRules.Offer : WeekRules.Circle),
        ]) { SubmitKey = "week.put_do", SubmitIcon = Ic.Calendar });
    }
}

/// <summary>The Undo of a toast of the week: takes back exactly that change, then leads back.</summary>
[Page("/week/{id:guid}/undo/{rev:int}", "kita.write", PostOnly = true, MaxBody = 4096)]
public sealed class WeekUndoPage(UndoWeek undo) : Page
{
    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override void Define(PageBody page) { }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var rev = int.TryParse(c.Route("rev"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : 0;
        var result = await c.Run(undo, new UndoInput(c.RouteGuid("id") ?? Guid.Empty, rev));
        return result.Ok ? PageResult.Redirect(Base.Service.RequestChecks.LocalOrNull(c.Query("next")) ?? "/week", "week.undone") : WeekWords.Failed(result.Error!);
    }
}
