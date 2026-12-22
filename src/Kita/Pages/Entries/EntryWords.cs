using System.Globalization;
using Base.Ui;

namespace Kita.Entries;

/// <summary>Small writers shared by the pages of the collection: the ages, the card of an entry, the colour class of a theme.</summary>
internal static class EntryWords
{
    public static string Kind(string kind) => "kind." + kind;

    public static string ColourClass(int? colour) => colour is { } c ? "cat-" + c.ToString(CultureInfo.InvariantCulture) + " cat-soft" : "";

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

/// <summary>The card of one entry in the collection: its title, kind and theme, the ages and the time; the whole card is a link to the entry's page.</summary>
internal sealed class EntryCard(EntryRow e) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.A); h.Class("card"u8); h.Class("entry-card"u8); h.SetUrl(Attr.Href, "/entries/", e.Id);
        h.Open(Tag.H3); h.Class("entry-title"u8); h.Text(e.Title); h.Close(Tag.H3);
        h.Open(Tag.P); h.Class("muted"u8); h.T(EntryWords.Kind(e.Kind));
        if (e.Favourite) { h.Text(" "); Icon.Write(ref h, Ic.Star); }
        h.Close(Tag.P);
        h.Open(Tag.Div); h.Class("cluster"u8);
        if (e.ThemeName is not null) { h.Open(Tag.Span); h.Class("chip"u8); h.Class(EntryWords.ColourClass(e.ThemeColour)); EntryWords.Theme(ref h, e); h.Close(Tag.Span); }
        var ages = EntryWords.Ages(e.AgeFrom, e.AgeTo);
        if (ages.Length > 0) { h.Open(Tag.Span); h.Class("muted"u8); h.Text(ages); h.Text(" "); h.T("unit.years"); h.Close(Tag.Span); }
        if (e.DurationMin is { } d) { h.Open(Tag.Span); h.Class("muted"u8); h.Text(d.ToString(CultureInfo.InvariantCulture)); h.Text(" "); h.T("unit.min"); h.Close(Tag.Span); }
        h.Close(Tag.Div);
        h.Close(Tag.A);
    }
}
