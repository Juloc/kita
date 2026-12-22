using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web;
using Base.Web.Pages;
using Base.Web.Settings;
using Kita.Entries;

namespace Kita.Settings;

/// <summary>The settings: the base's appearance, the AI switch, and the group the person works with (<c>kita.group</c>), which preselects the age band of the collection and the ages of a new offer.</summary>
[Page("/settings", Permissions.Session, MaxBody = 4096)]
public sealed class SettingsPage(ReadGroup readGroup, ReadAiState readAi, SaveSettings save) : Page
{
    private string _group = "both";
    private AiState _ai = new(false, false, 0, 0);

    public override async ValueTask Load(PageContext c)
    {
        var group = await c.Run(readGroup, default);
        if (!group.Ok) { c.Fail(group.Error!); return; }
        _group = group.Value;
        var ai = await c.Run(readAi, default);
        if (!ai.Ok) { c.Fail(ai.Error!); return; }
        _ai = ai.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(save, new SaveSettingsInput([SettingChange.Text(KitaWords.GroupKey, form.Get("group"))]));
        return result.Ok ? PageResult.Redirect("/settings", "hint.settings_saved") : PageResult.From(result.Error!);
    }

    public override void Define(PageBody page)
    {
        page.Title("settings.title").Layout("narrow stack");
        page.Add(new SettingsAreas());
        page.Add(new AiCard(Form, _ai, "/settings"));
        page.Add(new Card("settings.group",
            new Form("/settings", new FormSelect("group", "settings.group", Form, [.. KitaWords.Groups.Select(g => new Choice(g, "group." + g))], _group).Hint("settings.group_hint")) { Id = "group-settings" }));
        page.Add(new ActionBar(null, null, new LinkButton("/settings", "common.cancel", ButtonKind.Quiet) { IconName = Ic.X }, new Button("common.save") { FormId = "group-settings", IconName = Ic.Check }) { Pill = true, ShowOnChangeOf = "group-settings" });
    }
}
