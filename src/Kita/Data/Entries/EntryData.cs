using System.Globalization;
using Base.Core;

namespace Kita.Entries;

/// <summary>One entry of the collection as the list and the detail show it; the theme's name and colour come with it.</summary>
public sealed record EntryRow(Guid Id, string Kind, string Title, Guid? ThemeId, string? ThemeName, int? ThemeColour, int? AgeFrom, int? AgeTo, int? DurationMin, string GroupSize, string Place,
    string Goal, string Notes, bool Favourite, DateOnly? AiDraft, string[] Areas, DateTimeOffset ChangedAt, string? ThemeKey = null);

/// <summary>A line of the material list or of the steps.</summary>
public sealed record OfferPart(string Kind, int Position, string Title, string Text);

public sealed record EntryDetail(EntryRow Entry, IReadOnlyList<OfferPart> Parts);

/// <param name="Key">The text key of a built-in theme (<c>theme.&lt;key&gt;</c>), or null for a theme of the person's own, which shows its name.</param>
public sealed record ThemeRow(Guid Id, string Name, string? Season, int Colour, bool IsRitual, string? Key = null);

/// <summary>The fixed words of the app: the kinds, the education areas and the groups a person works with.</summary>
public static class KitaWords
{
    public static readonly string[] Kinds = ["offer", "song", "fingergame", "book"];
    public static readonly string[] Areas = ["sprache", "bewegung", "musik", "natur", "mathe", "kreativ", "soziales", "sinne"];
    public static readonly string[] Groups = ["krippe", "kindergarten", "both"];
    public static readonly string[] Bands = ["krippe", "kindergarten", "all"];
    public const string GroupKey = "kita.group";

    /// <summary>The age band a group setting preselects: both means all.</summary>
    public static string BandOf(string group) => group is "krippe" or "kindergarten" ? group : "all";

    /// <summary>The default ages of a new offer for a group: krippe 1 to 3, kindergarten 3 to 6, both none.</summary>
    public static (int?, int?) DefaultAges(string group) => group switch { "krippe" => (1, 3), "kindergarten" => (3, 6), _ => (null, null) };

    /// <summary>The text between percent signs for an ilike, with the signs of the pattern itself taken literally; null for an empty search.</summary>
    public static string? SearchPattern(string? search) =>
        string.IsNullOrWhiteSpace(search) ? null : "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}

/// <summary>What the form of an offer posts, as text; the service checks and parses it once (<see cref="OfferInput.Clean"/>).</summary>
public sealed record OfferInput(string Title, string? Theme, string? AgeFrom, string? AgeTo, string? Duration, string GroupSize, string Place, string Goal, string Notes, IReadOnlyList<string> Areas, string Material, string Steps);

public sealed record CleanOffer(string Title, Guid? Theme, int? AgeFrom, int? AgeTo, int? Duration, string GroupSize, string Place, string Goal, string Notes, string[] Areas, IReadOnlyList<(string Title, string Text)> Material, IReadOnlyList<(string Title, string Text)> Steps);

public static class OfferChecks
{
    /// <summary>Checks every field and shows every wrong one at once (FORM-02). Steps are lines; "Title: text" splits at the first colon and space.</summary>
    public static (CleanOffer Offer, Validator Check) Clean(OfferInput i)
    {
        var v = new Validator();
        var title = v.Text("title", i.Title, 200);
        Guid? theme = null;
        if (!string.IsNullOrWhiteSpace(i.Theme)) { if (Guid.TryParse(i.Theme, out var g)) theme = g; else v.Fail("theme", Validator.NotValid); }
        var from = Number(v, "age_from", i.AgeFrom, 0, 18);
        var to = Number(v, "age_to", i.AgeTo, 0, 18);
        if (from is { } f && to is { } t && t < f) v.Fail("age_to", Validator.OutOfRange);
        var duration = Number(v, "duration", i.Duration, 1, 480);
        var group = v.OptionalText("group_size", i.GroupSize, 20);
        var place = v.OptionalText("place", i.Place, 100);
        var goal = v.OptionalText("goal", i.Goal, 1000, multiline: true);
        var notes = v.OptionalText("notes", i.Notes, 4000, multiline: true);
        var areas = i.Areas.Distinct().ToArray();
        if (areas.Any(a => !KitaWords.Areas.Contains(a))) v.Fail("areas", Validator.NotValid);
        var material = Lines(v, "material", i.Material, 50, 200);
        var steps = Lines(v, "steps", i.Steps, 30, 1000);
        return (new CleanOffer(title, theme, from, to, duration, group, place, goal, notes, areas, material, steps), v);
    }

    private static int? Number(Validator v, string field, string? text, int min, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n)) { v.Fail(field, Validator.NotValid); return null; }
        if (n < min || n > max) { v.Fail(field, Validator.OutOfRange); return null; }
        return n;
    }

    private static List<(string, string)> Lines(Validator v, string field, string? text, int maxLines, int maxLength)
    {
        var all = (text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        if (all.Count > maxLines || all.Any(l => l.Length > maxLength)) { v.Fail(field, Validator.TooLong); return []; }
        return all.Select(l => { var at = l.IndexOf(": ", StringComparison.Ordinal); return at > 0 ? (l[..at], l[(at + 2)..].Trim()) : (l, ""); }).ToList();
    }

    /// <summary>The line of a part for the edit form, the way <see cref="Lines"/> reads it back.</summary>
    public static string Line(OfferPart p) => p.Text.Length > 0 ? p.Title + ": " + p.Text : p.Title;
}
