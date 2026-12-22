using System.Globalization;
using Base.Accounts;
using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web;
using Base.Web.Pages;
using Kita.Entries;
using Kita.Year;

namespace Kita.Ideas;

/// <summary>
/// Ideas: ask the AI for three drafts and look at them. Nothing is stored: a draft opens the new-entry form filled in, and only the person's save there keeps it. Leaving the page loses the drafts. Without an AI the page says how to connect one.
/// </summary>
[Page("/ideen", "kita.read", MaxBody = 4096)]
public sealed class IdeenPage(ReadIdeaContext context, ReadAiState aiState, Settings.ReadGroup readGroup, AskIdeas ask, TextCatalog texts) : Page
{
    private AiState _ai = new(false, false, 0, 0);
    private IReadOnlyList<ThemeRow> _themes = [];
    private IReadOnlyList<Idea> _drafts = [];
    private string _kind = "offer", _band = "kindergarten", _words = "", _theme = "";
    private string? _problem;
    private bool _canWrite, _canConnect;

    public override async ValueTask Load(PageContext c)
    {
        if (!await Start(c)) return;
        var found = await c.Run(context, null);
        if (!found.Ok) { c.Fail(found.Error!); return; }
        _themes = found.Value.Themes;
        var group = await c.Run(readGroup, default);
        if (group.Ok && group.Value == "krippe") _band = "krippe";
    }

    private async ValueTask<bool> Start(PageContext c)
    {
        _canWrite = c.Allows("kita.write");
        _canConnect = c.Allows(BasePermissions.Settings);
        var state = await c.Run(aiState, default);
        if (!state.Ok) { c.Fail(state.Error!); return false; }
        _ai = state.Value;
        return true;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        if (!await Start(c)) return PageResult.From(c.Error!);
        _kind = form.Get("kind");
        _band = form.Get("band");
        _words = form.Get("words");
        _theme = form.Get("theme");
        Guid? theme = null;
        if (_theme.Length > 0)
        {
            if (!Guid.TryParse(_theme, out var id)) return PageResult.From(Error.NotFound());
            theme = id;
        }
        var found = await c.Run(context, theme);
        if (!found.Ok) return PageResult.From(found.Error!);
        _themes = found.Value.Themes;
        var language = texts.For(c.Caller?.Language, c.Request.Headers.AcceptLanguage).Language;
        var result = await c.Run(ask, new AskIdeasInput(new IdeaRequest(_kind, _band, theme, _words, language), found.Value));
        if (result.Ok) _drafts = result.Value;
        else if (result.Error!.Fields is { Count: > 0 }) return PageResult.ShowAgain(result.Error);
        else _problem = result.Error.Code;
        return PageResult.Render();
    }

    public override void Define(PageBody page)
    {
        page.Title("nav.ideen").Layout("narrow stack");
        if (!_canWrite) { page.Add(new EmptyState("spark", "ideas.read_only", "ideas.read_only_text")); return; }
        if (!_ai.Configured)
        {
            page.Add(new Card("ideas.no_ai", new Muted(new T(_canConnect ? "ideas.no_ai_admin" : "ideas.no_ai_member")),
                _canConnect ? new El(Tag.Div, new LinkButton("/settings/connections", "ideas.connect", ButtonKind.Primary)).Class("cluster") : new Muted(new T("ideas.without"))));
            return;
        }
        if (!_ai.Enabled)
        {
            page.Add(new Card("ideas.ai_off", new Muted(new T("ideas.ai_off_text")), new El(Tag.Div, new LinkButton("/settings/ai", "ideas.switch_on", ButtonKind.Primary)).Class("cluster")));
            return;
        }
        if (_problem is not null) page.Add(Notice.Warn(new T("err." + _problem)));
        var themes = new List<Choice> { new("", "entry.no_theme") };
        themes.AddRange(_themes.Select(t => t.Key is { } key ? new Choice(t.Id.ToString("D"), "theme." + key) : new Choice(t.Id.ToString("D"), "", Text: t.Name)));
        page.Add(new Card(null, new Form("/ideen",
            new FormSelect("theme", "entry.theme", Form, [.. themes], _theme),
            new FormControl("words", "ideas.words", Form, maxLength: IdeaRules.MaxWords, start: _words).Hint("ideas.words_hint").Hints("off"),
            new FormSelect("kind", "ideas.kind", Form, [.. IdeaRules.Kinds.Select(k => new Choice(k, "ideas.kind." + k))], _kind),
            new FormSelect("band", "sammlung.age", Form, [.. KitaWords.Bands.Select(b => new Choice(b, "band." + b))], _band),
            new El(Tag.Div, new Button("ideas.get", ButtonKind.Primary) { IconName = "spark" }).Class("cluster").Class("end")),
            new Muted(new T("ideas.sent"))));
        // the drafts are not stored; the page says so before and after they are there
        page.Add(Notice.Info(_drafts.Count > 0 ? "ideas.gone_when_left" : "ideas.not_stored"));
        foreach (var draft in _drafts) page.Add(new DraftCard(draft));
    }

    /// <summary>A draft: kind and time, title, two lines, the tag and "look", which posts the draft to the new-entry form. Everything of the AI is written as text.</summary>
    private sealed class DraftCard(Idea idea) : IComponent
    {
        private sealed class Sub(Idea idea) : IComponent
        {
            public void Write(ref Html h)
            {
                h.T("ideas.kind." + idea.Kind);
                h.Text(" · " + idea.Duration.ToString(CultureInfo.InvariantCulture) + " ");
                h.T("unit.min");
            }
        }

        public void Write(ref Html h)
        {
            var e = idea.Entry;
            var fields = new List<(string, string)>
            {
                ("draft", "view"), ("kind", e.Kind), ("title", e.Title), ("theme", e.Theme ?? ""), ("age_from", e.AgeFrom ?? ""), ("age_to", e.AgeTo ?? ""),
                ("duration", e.Duration ?? ""), ("goal", e.Goal), ("material", e.Material), ("steps", e.Steps), ("chordpro", e.Chordpro), ("form", e.Form), ("lines", e.Lines),
            };
            fields.AddRange((e.Areas ?? []).Select(a => ("area_" + a, "1")));
            new Card(null,
                new TitleRow(new Lead(EntryWords.KindIcon(e.Kind)), null, idea.Title, new Sub(idea)),
                new El(Tag.P, new Text(idea.Summary)),
                new El(Tag.Div, Badge.Info("ideas.draft"),
                    new PostButton("/entries/new?kind=" + e.Kind, "ideas.view") { Kind = ButtonKind.Tonal, Mini = false, Fields = [.. fields] }).Class("cluster").Class("between")).Write(ref h);
        }
    }
}
