using System.Globalization;
using Base.Core;
using Base.Ui;
using Kita.Entries;

namespace Kita.Weeks;

/// <summary>
/// One day of a week: the morning circle in its order, the offers, a free text and the collection to add from, narrowed by a search and filters in the address. Every step is a post of this page, so it works without script.
/// </summary>
[Page("/week/{date}/{day:int}", "kita.read")]
// one trip more than usual: the week, the collection to add from and the themes of its filter are three reads
[Budget(Trips = 4)]
public sealed class WeekDayPage(ReadWeek read, ListEntries list, ReadThemes themes, PlanItem plan, MoveItem move, RemoveItem remove) : Page
{
    private const int Offered = 8;

    private WeekAnswer _w = default!;
    private DayPlan _day = default!;
    private IReadOnlyList<EntryRow> _found = [];
    private IReadOnlyList<ThemeRow> _themes = [];
    private DateOnly _monday;
    private string _here = "/week", _query = "", _theme = "";
    private string[] _kinds = [];
    private bool _canWrite;

    public override async ValueTask Load(PageContext c)
    {
        _canWrite = c.Allows("kita.write");
        _here = c.Here;
        if (WeekRules.Parse(c.Route("date")) is not { } date || !int.TryParse(c.Route("day"), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number is < 1 or > WeekRules.Days) { c.Fail(Error.NotFound()); return; }
        _monday = WeekRules.MondayOf(date);
        var week = await c.Run(read, new WeekQuery(_monday));
        if (!week.Ok) { c.Fail(week.Error!); return; }
        _w = week.Value;
        _day = _w.Days[number - 1];
        if (!_canWrite) return;
        _query = (c.Query("q") ?? "").Trim();
        if (_query.Length > KitaWords.MaxSearch) _query = _query[..KitaWords.MaxSearch];
        _kinds = [.. c.QueryAll("kind").Where(k => KitaWords.Kinds.Contains(k)).Distinct()];
        var theme = c.QueryGuid("theme");
        _theme = theme?.ToString("D") ?? "";
        var found = await c.Run(list, new EntryFilter(theme is { } t ? [t] : null, _kinds, Search: _query, Limit: Offered));
        if (!found.Ok) { c.Fail(found.Error!); return; }
        _found = found.Value.Items;
        var all = await c.Run(themes, default);
        if (!all.Ok) { c.Fail(all.Error!); return; }
        _themes = all.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        if (WeekRules.Parse(c.Route("date")) is not { } date || !int.TryParse(c.Route("day"), NumberStyles.None, CultureInfo.InvariantCulture, out var day)) return PageResult.From(Error.NotFound());
        var monday = WeekRules.MondayOf(date);
        var item = Guid.TryParse(form.Get("item"), out var g) ? g : Guid.Empty;
        switch (form.Get("do"))
        {
            case "plan":
            case "text":
                Guid? entry = Guid.TryParse(form.Get("entry"), out var e) ? e : null;
                var planned = await c.Run(plan, new PlanInput(day, form.Get("group"), monday, form.Get("do") == "plan" ? entry ?? Guid.Empty : null, form.Get("do") == "text" ? form.Get("text") : null));
                return planned.Ok ? WeekWords.Done(c.Here, "week.planned", planned.Value) : WeekWords.Failed(planned.Error!);
            case "move":
                var position = int.TryParse(form.Get("position"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var p) ? Math.Max(1, p) : 1;
                var moved = await c.Run(move, new MoveInput(item, Position: position));
                return moved.Ok ? PageResult.Redirect(c.Here) : WeekWords.Failed(moved.Error!);
            case "remove":
                var gone = await c.Run(remove, new RemoveInput(item));
                return gone.Ok ? WeekWords.Done(c.Here, "week.removed", gone.Value) : WeekWords.Failed(gone.Error!);
            default:
                return PageResult.From(Error.NotFound());
        }
    }

    private IComponent Line(WeekItem x, bool ordered)
    {
        var end = new List<IComponent>();
        if (_canWrite)
        {
            var id = x.Id.ToString("D");
            if (ordered)
            {
                end.Add(new PostButton(_here, "week.up") { IconName = Ic.Up, IconOnly = true, Fields = [("do", "move"), ("item", id), ("position", WeekWords.Number(x.Position - 1))] });
                end.Add(new PostButton(_here, "week.down") { IconName = Ic.Down, IconOnly = true, Fields = [("do", "move"), ("item", id), ("position", WeekWords.Number(x.Position + 1))] });
            }
            end.Add(new PostButton(_here, "week.remove") { IconName = Ic.X, IconOnly = true, Fields = [("do", "remove"), ("item", id)] });
        }
        // under the title, side by side: three buttons at the row's end would leave a phone no room for the words
        return new ListRow(new Lead(WeekWords.Icon(x)), new WeekWords.Title(x, link: true), new WeekWords.Sub(x, group: false))
        { Extra = end.Count > 0 ? [new El(Tag.Div, [.. end]).Class("cluster")] : null };
    }

    private IComponent Group(string titleKey, IReadOnlyList<WeekItem> lines, bool ordered) =>
        new Card(titleKey, lines.Count == 0
            ? new RowList(new ListRow(null, new T("week.group_empty"), null))
            : new RowList(lines.Select(x => Line(x, ordered))));

    private sealed class FoundSub(EntryRow e) : IComponent
    {
        public void Write(ref Html h)
        {
            h.T(EntryWords.Kind(e.Kind));
            if (e.ThemeName is not null) { h.Text(" · "); EntryWords.Theme(ref h, e); }
        }
    }

    private IComponent Found(EntryRow e)
    {
        PostButton Add(string slot) => new(_here, WeekWords.SlotKey(slot) + ".add") { Fields = [("do", "plan"), ("entry", e.Id.ToString("D")), ("group", slot)], IconName = Ic.Plus };
        return new ListRow(new Lead(EntryWords.KindIcon(e.Kind)), new Text(e.Title), new FoundSub(e), Add(WeekRules.Circle), Add(WeekRules.Offer));
    }

    private FilterBar Filters(string path)
    {
        var choices = new List<Choice> { new("", "week.any_theme") };
        choices.AddRange(_themes.Select(t => t.Key is { } key ? new Choice(t.Id.ToString("D"), "theme." + key) : new Choice(t.Id.ToString("D"), "", Text: t.Name)));
        return new FilterBar("week.add_from", path,
        [
            FilterItem.Multi("kind", "sammlung.kind", [.. KitaWords.Kinds.Select(k => new CheckRow(k, EntryWords.Kind(k), _kinds.Contains(k)))]),
            FilterItem.Select("theme", "sammlung.theme", [.. choices], _theme),
        ]) { SearchValue = _query, SearchPlaceholderKey = "sammlung.search" };
    }

    private sealed class Strip(WeekAnswer w, int chosen) : IComponent
    {
        public void Write(ref Html h) => new WeekStrip("week.title",
            [.. w.Days.Select(d => new StripDay(new DayHead(d.Day, d.Date.Day, d.Date == w.Today), d.Circle.Count + d.Offers.Count, d.Day == chosen, WeekWords.DayHref(w.Monday, d.Day)))]).Write(ref h);
    }

    public override void Define(PageBody page)
    {
        page.Title("day.wd." + _day.Day).Back(WeekWords.WeekHref(_monday));
        page.Add(new Strip(_w, _day.Day));
        IComponent circle = Group("week.group.circle", _day.Circle, ordered: true), offers = Group("week.group.offer", _day.Offers, ordered: false);
        if (!_canWrite)
        {
            page.Add(circle);
            page.Add(offers);
            return;
        }
        var path = WeekWords.DayHref(_monday, _day.Day);
        var text = new Card("week.free_add", new Form(_here,
            new HiddenField("do", "text"),
            new FormControl("text", "week.free", Form, maxLength: WeekRules.MaxText).Hint("week.free_hint"),
            new FormSelect("group", "week.group", Form, WeekWords.Slots, WeekRules.Circle),
            new Button("week.add", ButtonKind.Outline) { IconName = Ic.Plus }));
        var found = new Card("week.add_from", Filters(path), _found.Count == 0
            ? new RowList(new ListRow(null, new T("sammlung.none.title"), null))
            : new RowList(_found.Select(Found)));
        page.Add(new MainSide([circle, offers], [found, text]));
    }
}
