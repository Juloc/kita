using System.Globalization;
using Base.Core;
using Kita.Songs;

namespace Kita.Entries;

/// <summary>
/// What a form of any kind posts, as text; the services check and parse it once (<see cref="EntryChecks.Clean"/>). Only the fields of the kind are kept.
/// <paramref name="AiDraft"/>: the form was filled from a draft of the AI; the new entry is marked so.
/// Lists are text with one item per line: material, steps ("Title: text") and finger game lines ("Text | movement"). A song is ChordPro text; <paramref name="Import"/> (the text of a ChordPro file) replaces it.
/// </summary>
public sealed record EntryInput(string Kind, string Title, string? Theme = null, string? AgeFrom = null, string? AgeTo = null, IReadOnlyList<string>? Areas = null, string Notes = "",
    string? Duration = null, string GroupSize = "", string Place = "", string Goal = "", string Material = "", string Steps = "",
    string Tonality = "", string? Capo = null, string Chordpro = "", string Import = "",
    string Form = "", string Lines = "", string Author = "", bool AiDraft = false);

public sealed record CleanEntry(string Kind, string Title, Guid? Theme, int? AgeFrom, int? AgeTo, string[] Areas, string Notes, int? Duration, string GroupSize, string Place, string Goal,
    IReadOnlyList<(string Title, string Text)> Material, IReadOnlyList<(string Title, string Text)> Steps, SongPart? Song, string Form, IReadOnlyList<FingerLine> Lines, string Author, string Words);

public static class EntryChecks
{
    public const int MaxTitle = 200, MaxNotes = 4000, MaxGoal = 1000, MaxPlace = 100, MaxGroupSize = 20, MaxAuthor = 200, MaxTonality = 10;
    public const int MaxMaterial = 50, MaxMaterialLine = 200, MaxSteps = 30, MaxStepLine = 1000, MaxFingerLines = 100, MaxFingerLine = 400;
    /// <summary>The most characters a song's text may have: every line at its longest.</summary>
    public const int MaxChordpro = ChordPro.MaxLines * (ChordPro.MaxLineLength + 1);

    /// <summary>Checks every field and shows every wrong one at once (FORM-02).</summary>
    public static (CleanEntry Entry, Validator Check) Clean(EntryInput i)
    {
        var v = new Validator();
        var kind = v.OneOf("kind", i.Kind, KitaWords.Kinds);
        var title = i.Title ?? "";
        SongPart? song = null;
        var words = "";
        var lines = new List<FingerLine>();
        var form = "";
        var author = "";
        if (kind == "song")
        {
            (song, words, var sheetTitle) = SongOf(v, i);
            if (title.Trim().Length == 0 && sheetTitle is not null) title = sheetTitle;
        }
        title = v.Text("title", title, MaxTitle);
        Guid? theme = null;
        if (!string.IsNullOrWhiteSpace(i.Theme)) { if (Guid.TryParse(i.Theme, out var g)) theme = g; else v.Fail("theme", Validator.NotValid); }
        var from = Number(v, "age_from", i.AgeFrom, 0, 18);
        var to = Number(v, "age_to", i.AgeTo, 0, 18);
        if (from is { } f && to is { } t && t < f) v.Fail("age_to", Validator.OutOfRange);
        var areas = (i.Areas ?? []).Distinct().ToArray();
        if (areas.Any(a => !KitaWords.Areas.Contains(a))) v.Fail("areas", Validator.NotValid);
        var notes = v.OptionalText("notes", i.Notes, MaxNotes, multiline: true);

        int? duration = null;
        string groupSize = "", place = "", goal = "";
        IReadOnlyList<(string, string)> material = [], steps = [];
        switch (kind)
        {
            case "offer":
                duration = Number(v, "duration", i.Duration, 1, 480);
                groupSize = v.OptionalText("group_size", i.GroupSize, MaxGroupSize);
                place = v.OptionalText("place", i.Place, MaxPlace);
                goal = v.OptionalText("goal", i.Goal, MaxGoal, multiline: true);
                material = Pairs(v, "material", i.Material, MaxMaterial, MaxMaterialLine, ": ");
                steps = Pairs(v, "steps", i.Steps, MaxSteps, MaxStepLine, ": ");
                break;
            case "fingergame":
                form = v.OneOf("form", i.Form, KitaWords.Forms);
                lines = [.. Pairs(v, "lines", i.Lines, MaxFingerLines, MaxFingerLine, "|").Select(p => new FingerLine(p.Item1, p.Item2))];
                words = string.Join('\n', lines.Select(l => l.Text + " " + l.Movement));
                break;
            case "book":
                author = v.OptionalText("author", i.Author, MaxAuthor);
                words = author;
                break;
        }
        return (new CleanEntry(kind, title, theme, from, to, areas, notes, duration, groupSize, place, goal, material, steps, song, form, lines, author, words), v);
    }

