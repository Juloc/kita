namespace Kita.Songs;

/// <summary>Chord names and transposing. Pure. Output uses English names (B is B natural, Bb is B flat); the German H is read as B.</summary>
public static class Chords
{
    private static readonly string[] Sharps = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
    private static readonly string[] Flats = { "C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B" };
    private static readonly Dictionary<char, int> Letters = new() { ['C'] = 0, ['D'] = 2, ['E'] = 4, ['F'] = 5, ['G'] = 7, ['A'] = 9, ['B'] = 11, ['H'] = 11 };
    private static readonly HashSet<string> FlatKeys = new() { "F", "Bb", "Eb", "Ab", "Db", "Gb", "Dm", "Gm", "Cm", "Fm", "Bbm", "Ebm" };

    // Reads a note name (letter and at most one # or b) at the start; returns its semitone and its length, or -1.
    private static int ReadNote(string s, out int length)
    {
        length = 0;
        if (s.Length == 0 || !Letters.TryGetValue(s[0], out var v)) return -1;
        length = 1;
        if (s.Length > 1 && s[1] == '#') { v++; length = 2; }
        else if (s.Length > 1 && s[1] == 'b') { v--; length = 2; }
        return ((v % 12) + 12) % 12;
    }

    private static string Name(int semitone, int by, bool flats) => (flats ? Flats : Sharps)[(((semitone + by) % 12) + 12) % 12];

    /// <summary>
    /// Moves a chord by a number of semitones (negative moves down), keeping its quality (m, 7, maj7, sus4, ...) and its slash bass.
    /// <paramref name="preferFlats"/> chooses Bb over A#. Text that does not start with a note (such as N.C.) is returned unchanged.
    /// </summary>
    public static string Transpose(string chord, int semitones, bool preferFlats)
    {
        var root = ReadNote(chord, out var len);
        if (root < 0) return chord;
        var rest = chord[len..];
        var slash = rest.LastIndexOf('/');
        string bass = "";
        if (slash >= 0)
        {
            var tail = rest[(slash + 1)..];
            var b = ReadNote(tail, out var bl);
            if (b >= 0 && bl == tail.Length) { bass = "/" + Name(b, semitones, preferFlats); rest = rest[..slash]; }
        }
        return Name(root, semitones, preferFlats) + rest + bass;
    }

    /// <summary>True when a key is written with flats: F, Bb, Eb, Ab, Db, Gb and their minors (Dm, Gm, Cm, Fm, Bbm, Ebm).</summary>
    public static bool PreferFlats(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        var k = key.Trim();
        if (k.EndsWith("min", StringComparison.OrdinalIgnoreCase)) k = k[..^3] + "m";
        return FlatKeys.Contains(k);
    }

    /// <summary>Moves a whole song: every chord and the key. The spelling follows the new key (flats in F, Bb, ...); without a key it uses sharps. The capo stays.</summary>
    public static Song Transpose(Song song, int semitones)
    {
        if (semitones % 12 == 0) return song;
        string? key = null; var flats = false;
        if (song.Key is not null)
        {
            key = Transpose(song.Key, semitones, false);
            flats = PreferFlats(key);
            if (flats) key = Transpose(song.Key, semitones, true);
        }
        var sections = song.Sections.Select(sec => sec with
        {
            Lines = sec.Lines.Select(l => new Line(l.Segments.Select(s => s.Chord is null ? s : s with { Chord = Transpose(s.Chord, semitones, flats) }).ToArray())).ToArray(),
        }).ToArray();
        return song with { Key = key, Sections = sections };
    }
}
