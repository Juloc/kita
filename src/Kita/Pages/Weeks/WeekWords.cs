using Base.Ui;
using Kita.Entries;

namespace Kita.Weeks;

/// <summary>What the pages of the week share: addresses, the words of a date and the lines of a day.</summary>
internal static class WeekWords
{
    public static string WeekHref(DateOnly monday) => "/week?w=" + WeekRules.Text(monday);

    public static string DayHref(DateOnly monday, int day) => "/week/" + WeekRules.Text(monday) + "/" + day.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static string SlotKey(string slot) => "week.group." + slot;

    public static readonly Choice[] Slots = [new(WeekRules.Circle, "week.group.circle"), new(WeekRules.Offer, "week.group.offer")];

    public static readonly Choice[] Days = [.. Enumerable.Range(1, WeekRules.Days).Select(d => new Choice(d.ToString(System.Globalization.CultureInfo.InvariantCulture), "day.wd." + d))];

    /// <summary>"Monday, 21 December" in the language of the person.</summary>
    public static void Date(ref Html h, DateOnly day) =>
        h.T("day.format", ("weekday", h.Plain("day.wd." + (int)day.DayOfWeek)), ("day", day.Day.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("month", h.Plain("day.mon." + day.Month)));

    public static string Number(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static string Icon(WeekItem item) => item.Kind is { } kind ? EntryWords.KindIcon(kind) : Ic.Edit;

    /// <summary>The second line of a line of a day: its group (when asked), its kind, and whether its entry is in the bin.</summary>
    public sealed class Sub(WeekItem item, bool group) : IComponent
    {
        public void Write(ref Html h)
        {
            // an offer among the offers says it once
            var said = group && item.Group == WeekRules.Offer && item.Kind == "offer";
            if (group) h.T(SlotKey(item.Group));
            if (!said)
            {
                if (group) h.Text(" · ");
                h.T(item.Kind is { } kind ? EntryWords.Kind(kind) : "week.free");
            }
            if (item.InBin) { h.Text(" · "); h.T("week.in_bin"); }
        }
    }

    /// <summary>The title of a line, as a link to its entry while that is in the collection.</summary>
    public sealed class Title(WeekItem item, bool link) : IComponent
    {
        public void Write(ref Html h)
        {
            if (!link || item.Entry is not { } entry || item.InBin) { h.Text(item.Title); return; }
            h.Open(Tag.A); h.SetUrl(Attr.Href, "/entries/", entry); h.Text(item.Title); h.Close(Tag.A);
        }
    }

    /// <summary>The name of a theme of a week: the word of the language for a built-in one.</summary>
    public sealed class ThemeName(WeekTheme? theme) : IComponent
    {
        public void Write(ref Html h)
        {
            if (theme is null) h.T("week.no_theme");
            else if (theme.Builtin is { } key) h.T("theme." + key);
            else h.Text(theme.Name);
        }
    }

    /// <summary>After a write of a page: back to <paramref name="next"/> with a toast that can take exactly this change back.</summary>
    public static PageResult Done(string next, string hintKey, WeekDone done) =>
        PageResult.Redirect(next, hintKey, action: new HintAction($"/week/{done.Id:D}/undo/{Number(done.Rev)}?next={Uri.EscapeDataString(next)}", "common.undo", Post: true));

    /// <summary>A failed post: wrong fields stand at their fields, anything else on top of the form; what is not there is not found.</summary>
    public static PageResult Failed(Base.Core.Error error) =>
        error.Fields is { Count: > 0 } || error.Kind == Base.Core.ErrorKind.NotFound ? PageResult.From(error) : PageResult.Again(error);
}