    // the sheet of a song: an import replaces the text, and its key and capo win; with typed text the fields of the form win over what the text names. The stored text holds the sections only
    private static (SongPart, string Words, string? Title) SongOf(Validator v, EntryInput i)
    {
        var importing = !string.IsNullOrWhiteSpace(i.Import);
        var field = importing ? "import" : "chordpro";
        var text = importing ? i.Import : i.Chordpro ?? "";
        var key = v.OptionalText("tonality", i.Tonality, MaxTonality);
        var capo = Number(v, "capo", i.Capo, 0, 12);
        var none = (new SongPart(key, capo, ""), "", (string?)null);
        if (text.Length > MaxChordpro) { v.Fail(field, Validator.TooLong); return none; }
        if (text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) { v.Fail(field, Validator.NotValid); return none; }
        var parsed = ChordPro.Parse(text);
        if (!parsed.Ok) { v.Fail(field, parsed.Error!.Code); return none; }
        var sheet = parsed.Value;
        if (sheet.Key is { } k && (importing || key.Length == 0)) key = v.OptionalText("tonality", k, MaxTonality);
        capo = importing ? sheet.Capo ?? capo : capo ?? sheet.Capo;
        var body = ChordPro.Write(sheet with { Title = null, Key = null, Capo = null });
        // writing spells a short directive out, so the written text is checked against the same limits before it is stored
        var again = ChordPro.Parse(body);
        if (!again.Ok) { v.Fail(field, again.Error!.Code); return none; }
        var words = string.Join('\n', sheet.Sections.SelectMany(s => s.Lines).Where(l => !l.IsDirective).Select(l => l.PlainText));
        return (new SongPart(key, capo, body), words, sheet.Title);
    }

    private static int? Number(Validator v, string field, string? text, int min, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n)) { v.Fail(field, Validator.NotValid); return null; }
        if (n < min || n > max) { v.Fail(field, Validator.OutOfRange); return null; }
        return n;
    }

    // one item per line; the text after the first separator is the second part
    private static List<(string, string)> Pairs(Validator v, string field, string? text, int maxLines, int maxLength, string separator)
    {
        var all = (text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        if (all.Count > maxLines || all.Any(l => l.Length > maxLength)) { v.Fail(field, Validator.TooLong); return []; }
        if (all.Any(l => l.Any(c => char.IsControl(c) && c != '\t'))) { v.Fail(field, Validator.NotValid); return []; }
        return all.Select(l => { var at = l.IndexOf(separator, StringComparison.Ordinal); return at > 0 ? (l[..at].Trim(), l[(at + separator.Length)..].Trim()) : (l, ""); }).ToList();
    }

    /// <summary>The line of a material or step for the edit form, the way <see cref="Clean"/> reads it back.</summary>
    public static string Line(OfferPart p) => p.Text.Length > 0 ? p.Title + ": " + p.Text : p.Title;

    public static string Line(FingerLine l) => l.Movement.Length > 0 ? l.Text + " | " + l.Movement : l.Text;

    /// <summary>The input that would store this entry again: the start of the edit form and of a partial change.</summary>
    public static EntryInput InputOf(EntryDetail d)
    {
        var e = d.Entry;
        var inv = CultureInfo.InvariantCulture;
        string Joined(string kind) => string.Join('\n', d.Parts.Where(p => p.Kind == kind).Select(Line));
        return new EntryInput(e.Kind, e.Title, e.ThemeId?.ToString("D"), e.AgeFrom?.ToString(inv), e.AgeTo?.ToString(inv), e.Areas, e.Notes,
            e.DurationMin?.ToString(inv), e.GroupSize, e.Place, e.Goal, Joined("material"), Joined("step"),
            d.Song?.Key ?? "", d.Song?.Capo?.ToString(inv), d.Song?.Chordpro ?? "", "",
            d.Form, string.Join('\n', d.Lines.Select(Line)), d.Author);
    }

    /// <summary>The sheet of a stored song, optionally in another key (nothing is stored).</summary>
    public static Song SheetOf(string title, SongPart part, int semitones = 0)
    {
        var sheet = ChordPro.Parse(part.Chordpro).Value with { Title = title, Key = part.Key.Length == 0 ? null : part.Key, Capo = part.Capo };
        return Chords.Transpose(sheet, semitones % 12);
    }
}
