using Kita.Songs;

namespace Kita.Tests;

/// <summary>Pure tests of the ChordPro reader/writer and the chord transposing.</summary>
public class SongTests
{
    private static Song Ok(string text)
    {
        var r = ChordPro.Parse(text);
        Assert.True(r.Ok, r.Error?.Message);
        return r.Value;
    }

    private const string Sample = "{title: Hallo Welt}\n{key: C}\n{capo: 2}\n# a comment\n{start_of_verse: 1}\n[C]Hallo [G]Welt\n{end_of_verse}\n{soc}\nLa [Am][F]la\n{eoc}\n";

    [Fact]
    public void Parses_header_verse_and_chorus()
    {
        var s = Ok(Sample);
        Assert.Equal("Hallo Welt", s.Title);
        Assert.Equal("C", s.Key);
        Assert.Equal(2, s.Capo);
        Assert.Equal(2, s.Sections.Count);
        Assert.Equal(SectionKind.Verse, s.Sections[0].Kind);
        Assert.Equal("1", s.Sections[0].Label);
        Assert.Equal(SectionKind.Chorus, s.Sections[1].Kind);
    }

    [Fact]
    public void Chord_at_line_start_in_a_word_and_two_in_a_row()
    {
        var s = Ok("[C]Hal[G]lo\n[Am][F]x\nplain\n");
        var l = s.Sections[0].Lines;
        Assert.Equal(new[] { new Segment("C", "Hal"), new Segment("G", "lo") }, l[0].Segments);
        Assert.Equal(new[] { new Segment("Am", ""), new Segment("F", "x") }, l[1].Segments);
        Assert.Equal(new[] { new Segment(null, "plain") }, l[2].Segments);
    }

    [Fact]
    public void Short_directives_and_unknown_ones()
    {
        var s = Ok("{t: A}\n{c: Refrain}\n{define: X}\n");
        Assert.Equal("A", s.Title);
        var lines = s.Sections[0].Lines;
        Assert.True(lines[0].IsDirective);
        Assert.Equal("{c: Refrain}", lines[0].Segments[0].Text);
        Assert.Equal("{define: X}", lines[1].Segments[0].Text);
    }

    [Fact]
    public void Round_trip_is_equal()
    {
        var s = Ok(Sample);
        Assert.Equal(s, Ok(ChordPro.Write(s)));
        var t = Ok("{c: x}\n\n[C]a [G]\nb\n");
        Assert.Equal(t, Ok(ChordPro.Write(t)));
    }

    [Fact]
    public void Unclosed_bracket_and_brace_are_errors()
    {
        Assert.Equal("song.unclosed_bracket", ChordPro.Parse("ok\n[C Text").Error?.Code);
        Assert.Contains("Line 2", ChordPro.Parse("ok\n[C Text").Error!.Message);
        Assert.Equal("song.unclosed_brace", ChordPro.Parse("{title: A").Error?.Code);
    }

    [Fact]
    public void Limits_are_errors()
    {
        Assert.Equal("song.too_many_lines", ChordPro.Parse(string.Join("\n", Enumerable.Repeat("a", 401))).Error?.Code);
        Assert.True(ChordPro.Parse(string.Join("\n", Enumerable.Repeat("a", 400))).Ok);
        Assert.Equal("song.line_too_long", ChordPro.Parse(new string('a', 201)).Error?.Code);
        Assert.Equal("song.too_many_chords", ChordPro.Parse(string.Join("\n", Enumerable.Repeat("[C]a[G]b[D]c[A]d[E]e[F]f", 400))).Error?.Code);
    }

    [Theory]
    [InlineData("C", 2, false, "D")]
    [InlineData("Am", 3, false, "Cm")]
    [InlineData("C/E", 2, false, "D/F#")]
    [InlineData("Bb", 2, false, "C")]
    [InlineData("F#", -1, false, "F")]
    [InlineData("C", 1, true, "Db")]
    [InlineData("Cmaj7", 7, false, "Gmaj7")]
    [InlineData("Csus4", 2, false, "Dsus4")]
    [InlineData("C7", -2, true, "Bb7")]
    [InlineData("H", 1, false, "C")]
    [InlineData("Hm", 0, false, "Bm")]
    [InlineData("C6/9", 2, false, "D6/9")]
    [InlineData("N.C.", 2, false, "N.C.")]
    public void Transposes_a_chord(string chord, int by, bool flats, string expected) =>
        Assert.Equal(expected, Chords.Transpose(chord, by, flats));

    [Theory]
    [InlineData("F", true)]
    [InlineData("Bb", true)]
    [InlineData("Dm", true)]
    [InlineData("Ebm", true)]
    [InlineData("C", false)]
    [InlineData("G", false)]
    [InlineData("F#", false)]
    [InlineData(null, false)]
    public void Key_spelling(string? key, bool flats) => Assert.Equal(flats, Chords.PreferFlats(key));

    [Fact]
    public void Transposing_a_song_to_a_flat_key_uses_flats()
    {
        var s = Chords.Transpose(Ok("{key: C}\n[C]a [F]b\n"), 5);
        Assert.Equal("F", s.Key);
        Assert.Equal(new[] { "F", "Bb" }, s.Sections[0].Lines[0].Segments.Select(x => x.Chord!).ToArray());
        Assert.Equal("C", Chords.Transpose(Ok("{key: C}\n[C]a\n"), 12).Sections[0].Lines[0].Segments[0].Chord);
    }
}
