using System.Globalization;
using Base.Service;
using Base.Ui;
using Kita.Entries;
using Kita.Weeks;

namespace Kita.Year;

/// <summary>
/// The year from September to August: one card for each month with its themes, then the rituals that belong to the whole year. The current month is marked and takes the focus, so a phone shows it first without a script.
/// Nested grids of the base give four columns from 900 px and one column on a phone.
/// </summary>
[Page("/jahr", "kita.read")]
public sealed class JahrPage(ReadThemesCounted read, TimeProvider clock, Zones zones) : Page
{
    /// <summary>The month the year of a kindergarten starts with.</summary>
    public const int StartMonth = 9;

    private List<ThemeRow> _themes = [];
    private int _month;
    private bool _canWrite;

    public override async ValueTask Load(PageContext c)
    {
        _canWrite = c.Allows("kita.write");
        _month = WeekRules.Today(clock.GetUtcNow(), zones.For(c.Caller)).Month;
        var result = await c.Run(read, default);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _themes = result.Value;
    }

    public override void Define(PageBody page)
    {
        page.Title("nav.jahr");
        var months = Enumerable.Range(0, 12).Select(i => (StartMonth - 1 + i) % 12 + 1).Select(Month).ToArray();
        // six pairs in two columns, each pair two columns: four across on a wide screen, in reading order, one under the other on a phone
        page.Add(new WidgetGrid([.. months.Chunk(2).Select(pair => (1, (IComponent)new WidgetGrid((1, pair[0]), (1, pair[1]))))]));
        var whole = _themes.Where(t => t.IsRitual && !HasMonths(t)).ToList();
        if (whole.Count > 0) page.Add(new Card("year.whole", Rows(whole)));
        var open = _themes.Where(t => !t.IsRitual && !HasMonths(t)).ToList();
        if (open.Count > 0) page.Add(new Card("year.no_month", Rows(open)));
        if (_canWrite)
            page.Add(new ActionBar(null, null, new LinkButton("/jahr/themen", "year.manage", ButtonKind.Outline) { IconName = Ic.Sliders },
                new LinkButton("/jahr/themen/new", "theme.new", ButtonKind.Primary) { IconName = Ic.Plus }) { Pill = true });
    }
    }

    private static bool HasMonths(ThemeRow t) => t.Months is { Length: > 0 };

    private IComponent Month(int month)
    {
        var themes = _themes.Where(t => t.Months?.Contains(month) == true).ToList();
        var card = new Card("day.mon." + month.ToString(CultureInfo.InvariantCulture), themes.Count > 0 ? Rows(themes) : new Muted(new T("year.none")))
        { Action = month == _month ? Badge.Info("year.now") : null };
        // the current month takes the focus when the page opens: the browser scrolls it into view, without a script
        return month == _month ? new El(Tag.Div, card).Set(Attr.Tabindex, "-1").Set(Attr.AriaCurrent, "date").Flag(Attr.Autofocus) : card;
    }

    private static RowList Rows(List<ThemeRow> themes) =>
        new(themes.Select(t => (IComponent)new ListRow(null, new ThemeTag(t), null, new Text(t.Count.ToString(CultureInfo.InvariantCulture))) { Href = "/?theme=" + t.Id.ToString("D") }));
}
