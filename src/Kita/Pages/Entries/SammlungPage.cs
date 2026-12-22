using Base.Core;
using Base.Ui;

namespace Kita.Entries;

/// <summary>
/// The collection (the home page): the themes as chips first, the kind as a choice, the age band, a search, and the entries as cards, newest first, by cursor. Everything is a link or a get form, so it works without script.
/// The age band is preselected from the person's setting <c>kita.group</c> until they choose one.
/// </summary>
[Page("/", "kita.read")]
public sealed class SammlungPage(ReadEntries read, ReadThemes readThemes) : Page
{
    private EntryList _list = new(new Page<EntryRow>([], null), "all");
    private IReadOnlyList<ThemeRow> _themes = [];
    private Guid? _theme;
    private string? _kind, _bandParam;
    private string _query = "";
    private bool _canWrite;

    public override async ValueTask Load(PageContext c)
    {
        _canWrite = c.Allows("kita.write");
        _query = (c.Query("q") ?? "").Trim();
        if (_query.Length > 100) _query = _query[..100];
        _theme = Guid.TryParse(c.Query("theme"), out var t) ? t : null;
        _kind = KitaWords.Kinds.Contains(c.Query("kind")) ? c.Query("kind") : null;
        _bandParam = KitaWords.Bands.Contains(c.Query("band")) ? c.Query("band") : null;
        var result = await c.Run(read, new EntriesQuery(_theme, _kind, _query.Length == 0 ? null : _query, _bandParam, c.Query("after")));
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _list = result.Value;
        var themes = await c.Run(readThemes, default);
        if (!themes.Ok) { c.Fail(themes.Error!); return; }
        _themes = themes.Value;
    }

    private string Address(Guid? theme, string? kind, string? band, string? after = null)
    {
        var parts = new List<string>(5);
        if (_query.Length > 0) parts.Add("q=" + Uri.EscapeDataString(_query));
        if (theme is { } t) parts.Add("theme=" + t.ToString("D"));
        if (kind is not null) parts.Add("kind=" + kind);
        if (band is not null) parts.Add("band=" + band);
        if (after is not null) parts.Add("after=" + after);
        return parts.Count == 0 ? "/" : "?" + string.Join('&', parts);
    }

    public override void Define(PageBody page)
    {
        page.Title("sammlung.title").Sub("sammlung.sub");
        var band = _bandParam ?? _list.Band;
        var filtered = _query.Length > 0 || _theme is not null || _kind is not null || _bandParam is not null;
        List<(string, string)> keep = [];
        if (_theme is { } th) keep.Add(("theme", th.ToString("D")));
        if (_kind is not null) keep.Add(("kind", _kind));
        if (_bandParam is not null) keep.Add(("band", _bandParam));
        var themeChips = new List<Chip> { new(Address(null, _kind, _bandParam), "sammlung.all_themes", On: _theme is null) };
        foreach (var t in _themes) themeChips.Add(new Chip(Address(t.Id, _kind, _bandParam), t.Key is { } key ? "theme." + key : null, On: _theme == t.Id, Text: t.Key is null ? t.Name : null));
        var kindChips = new List<Chip> { new(Address(_theme, null, _bandParam), "sammlung.all_kinds", On: _kind is null) };
        foreach (var k in KitaWords.Kinds) kindChips.Add(new Chip(Address(_theme, k, _bandParam), EntryWords.Kind(k), On: _kind == k));
        var bandChips = KitaWords.Bands.Select(b => new Chip(Address(_theme, _kind, b), "band." + b, On: band == b)).ToArray();
        page.Add(new El(Tag.Div,
            new Chips("sammlung.themes", [.. themeChips]),
            new Chips("sammlung.kinds", [.. kindChips]),
            new Chips("sammlung.bands", bandChips),
            new Toolbar("sammlung.search", "/") { SearchValue = _query, SearchPlaceholderKey = "sammlung.search", Keep = keep }).Class("filter-rows"));
        if (_list.Entries.Items.Count == 0)
        {
            page.Add(filtered
                ? new EmptyState(Ic.Search, "sammlung.none.title", "sammlung.none.text")
                : new EmptyState(Ic.Book, "sammlung.empty.title", _canWrite ? "sammlung.empty.text" : "sammlung.empty.read_only", _canWrite ? "/entries/new" : null, "entry.new"));
            return;
        }
        page.Add(new El(Tag.Div, [.. _list.Entries.Items.Select(e => (IComponent)new EntryCard(e))]).Class("entry-grid"));
        page.Add(new Pager(_list.Entries.Next is { } next ? Address(_theme, _kind, _bandParam, next) : null));
        if (_canWrite) page.Add(new ActionBar(null, null, new LinkButton("/entries/new", "entry.new", ButtonKind.Primary) { IconName = Ic.Plus }) { Pill = true });
    }
}
