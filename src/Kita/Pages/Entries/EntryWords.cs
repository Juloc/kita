using System.Globalization;
using Base.Ui;

namespace Kita.Entries;

/// <summary>Small writers shared by the pages of the collection: the words of an entry and its theme, and the tiles.</summary>
internal static class EntryWords
{
    public static string Kind(string kind) => "kind." + kind;

    public static string KindIcon(string kind) => kind switch { "song" => Ic.Music, "fingergame" => Ic.Activity, "book" => Ic.Book, _ => Ic.Spark };

    /// <summary>The entry's theme: the word of the language for a built-in theme, the name for an own one.</summary>
    public static void Theme(ref Html h, EntryRow e)
    {
        if (e.ThemeKey is { } key) h.T("theme." + key);
        else h.Text(e.ThemeName ?? "");
    }

    /// <summary>"3–6", "ab 3", "bis 6", or empty.</summary>
    public static string Ages(int? from, int? to) => (from, to) switch
    {
        ({ } f, { } t) when f == t => f.ToString(CultureInfo.InvariantCulture),
        ({ } f, { } t) => f.ToString(CultureInfo.InvariantCulture) + "–" + t.ToString(CultureInfo.InvariantCulture),
        ({ } f, null) => f.ToString(CultureInfo.InvariantCulture) + "+",
        (null, { } t) => "–" + t.ToString(CultureInfo.InvariantCulture),
        _ => "",
    };
}

/// <summary>The themes as plain tiles, each with how many entries it holds. A tile leads to the list of the theme; <paramref name="band"/> is the age group of the person's setting, put into the address so it can be taken off there.</summary>
internal sealed class ThemeTiles(IReadOnlyList<ThemeRow> themes, string? band) : IComponent
{
    public void Write(ref Html h)
    {
        var cards = new MediaCard[themes.Count];
        for (var i = 0; i < cards.Length; i++)
        {
            var t = themes[i];
            var count = t.Count.ToString(CultureInfo.InvariantCulture) + " " + h.Plain(t.Count == 1 ? "sammlung.one" : "sammlung.many");
            cards[i] = new MediaCard(t.Key is { } key ? h.Plain("theme." + key) : t.Name, "/?theme=" + t.Id.ToString("D") + (band is null ? "" : "&band=" + band))
            { Shape = MediaShape.Notebook, KindIcon = t.IsRitual ? Ic.Sun : Ic.Folder, Kind = count };
        }
        new MediaRow(cards) { Wrap = true, TitleKey = "sammlung.themes" }.Write(ref h);
    }
}

/// <summary>Entries as plain tiles: title, kind, ages and theme, and the heart for a person who may write.</summary>
internal sealed class EntryTiles(IReadOnlyList<EntryRow> entries, bool canWrite, string here) : IComponent
{
    public string? TitleKey { get; init; }
    public string? AllHref { get; init; }

    public void Write(ref Html h)
    {
        var cards = new MediaCard[entries.Count];
        for (var i = 0; i < cards.Length; i++)
        {
            var e = entries[i];
            var ages = EntryWords.Ages(e.AgeFrom, e.AgeTo);
            var id = e.Id.ToString("D");
            cards[i] = new MediaCard(e.Title, "/entries/" + id)
            {
                Shape = MediaShape.Notebook, KindIcon = EntryWords.KindIcon(e.Kind), Kind = h.Plain(EntryWords.Kind(e.Kind)),
                Year = ages.Length > 0 ? ages + " " + h.Plain("unit.years") : null,
                Genre = e.ThemeKey is { } key ? h.Plain("theme." + key) : e.ThemeName,
                Heart = canWrite ? new MediaHeart("/entries/" + id + "/favourite", e.Favourite, ("next", here)) : null,
            };
        }
        new MediaRow(cards) { Wrap = true, TitleKey = TitleKey, AllHref = AllHref, AllKey = "sammlung.all" }.Write(ref h);
    }
}
