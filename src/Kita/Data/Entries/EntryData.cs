namespace Kita.Entries;

/// <summary>One entry of the collection as the list and the detail show it; the theme's name and colour come with it.</summary>
public sealed record EntryRow(Guid Id, string Kind, string Title, Guid? ThemeId, string? ThemeName, int? ThemeColour, int? AgeFrom, int? AgeTo, int? DurationMin, string GroupSize, string Place,
    string Goal, string Notes, bool Favourite, DateOnly? AiDraft, string[] Areas, DateTimeOffset ChangedAt, string? ThemeKey = null);

/// <summary>A line of the material list or of the steps; <paramref name="Ready"/> is the tick of a material.</summary>
public sealed record OfferPart(string Kind, int Position, string Title, string Text, bool Ready = false);

/// <summary>A song as it is stored: the key and capo (each may be missing) and the ChordPro text of its sections.</summary>
public sealed record SongPart(string Key, int? Capo, string Chordpro);

/// <summary>A line of a finger game: what is said and what is done.</summary>
public sealed record FingerLine(string Text, string Movement);

/// <summary>An entry with the parts of its kind; the parts of another kind are empty.</summary>
public sealed record EntryDetail(EntryRow Entry, IReadOnlyList<OfferPart> Parts, SongPart? Song, string Form, IReadOnlyList<FingerLine> Lines, string Author);

/// <param name="Key">The text key of a built-in theme (<c>theme.&lt;key&gt;</c>), or null for a theme of the person's own, which shows its name.</param>
public sealed record ThemeRow(Guid Id, string Name, string? Season, int Colour, bool IsRitual, string? Key = null, int[]? Months = null, int Count = 0);

/// <summary>The fixed words of the app: the kinds, the education areas and the groups a person works with.</summary>
public static class KitaWords
{
    public static readonly string[] Kinds = ["offer", "song", "fingergame", "book"];
    public static readonly string[] Areas = ["sprache", "bewegung", "musik", "natur", "mathe", "kreativ", "soziales", "sinne"];
    public static readonly string[] Groups = ["krippe", "kindergarten", "both"];
    public static readonly string[] Bands = ["krippe", "kindergarten"];
    public static readonly string[] Forms = ["finger", "knee", "movement"];
    public static readonly string[] Seasons = ["spring", "summer", "autumn", "winter"];
    public static readonly string[] Sorts = ["changed", "title", "kind", "theme", "age"];
    public const string GroupKey = "kita.group";

    /// <summary>The default ages of a new entry for a group: krippe 1 to 3, kindergarten 3 to 6, both none.</summary>
    public static (int?, int?) DefaultAges(string group) => group switch { "krippe" => (1, 3), "kindergarten" => (3, 6), _ => (null, null) };

    /// <summary>The longest search the server takes.</summary>
    public const int MaxSearch = 100;

    /// <summary>The text between percent signs for an ilike, with the signs of the pattern itself taken literally; null for an empty search.</summary>
    public static string? SearchPattern(string? search) =>
        string.IsNullOrWhiteSpace(search) ? null : "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
