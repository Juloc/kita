using Base.Ui;

namespace Kita.Weeks;

/// <summary>A week: back and forward, its theme and the five days as lists. A GET writes nothing; a week without lines is an empty week.</summary>
[Page("/week", "kita.read")]
public sealed class WeekPage(ReadWeek read) : Page
{
    private WeekAnswer _w = default!;
    private bool _canWrite;

    public override async ValueTask Load(PageContext c)
    {
        _canWrite = c.Allows("kita.write");
        var result = await c.Run(read, new WeekQuery(WeekRules.Parse(c.Query("w"))));
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _w = result.Value;
    }

    // the dates of the week between the two arrows, and the way back to this week when another one is shown
    private sealed class Head(WeekAnswer w) : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Div); h.Class("cluster"u8);
            new LinkButton(WeekWords.WeekHref(w.Monday.AddDays(-7)), "week.previous", ButtonKind.Quiet) { IconName = Ic.Left, IconOnly = true }.Write(ref h);
            h.Open(Tag.B);
            var (from, to) = (w.Monday, w.Monday.AddDays(WeekRules.Days - 1));
            h.T("week.range", ("d1", WeekWords.Number(from.Day)), ("m1", h.Plain("day.mon." + from.Month)), ("d2", WeekWords.Number(to.Day)), ("m2", h.Plain("day.mon." + to.Month)), ("y", WeekWords.Number(to.Year)));
            h.Close(Tag.B);
            new LinkButton(WeekWords.WeekHref(w.Monday.AddDays(7)), "week.next", ButtonKind.Quiet) { IconName = Ic.Right, IconOnly = true }.Write(ref h);
            if (w.Monday != WeekRules.MondayOf(w.Today)) new LinkButton("/week", "week.current", ButtonKind.Quiet) { IconName = Ic.Calendar }.Write(ref h);
            h.Close(Tag.Div);
        }
    }

    private sealed class DayTitle(DayPlan day, string href, bool today) : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.A); h.Set(Attr.Href, href); WeekWords.Date(ref h, day.Date); h.Close(Tag.A);
            if (today) { h.Gap(); Badge.Neutral("day.today").Write(ref h); }
        }
    }

    public override void Define(PageBody page)
    {
        page.Title("week.title");
        page.Add(new Head(_w));
        var theme = new ListRow(new Lead(Ic.Spark), new WeekWords.ThemeName(_w.Theme), _w.Title.Length > 0 ? new Text(_w.Title) : null)
        { Href = _canWrite ? "/week/" + WeekRules.Text(_w.Monday) + "/theme" : null };
        page.Add(new Card("week.theme", new RowList(theme)));

        var days = new IComponent[_w.Days.Count];
        for (var i = 0; i < days.Length; i++)
        {
            var d = _w.Days[i];
            var href = WeekWords.DayHref(_w.Monday, d.Day);
            var rows = d.Circle.Concat(d.Offers)
                .Select(x => (IComponent)new ListRow(new Lead(WeekWords.Icon(x)), new WeekWords.Title(x, link: false), new WeekWords.Sub(x, group: true)) { Href = x.Entry is { } e && !x.InBin ? "/entries/" + e.ToString("D") : null })
                .ToList();
            if (_canWrite) rows.Add(new AddRow(href, "week.add"));
            else if (rows.Count == 0) rows.Add(new ListRow(null, new T("week.day_empty"), null));
            days[i] = new Card(null, new BlockTitle(new DayTitle(d, href, d.Date == _w.Today)), new RowList(rows));
        }
        page.Add(new El(Tag.Div, days).Class("columns"));

        if (!_canWrite) return;
        var week = "/week/" + WeekRules.Text(_w.Monday);
        var weekday = (int)_w.Today.DayOfWeek;
        var day = WeekRules.MondayOf(_w.Today) == _w.Monday && weekday is >= 1 and <= WeekRules.Days ? weekday : 1;
        page.Add(new ActionBar(null, null,
            new LinkButton(WeekWords.DayHref(_w.Monday, day), "week.plan_day", ButtonKind.Primary) { IconName = Ic.Plus },
            new LinkButton(week + "/theme", "week.theme_edit", ButtonKind.Outline) { IconName = Ic.Spark, Dialog = true },
            new LinkButton(week + "/fill", "week.fill", ButtonKind.Outline) { IconName = Ic.Download, Dialog = true },
            new LinkButton(week + "/template", "week.save_template", ButtonKind.Outline) { IconName = Ic.Bookmark, Dialog = true },
            new LinkButton(week + "/copy", "week.copy", ButtonKind.Outline) { IconName = Ic.Copy, Dialog = true }) { Pill = true });
    }
}
