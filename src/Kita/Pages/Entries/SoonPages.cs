using Base.Ui;

namespace Kita.Entries;

/// <summary>An empty-state page for a place that is not built yet.</summary>
public abstract class SoonPage(string titleKey, string icon) : Page
{
    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override void Define(PageBody page)
    {
        page.Title(titleKey);
        page.Add(new EmptyState(icon, "soon.title", "soon.text"));
    }
}

[Page("/jahr", "kita.read")]
public sealed class JahrPage() : SoonPage("nav.jahr", Ic.Sun);

[Page("/ideen", "kita.read")]
public sealed class IdeenPage() : SoonPage("nav.ideen", "spark");
