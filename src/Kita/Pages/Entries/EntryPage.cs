using System.Globalization;
using Base.Service;
using Base.Ui;

namespace Kita.Entries;

/// <summary>One entry: facts, goal, material, steps, notes and the education areas, with the heart, edit and delete for a person who may write. Another person's entry is 404.</summary>
[Page("/entries/{id:guid}", "kita.read")]
public sealed class EntryPage(ReadEntry read) : Page
{
    private EntryDetail _d = new(new EntryRow(Guid.Empty, "offer", "", null, null, null, null, null, null, "", "", "", "", false, null, [], default), []);
    private bool _canWrite;
    private string _here = "/";

    public override async ValueTask Load(PageContext c)
    {
        _canWrite = c.Allows("kita.write");
        _here = c.Here;
        var result = await c.Run(read, c.RouteGuid("id") ?? Guid.Empty);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _d = result.Value;
    }

    private sealed class Facts(EntryRow e) : IComponent
    {
        private static void Fact(ref Html h, string labelKey, string value)
        {
            h.Open(Tag.Dt); h.T(labelKey); h.Close(Tag.Dt);
            h.Open(Tag.Dd); h.Text(value); h.Close(Tag.Dd);
        }

        public void Write(ref Html h)
        {
            h.Open(Tag.Dl); h.Class("facts"u8);
            var ages = EntryWords.Ages(e.AgeFrom, e.AgeTo);
            if (ages.Length > 0) Fact(ref h, "entry.ages", ages);
            if (e.DurationMin is { } d) Fact(ref h, "entry.duration", d.ToString(CultureInfo.InvariantCulture));
            if (e.GroupSize.Length > 0) Fact(ref h, "entry.group_size", e.GroupSize);
            if (e.Place.Length > 0) Fact(ref h, "entry.place", e.Place);
            if (e.ThemeName is not null) { h.Open(Tag.Dt); h.T("entry.theme"); h.Close(Tag.Dt); h.Open(Tag.Dd); EntryWords.Theme(ref h, e); h.Close(Tag.Dd); }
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

    private sealed class AreaChips(string[] areas) : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Div); h.Class("cluster"u8);
            foreach (var a in areas) { h.Open(Tag.Span); h.Class("chip"u8); h.T("area." + a); h.Close(Tag.Span); }
            h.Close(Tag.Div);
        }
    }

    public override void Define(PageBody page)
    {
        var e = _d.Entry;
        page.TitleOf(e.Title).Back("/").KeepTitle().Layout("narrow stack");
        page.Add(new Card(null, new Facts(e)));
        if (e.Goal.Length > 0) page.Add(new Card("entry.goal", new El(Tag.P, new Text(e.Goal)).Class("pre")));
        var material = _d.Parts.Where(p => p.Kind == "material").ToList();
        var steps = _d.Parts.Where(p => p.Kind == "step").ToList();
        if (material.Count > 0) page.Add(new Card("entry.material", new Lines(material, false)));
        if (steps.Count > 0) page.Add(new Card("entry.steps", new Lines(steps, true)));
        if (e.Notes.Length > 0) page.Add(new Card("entry.notes", new El(Tag.P, new Text(e.Notes)).Class("pre")));
        if (e.Areas.Length > 0) page.Add(new Card("entry.areas", new AreaChips(e.Areas)));
        if (!_canWrite) return;
        var id = e.Id;
        page.Add(new El(Tag.Div,
            new PostButton($"/entries/{id}/favourite", e.Favourite ? "entry.unfavourite" : "entry.favourite") { Kind = ButtonKind.Outline, Mini = false, IconName = Ic.Star, Fields = [("on", e.Favourite ? "0" : "1"), ("next", _here)] },
            new LinkButton($"/entries/{id}/edit", "common.edit", ButtonKind.Outline) { IconName = Ic.Edit },
            new LinkButton($"/entries/{id}/delete", "common.delete", ButtonKind.QuietDanger) { IconName = Ic.Trash }).Class("cluster").Class("actions-row"));
    }
}
