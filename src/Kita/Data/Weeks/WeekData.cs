namespace Kita.Weeks;

/// <summary>The days, groups and limits of a week, and its dates. A week is named by its Monday.</summary>
public static class WeekRules
{
    public const string Circle = "circle", Offer = "offer";
    public static readonly string[] Slots = [Circle, Offer];

    public const int Days = 5;
    /// <summary>The most lines of one day in the morning circle and among the offers.</summary>
    public const int MaxCircle = 10, MaxOffers = 6;
    public const int MaxText = 100, MaxTitle = 100, MaxName = 60, MaxTemplates = 50;

    public static int Limit(string slot) => slot == Circle ? MaxCircle : MaxOffers;

    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>The date the person has at this moment: the zone decides, summer time included.</summary>
    public static DateOnly Today(DateTimeOffset now, TimeZoneInfo zone) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);

    public static bool InRange(DateOnly day) => day.Year is >= 2000 and <= 2100;

    /// <summary>A date of an address or a form (<c>yyyy-MM-dd</c>) within the years a week can have, else null.</summary>
    public static DateOnly? Parse(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) && InRange(d) ? d : null;

    public static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// One line of a day. <paramref name="Entry"/> is null for a free text and for an entry that was deleted for good (its title stays as text).
/// <paramref name="InBin"/>: the entry is in the bin, the line stays readable. <paramref name="Position"/> counts from 1 within its day and group.
/// </summary>
public sealed record WeekItem(Guid Id, int Day, string Group, int Position, Guid? Entry, string? Kind, string Title, bool InBin);

/// <summary>A theme of a week. <paramref name="Builtin"/> is the text key of a built-in theme, null for an own one.</summary>
public sealed record WeekTheme(Guid Id, string Name, string? Builtin);

public sealed record DayPlan(int Day, DateOnly Date, IReadOnlyList<WeekItem> Circle, IReadOnlyList<WeekItem> Offers);

public sealed record TemplateRef(Guid Id, string Name);

/// <summary>A week of the person (an id of null: nothing was ever stored for it, so it is empty), with today's date of the person and their templates.</summary>
public sealed record WeekAnswer(Guid? Id, DateOnly Monday, DateOnly Today, string Title, WeekTheme? Theme, IReadOnlyList<DayPlan> Days, IReadOnlyList<TemplateRef> Templates)
{
    public bool Empty => Days.All(d => d.Circle.Count == 0 && d.Offers.Count == 0);
}
