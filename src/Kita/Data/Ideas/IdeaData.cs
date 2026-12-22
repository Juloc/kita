using Kita.Entries;

namespace Kita.Ideas;

/// <summary>What the person asks ideas for: the kind, the age group, a theme of theirs (or none), their own words and the language of the page.</summary>
public sealed record IdeaRequest(string Kind, string Band, Guid? Theme, string Words, string Language);

/// <summary>What goes with a request from the person's own data: the theme's name and the titles of their newest entries of that theme (at most ten).</summary>
public sealed record IdeaContext(IReadOnlyList<ThemeRow> Themes, ThemeRow? Theme, IReadOnlyList<string> Titles, string Group);

/// <summary>A draft of the AI. It is never stored: <see cref="Entry"/> fills the new-entry form, and only the person's save stores it.</summary>
public sealed record Idea(string Kind, string Title, string Summary, int Duration, EntryInput Entry);

public static class IdeaRules
{
    public const int Drafts = 3, MaxWords = 300, MaxSummary = 200, MaxVerses = 10, MaxSongLines = 100, MaxTitles = 10;

    /// <summary>What can be asked for; the first three are offers in the collection.</summary>
    public static readonly string[] Kinds = ["offer", "movement", "creative", "song", "fingergame"];

    /// <summary>The kind of the entry a draft of this kind becomes.</summary>
    public static string EntryKind(string kind) => kind switch { "song" => "song", "fingergame" => "fingergame", _ => "offer" };
}
