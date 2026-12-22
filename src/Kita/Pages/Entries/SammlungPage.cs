using System.Globalization;
using Base.Core;
using Base.Ui;

namespace Kita.Entries;

/// <summary>
/// The collection (the home page). It starts with the themes and the entries changed last. A theme, a filter or a search shows the entries: as tiles or as a table, filtered by several themes, kinds and ages at once,
/// all of it in the address, so it works without script.
/// </summary>
[Page("/", "kita.read")]
public sealed class SammlungPage(ReadCollection collection, ListEntries list, ReadThemes readThemes, Settings.ReadGroup readGroup) : Page
{
    private Collection _start = new([], []);
    private Page<EntryRow> _list = new([], null);
    private IReadOnlyList<ThemeRow> _themes = [];
    private Guid[] _themeFilter = [];
    private string[] _kinds = [], _bands = [];
    private string _query = "", _view = "cards", _sort = "changed", _here = "/";
    private string? _group;
    private bool _desc = true, _listing, _canWrite;

    public override async ValueTask Load(PageContext c)
    {
        _canWrite = c.Allows("kita.write");
        _here = c.Here;
        _query = (c.Query("q") ?? "").Trim();
        if (_query.Length > KitaWords.MaxSearch) _query = _query[..KitaWords.MaxSearch];
        _themeFilter = [.. c.QueryAll("theme").Select(x => Guid.TryParse(x, out var g) ? g : (Guid?)null).OfType<Guid>().Distinct().Take(100)];
        _kinds = [.. c.QueryAll("kind").Where(k => KitaWords.Kinds.Contains(k)).Distinct()];
        _bands = [.. c.QueryAll("band").Where(b => KitaWords.Bands.Contains(b)).Distinct()];
        var view = c.Query("view");
        _view = view == "table" ? "table" : "cards";
        (_sort, _desc) = TableSort.Parse(c.Query("sort"), c.Query("dir"), ["title", "kind", "theme", "age"], "changed", true);
        _listing = view is not null || _query.Length > 0 || _themeFilter.Length > 0 || _kinds.Length > 0 || _bands.Length > 0 || c.Query("after") is not null || _sort != "changed";

        if (!_listing)
        {
            var start = await c.Run(collection, default);
            if (!start.Ok) { c.Fail(start.Error!); return; }
            (_start, _themes) = (start.Value, start.Value.Themes);
            var group = await c.Run(readGroup, default);
            _group = group.Ok && group.Value is "krippe" or "kindergarten" ? group.Value : null;
            return;
        }
        var result = await c.Run(list, new EntryFilter(_themeFilter, _kinds, _bands, _query, _sort, _desc, c.Query("after")));
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _list = result.Value;
        var themes = await c.Run(readThemes, default);
        if (!themes.Ok) { c.Fail(themes.Error!); return; }
        _themes = themes.Value;
    }

    // the address of this list without the sort and the place to go on from
    private string Address(string view, string? after = null, bool sorted = true)
    {
        var parts = new List<string> { "view=" + view };
        if (_query.Length > 0) parts.Add("q=" + Uri.EscapeDataString(_query));
        parts.AddRange(_themeFilter.Select(t => "theme=" + t.ToString("D")));
        parts.AddRange(_kinds.Select(k => "kind=" + k));
        parts.AddRange(_bands.Select(b => "band=" + b));
        if (sorted && _sort != "changed") parts.Add("sort=" + _sort + "&dir=" + (_desc ? "desc" : "asc"));
        if (after is not null) parts.Add("after=" + after);
        return "/?" + string.Join('&', parts);
    }

    private FilterBar Filters()
    {
        var themes = _themes.Select(t => t.Key is { } key
            ? new CheckRow(t.Id.ToString("D"), "theme." + key, _themeFilter.Contains(t.Id))
            : new CheckRow(t.Id.ToString("D"), null, _themeFilter.Contains(t.Id), Text: t.Name)).ToArray();
        List<(string, string)> keep = [];
        if (_listing)
        {
            keep.Add(("view", _view));
            if (_sort != "changed") { keep.Add(("sort", _sort)); keep.Add(("dir", _desc ? "desc" : "asc")); }
        }
        return new FilterBar("sammlung.filters", "/",
        [
            FilterItem.Multi("theme", "sammlung.theme", themes),
            FilterItem.Multi("kind", "sammlung.kind", [.. KitaWords.Kinds.Select(k => new CheckRow(k, EntryWords.Kind(k), _kinds.Contains(k)))]),
            FilterItem.Multi("band", "sammlung.age", [.. KitaWords.Bands.Select(b => new CheckRow(b, "band." + b, _bands.Contains(b)))]),
        ]) { SearchValue = _query, SearchPlaceholderKey = "sammlung.search", Keep = keep };
    }

    public override void Define(PageBody page)
    {
        page.Title("sammlung.title");
        page.Add(Filters());
        if (!_listing) Start(page);
        else Listing(page);
        if (_canWrite) page.Add(new ActionBar(null, null, new LinkButton("/entries/new", "entry.new", ButtonKind.Primary) { IconName = Ic.Plus }) { Pill = true });
    }

    private void Start(PageBody page)
    {
        page.Add(new ThemeTiles(_themes, _group));
        if (_start.Recent.Count == 0)
        {
            page.Add(new EmptyState(Ic.Book, "sammlung.empty.title", _canWrite ? "sammlung.empty.text" : "sammlung.empty.read_only", _canWrite ? "/entries/new" : null, "entry.new"));
            return;
        }
        page.Add(new EntryTiles(_start.Recent, _canWrite, _here) { TitleKey = "sammlung.recent", AllHref = "/?view=cards" });
    }

    private void Listing(PageBody page)
    {
        page.Add(new Capsule("sammlung.view",
            new NavLink(Address("cards"), "sammlung.cards", _view == "cards", Ic.Grid),
            new NavLink(Address("table"), "sammlung.table", _view == "table", Ic.List)));
        if (_list.Items.Count == 0)
        {
            page.Add(new EmptyState(Ic.Search, "sammlung.none.title", "sammlung.none.text"));
            return;
        }
        var next = _list.Next is { } n ? Address(_view, n) : null;
        if (_view == "cards")
        {
            page.Add(new EntryTiles(_list.Items, _canWrite, _here));
            page.Add(new Pager(next));
            return;
        }
        page.Add(new Table<EntryRow>(_list.Items,
        [
            new("entry.title", static (ref Html h, EntryRow e) => h.Text(e.Title)) { Link = static (ref Html h, EntryRow e) => h.SetUrl(Attr.Href, "/entries/", e.Id), SortKey = "title" },
            new("sammlung.kind", static (ref Html h, EntryRow e) => h.T(EntryWords.Kind(e.Kind))) { SortKey = "kind" },
            new("sammlung.theme", static (ref Html h, EntryRow e) => { if (e.ThemeName is not null) EntryWords.Theme(ref h, e); }) { SortKey = "theme" },
            new("sammlung.age", static (ref Html h, EntryRow e) => h.Text(EntryWords.Ages(e.AgeFrom, e.AgeTo))) { SortKey = "age" },
        ], "sammlung.none.title")
        { Explorer = true, LabelKey = "sammlung.title", Sort = new TableSort(_sort, _desc, Address("table", sorted: false)), Foot = new Pager(next) });
    }
}
