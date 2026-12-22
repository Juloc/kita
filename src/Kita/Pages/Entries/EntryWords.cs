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

/// <summary>Entries as tiles: the kind as icon and word, title, theme and age; a favourite has a heart. A tile leads to its entry.</summary>
internal sealed class EntryTiles(IReadOnlyList<EntryRow> entries) : IComponent
{
    private sealed class Sub(EntryRow e) : IComponent
    {
        public void Write(ref Html h)
        {
            h.T(EntryWords.Kind(e.Kind));
            if (e.ThemeName is not null) { h.Text(" · "); EntryWords.Theme(ref h, e); }
            var ages = EntryWords.Ages(e.AgeFrom, e.AgeTo);
            if (ages.Length > 0) { h.Text(" · " + ages + " "); h.T("unit.years"); }
        }
    }

    private sealed class Heart : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Span); h.Set(Attr.Role, "img"); h.AttrT(Attr.AriaLabel, "entry.is_favourite");
            new Icon("heart") { Filled = true }.Write(ref h);
            h.Close(Tag.Span);
        }
    }

    public void Write(ref Html h) =>
        new RowList(entries.Select(e => (IComponent)new ListRow(new Lead(EntryWords.KindIcon(e.Kind)), new Text(e.Title), new Sub(e), e.Favourite ? [new Heart()] : [])
        { Href = "/entries/" + e.Id.ToString("D") }))
        { Variant = ListVariant.Tiles }.Write(ref h);
}
