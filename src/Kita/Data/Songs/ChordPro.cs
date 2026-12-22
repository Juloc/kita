using System.Text;
using Base.Core;

namespace Kita.Songs;

/// <summary>What kind of part of a song a <see cref="Section"/> is.</summary>
public enum SectionKind
{
    /// <summary>Lines outside any start/end directive, or a part the sheet does not name.</summary>
    Other,
    /// <summary>A verse ({start_of_verse} ... {end_of_verse}).</summary>
    Verse,
    /// <summary>A chorus ({start_of_chorus} ... {end_of_chorus}).</summary>
    Chorus,
}

/// <summary>A piece of a line: a chord (or null) that sits above the first syllable of <see cref="Text"/>.</summary>
public sealed record Segment(string? Chord, string Text);

/// <summary>
/// One line of a song: its segments in order. An empty line has no segments. A comment or a directive the parser does not know is kept
/// as one segment without a chord whose text is the whole directive in braces (a lyric line never starts with a brace, so this is unambiguous).
/// </summary>
public sealed record Line(IReadOnlyList<Segment> Segments)
{
    /// <summary>True for a kept directive such as <c>{c: Refrain}</c> (a comment or an unknown directive).</summary>
    public bool IsDirective => Segments.Count == 1 && Segments[0].Chord is null && Segments[0].Text.StartsWith('{') && Segments[0].Text.EndsWith('}');

    /// <summary>The lyric without chords.</summary>
    public string PlainText => string.Concat(Segments.Select(s => s.Text));

    /// <summary>Lines are equal when their segments are equal, in order.</summary>
    public bool Equals(Line? other) => other is not null && Segments.SequenceEqual(other.Segments);

    /// <inheritdoc />
    public override int GetHashCode() => Segments.Aggregate(17, (h, s) => h * 31 + s.GetHashCode());
}

/// <summary>A part of a song: a verse, a chorus or loose lines, with an optional label ({start_of_verse: Label}).</summary>
public sealed record Section(SectionKind Kind, string? Label, IReadOnlyList<Line> Lines)
{
    /// <summary>Sections are equal when kind, label and lines are equal.</summary>
    public bool Equals(Section? other) => other is not null && Kind == other.Kind && Label == other.Label && Lines.SequenceEqual(other.Lines);

    /// <inheritdoc />
    public override int GetHashCode() => Lines.Aggregate(HashCode.Combine(Kind, Label), (h, l) => h * 31 + l.GetHashCode());
}

/// <summary>A song sheet: title, key and capo (each may be missing) and its sections.</summary>
public sealed record Song(string? Title, string? Key, int? Capo, IReadOnlyList<Section> Sections)
{
    /// <summary>Songs are equal when the header and all sections are equal.</summary>
    public bool Equals(Song? other) => other is not null && Title == other.Title && Key == other.Key && Capo == other.Capo && Sections.SequenceEqual(other.Sections);

    /// <inheritdoc />
    public override int GetHashCode() => Sections.Aggregate(HashCode.Combine(Title, Key, Capo), (h, s) => h * 31 + s.GetHashCode());
}

/// <summary>Reads and writes song sheets in ChordPro text. Pure: no database, no clock.</summary>
public static class ChordPro
{
    /// <summary>The most lines a sheet may have.</summary>
    public const int MaxLines = 400;
    /// <summary>The most characters a line may have.</summary>
    public const int MaxLineLength = 200;
    /// <summary>The most chords a sheet may have.</summary>
    public const int MaxChords = 2000;

