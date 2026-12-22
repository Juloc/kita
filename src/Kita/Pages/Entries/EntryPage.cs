using System.Globalization;
using Base.Service;
using Base.Ui;
using Kita.Songs;

namespace Kita.Entries;

/// <summary>One entry: the parts of its kind and notes, with the facts and education areas beside them on a wide screen; into a week, the heart, edit and delete stand in the page's actions for a person who may write. A song can be read in another key (nothing is stored). Another person's entry is 404.</summary>
[Page("/entries/{id:guid}", "kita.read")]
public sealed class EntryPage(ShowEntry read) : Page
{
    private EntryDetail _d = new(new EntryRow(Guid.Empty, "offer", "", null, null, null, null, null, null, "", "", "", "", false, null, [], default), [], null, "", [], "");
    private bool _canWrite;
    private string _here = "/";
    private int _up;

    public override async ValueTask Load(PageContext c)
    {
        _canWrite = c.Allows("kita.write");
        _here = c.Here;
        _up = int.TryParse(c.Query("up"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n % 12 : 0;
        var result = await c.Run(read, c.RouteGuid("id") ?? Guid.Empty);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _d = result.Value;
    }

    private sealed class Facts(EntryDetail d, Song? sheet) : IComponent
    {
        private static void Fact(ref Html h, string labelKey, string value)
        {
            h.Open(Tag.Dt); h.T(labelKey); h.Close(Tag.Dt);
            h.Open(Tag.Dd); h.Text(value); h.Close(Tag.Dd);
        }

        private static void Word(ref Html h, string labelKey, string valueKey)
        {
            h.Open(Tag.Dt); h.T(labelKey); h.Close(Tag.Dt);
            h.Open(Tag.Dd); h.T(valueKey); h.Close(Tag.Dd);
        }

        public void Write(ref Html h)
        {
            var e = d.Entry;
            h.Open(Tag.Dl); h.Class("facts"u8);
            Word(ref h, "sammlung.kind", EntryWords.Kind(e.Kind));
            if (d.Form.Length > 0) Word(ref h, "entry.form", "form." + d.Form);
            if (d.Author.Length > 0) Fact(ref h, "entry.author", d.Author);
            var ages = EntryWords.Ages(e.AgeFrom, e.AgeTo);
            if (ages.Length > 0) Fact(ref h, "entry.ages", ages);
            if (e.DurationMin is { } minutes) Fact(ref h, "entry.duration", minutes.ToString(CultureInfo.InvariantCulture));
            if (e.GroupSize.Length > 0) Fact(ref h, "entry.group_size", e.GroupSize);
            if (e.Place.Length > 0) Fact(ref h, "entry.place", e.Place);
            if (e.ThemeName is not null) { h.Open(Tag.Dt); h.T("entry.theme"); h.Close(Tag.Dt); h.Open(Tag.Dd); EntryWords.Theme(ref h, e); h.Close(Tag.Dd); }
            if (sheet?.Key is { } key) Fact(ref h, "entry.tonality", key);
            if (sheet?.Capo is { } capo) Fact(ref h, "entry.capo", capo.ToString(CultureInfo.InvariantCulture));
            if (sheet is not null)
            {
                var chords = string.Join(", ", sheet.Sections.SelectMany(s => s.Lines).SelectMany(l => l.Segments).Select(s => s.Chord).OfType<string>().Distinct().Take(40));
                if (chords.Length > 0) Fact(ref h, "entry.chords", chords);
            }
            if (e.AiDraft is not null) Word(ref h, "entry.state", "entry.ai_draft");
            h.Close(Tag.Dl);
        }
    }

    private sealed class Lines(IEnumerable<OfferPart> parts, bool ordered) : IComponent
    {
        public void Write(ref Html h)
        {
            var tag = ordered ? Tag.Ol : Tag.Ul;
            h.Open(tag); h.Class("stack"u8);
            foreach (var p in parts)
            {
                h.Open(Tag.Li); h.Open(ordered ? Tag.B : Tag.Span); h.Text(p.Title); h.Close(ordered ? Tag.B : Tag.Span);
                if (p.Text.Length > 0) { h.Open(Tag.P); h.Text(p.Text); h.Close(Tag.P); }
                h.Close(Tag.Li);
            }
            h.Close(tag);
        }
    }

    // the material with its tick: the round button posts, so it works without script
    private sealed class Material(IReadOnlyList<OfferPart> parts, Guid id, bool canWrite, string here) : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Ul); h.Class("stack"u8);
            foreach (var p in parts)
            {
                h.Open(Tag.Li); h.Class("cluster"u8);
                if (canWrite) TickButton.Write(ref h, "/entries/" + id.ToString("D") + "/material", p.Ready, "entry.ready", fields: [("position", p.Position.ToString(CultureInfo.InvariantCulture)), ("next", here)]);
                h.Open(Tag.Span); h.Text(EntryChecks.Line(p)); h.Close(Tag.Span);
                h.Close(Tag.Li);
            }
            h.Close(Tag.Ul);
        }
    }

    // the words of a song, part by part, without chords until the base has its song sheet; a comment of the sheet shows as its text
    private sealed class Words(Section section) : IComponent
    {
        public void Write(ref Html h)
        {
            if (section.Label is { } label) { h.Open(Tag.H3); h.Text(label); h.Close(Tag.H3); }
            foreach (var line in section.Lines)
            {
                var text = line.PlainText;
                if (line.IsDirective)
                {
                    var body = text[1..^1];
                    var colon = body.IndexOf(':');
                    if (colon < 0 || body[..colon].Trim().ToLowerInvariant() is not ("c" or "comment")) continue;
                    h.Open(Tag.P); h.Open(Tag.I); h.Text(body[(colon + 1)..].Trim()); h.Close(Tag.I); h.Close(Tag.P);
                    continue;
                }
                h.Open(Tag.P);
                if (text.Length == 0) h.Text(" "); else h.Text(text);
                h.Close(Tag.P);
            }
        }
    }

    private sealed class AreaChips(string[] areas) : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Div); h.Class("cluster"u8);
            foreach (var a in areas) { h.Open(Tag.Span); h.Class("chip"u8); h.T("area." + a); h.Close(Tag.Span); }
            h.Close(Tag.Div);
        }
    }

    private static string KeyAddress(Guid id, int up) => up % 12 == 0 ? "/entries/" + id.ToString("D") : "/entries/" + id.ToString("D") + "?up=" + (up % 12).ToString(CultureInfo.InvariantCulture);

    public override void Define(PageBody page)
    {
        var e = _d.Entry;
        var sheet = _d.Song is { } song ? EntryChecks.SheetOf(e.Title, song, _up) : null;
        page.TitleOf(e.Title).Back("/");
        var main = new List<IComponent>();
        if (sheet is not null)
        {
            if (sheet.Key is not null)
                main.Add(new El(Tag.Div,
                    new LinkButton(KeyAddress(e.Id, _up - 1), "entry.key_down", ButtonKind.Outline) { IconName = Ic.Down },
                    new LinkButton(KeyAddress(e.Id, _up + 1), "entry.key_up", ButtonKind.Outline) { IconName = Ic.Up }).Class("cluster"));
            foreach (var section in sheet.Sections)
                main.Add(new Card(section.Kind switch { SectionKind.Verse => "song.verse", SectionKind.Chorus => "song.chorus", _ => null }, new Words(section)));
        }
        if (e.Goal.Length > 0) main.Add(new Card("entry.goal", new El(Tag.P, new Text(e.Goal)).Class("pre")));
        var material = _d.Parts.Where(p => p.Kind == "material").ToList();
        var steps = _d.Parts.Where(p => p.Kind == "step").ToList();
        if (material.Count > 0) main.Add(new Card("entry.material", new Material(material, e.Id, _canWrite, _here)));
        if (steps.Count > 0) main.Add(new Card("entry.steps", new Lines(steps, true)));
        if (_d.Lines.Count > 0) main.Add(new Card("entry.lines", new Lines(_d.Lines.Select((l, i) => new OfferPart("line", i, l.Text, l.Movement)), true)));
        if (e.Notes.Length > 0) main.Add(new Card("entry.notes", new El(Tag.P, new Text(e.Notes)).Class("pre")));
        var side = new List<IComponent> { new Card(null, new Facts(_d, sheet)) };
        if (e.Areas.Length > 0) side.Add(new Card("entry.areas", new AreaChips(e.Areas)));
        if (main.Count == 0) foreach (var part in side) page.Add(part);
        else page.Add(new MainSide([.. main], [.. side]));
        if (!_canWrite) return;
        var id = e.Id;
        // the heart posts a form of its own, named by the button in the page's actions, so it works without script
        page.Add(new Form($"/entries/{id}/favourite", new HiddenField("liked", e.Favourite ? "false" : "true"), new HiddenField("next", _here)) { Id = "favourite-form", Layout = "" });
        page.Add(new ActionBar(null, null,
            new LinkButton($"/entries/{id}/week", "week.put", ButtonKind.Primary) { IconName = Ic.Calendar, Dialog = true },
            new Button(e.Favourite ? "entry.unfavourite" : "entry.favourite", ButtonKind.Outline) { FormId = "favourite-form", IconName = e.Favourite ? "heart-filled" : "heart" },
            new LinkButton($"/entries/{id}/edit", "common.edit", ButtonKind.Outline) { IconName = Ic.Edit },
            new LinkButton($"/entries/{id}/delete", "common.delete", ButtonKind.QuietDanger) { IconName = Ic.Trash }) { Pill = true });
    }
}
