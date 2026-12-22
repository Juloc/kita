using Base.Ui;
using Kita.Entries;

namespace Kita.Year;

/// <summary>The name of a theme in its colour: the word of the language for a built-in theme, the name for an own one.</summary>
internal sealed class ThemeTag(ThemeRow theme) : IComponent
{
    public void Write(ref Html h) => Badge.OfCategory(Name(ref h, theme), theme.Colour).Write(ref h);

    public static string Name(ref Html h, ThemeRow t) => t.Key is { } key ? h.Plain("theme." + key) : t.Name;
}