    /// <summary>
    /// Reads ChordPro text. Directives: title/t, key, capo, start_of_verse/sov, end_of_verse/eov, start_of_chorus/soc, end_of_chorus/eoc, comment/c;
    /// other directives are kept as lines and ignored. Lines starting with # are dropped. Errors (stable codes): song.too_many_lines, song.line_too_long,
    /// song.too_many_chords, song.unclosed_bracket, song.empty_chord, song.unclosed_brace, song.capo_invalid. The message names the line.
    /// </summary>
    public static Result<Song> Parse(string? text)
    {
        var raw = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
        if (raw.Count > 0 && raw[^1] == "") raw.RemoveAt(raw.Count - 1);
        if (raw.Count > MaxLines) return Error.Invalid("song.too_many_lines", $"A song has at most {MaxLines} lines.") with { Kind = ErrorKind.TooLarge };

        string? title = null, key = null; int? capo = null;
        var sections = new List<Section>();
        SectionKind? openKind = null; string? openLabel = null; var open = new List<Line>();
        var chords = 0;

        void Close()
        {
            if (openKind is null) { if (open.Count > 0) sections.Add(new Section(SectionKind.Other, null, open.ToArray())); }
            else sections.Add(new Section(openKind.Value, openLabel, open.ToArray()));
            openKind = null; openLabel = null; open = new List<Line>();
        }

        for (var i = 0; i < raw.Count; i++)
        {
            var n = i + 1; var s = raw[i];
            if (s.Length > MaxLineLength) return Error.Invalid("song.line_too_long", $"Line {n} has more than {MaxLineLength} characters.") with { Kind = ErrorKind.TooLarge };
            var trimmed = s.Trim();
            if (trimmed.StartsWith('#')) continue;

            if (trimmed.StartsWith('{'))
            {
                if (!trimmed.EndsWith('}')) return Error.Invalid("song.unclosed_brace", $"Line {n}: a brace is not closed.");
                var body = trimmed[1..^1].Trim();
                var colon = body.IndexOf(':');
                var name = (colon < 0 ? body : body[..colon]).Trim().ToLowerInvariant();
                var arg = colon < 0 ? "" : body[(colon + 1)..].Trim();
                switch (name)
                {
                    case "title" or "t": title = arg == "" ? null : arg; break;
                    case "key": key = arg == "" ? null : arg; break;
                    case "capo":
                        if (arg == "") { capo = null; break; }
                        if (!int.TryParse(arg, out var c) || c < 0 || c > 12) return Error.Invalid("song.capo_invalid", $"Line {n}: the capo must be a number from 0 to 12.");
                        capo = c; break;
                    case "start_of_verse" or "sov": Close(); openKind = SectionKind.Verse; openLabel = arg == "" ? null : arg; break;
                    case "start_of_chorus" or "soc": Close(); openKind = SectionKind.Chorus; openLabel = arg == "" ? null : arg; break;
                    case "end_of_verse" or "eov" when openKind == SectionKind.Verse: Close(); break;
                    case "end_of_chorus" or "eoc" when openKind == SectionKind.Chorus: Close(); break;
                    default: open.Add(new Line(new[] { new Segment(null, "{" + body + "}") })); break;
                }
                continue;
            }

            var segs = new List<Segment>();
            var sb = new StringBuilder(); string? chord = null; var any = false;
            for (var p = 0; p < s.Length; p++)
            {
                if (s[p] != '[') { sb.Append(s[p]); continue; }
                var end = s.IndexOf(']', p + 1);
                var inner = end < 0 ? "" : s[(p + 1)..end];
                if (end < 0 || inner.Contains('[')) return Error.Invalid("song.unclosed_bracket", $"Line {n}: a chord bracket is not closed.");
                inner = inner.Trim();
                if (inner == "") return Error.Invalid("song.empty_chord", $"Line {n}: a chord bracket is empty.");
                if (any || sb.Length > 0 || chord is not null) segs.Add(new Segment(chord, sb.ToString()));
                sb.Clear(); chord = inner; any = true;
                if (++chords > MaxChords) return Error.Invalid("song.too_many_chords", $"A song has at most {MaxChords} chords.") with { Kind = ErrorKind.TooLarge };
                p = end;
            }
            if (sb.Length > 0 || chord is not null) segs.Add(new Segment(chord, sb.ToString()));
            open.Add(new Line(segs.ToArray()));
        }
        Close();
        return new Song(title, key, capo, sections.ToArray());
    }

    /// <summary>Writes a song as ChordPro text, one line per line, ending in a line break. <c>Parse(Write(song))</c> equals the song.</summary>
    public static string Write(Song song)
    {
        var sb = new StringBuilder();
        if (song.Title is not null) sb.Append("{title: ").Append(song.Title).Append("}\n");
        if (song.Key is not null) sb.Append("{key: ").Append(song.Key).Append("}\n");
        if (song.Capo is not null) sb.Append("{capo: ").Append(song.Capo.Value).Append("}\n");
        foreach (var sec in song.Sections)
        {
            string? word = sec.Kind switch { SectionKind.Verse => "verse", SectionKind.Chorus => "chorus", _ => null };
            if (word is not null) sb.Append("{start_of_").Append(word).Append(sec.Label is null ? "" : ": " + sec.Label).Append("}\n");
            foreach (var line in sec.Lines)
            {
                foreach (var seg in line.Segments) { if (seg.Chord is not null) sb.Append('[').Append(seg.Chord).Append(']'); sb.Append(seg.Text); }
                sb.Append('\n');
            }
            if (word is not null) sb.Append("{end_of_").Append(word).Append("}\n");
        }
        return sb.ToString();
    }
}
