using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Base.Accounts;
using Base.Core;
using Base.Service;
using Kita.Entries;
using Kita.Weeks;
using Microsoft.Extensions.DependencyInjection;

namespace Kita.Tests;

/// <summary>Weeks and templates: only the person's own, the limits, the dates, the Undo, a GET that writes nothing, and the pages' posts. All content is made up.</summary>
public partial class WeekTests
{
    private static readonly DateOnly Monday = new(2026, 9, 7);
    private static readonly DateOnly Other = new(2026, 9, 14);

    private static async Task<Result<TOut>> As<TIn, TOut>(AppKit kit, string token, Func<IServiceProvider, Service<TIn, TOut>> pick, TIn input)
    {
        await using var scope = kit.App.Services.CreateAsyncScope();
        var request = scope.ServiceProvider.GetRequiredService<RequestScope>();
        Assert.NotNull(await request.ResolveCallerAsync(token, default));
        return await request.Run(pick(scope.ServiceProvider), input, default);
    }

    private static async Task<Guid> Entry(AppKit kit, string token, string title) =>
        (await As(kit, token, p => p.GetRequiredService<CreateEntry>(), new EntryInput("fingergame", title, Form: "finger", Notes: "Geheimnotiz Zebrafink", Lines: "Eins | zwei"))).Value;

    private static Task<Result<WeekDone>> Plan(AppKit kit, string token, PlanInput input) => As(kit, token, p => p.GetRequiredService<PlanItem>(), input);

    private static async Task<WeekAnswer> Read(AppKit kit, string token, DateOnly? week = null) => (await As(kit, token, p => p.GetRequiredService<ReadWeek>(), new WeekQuery(week ?? Monday))).Value;

    private static async Task<WeekDone> Free(AppKit kit, string token, string text, int day = 1, string group = "circle", DateOnly? week = null)
    {
        var result = await Plan(kit, token, new PlanInput(day, group, week ?? Monday, Text: text));
        Assert.True(result.Ok, result.Error?.Code);
        return result.Value;
    }

    private static string[] Circle(WeekAnswer w, int day = 1) => [.. w.Days[day - 1].Circle.Select(i => i.Title)];

    private static async Task<(Guid Id, string Session, string Bearer)> ToolPerson(AppKit kit, string name)
    {
        var person = await kit.AddPersonAsync(name, "member");
        var bearer = AccessTokenStore.NewToken();
        await kit.ExecAsync("insert into access_tokens (id, user_id, name, hash, read_only, created_at, created_by, expires_at) values ($1, $2, 'test', $3, false, now(), $2, now() + interval '1 day')",
            Ids.New(), person.Id, AccessTokenStore.Hash(bearer));
        await kit.ExecAsync("insert into freed_tools (user_id, tool, mode, freed_at) select $1, t, 'do_and_tell', now() from unnest(array['plan_item','move_item','remove_item','set_week_theme','save_template','fill_from_template','copy_week']) t", person.Id);
        await kit.ExecAsync("insert into freed_tools (user_id, tool, mode, freed_at) values ($1, 'undo_week_change', 'free', now())", person.Id);
        return (person.Id, person.Token, bearer);
    }

    private static async Task<(bool Ok, string Text)> Tool(AppKit kit, string bearer, string name, object arguments)
    {
        var body = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name, arguments } });
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/mcp/v1") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        request.Headers.Accept.ParseAdd("application/json");
        var response = await kit.Client.SendAsync(request);
        var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        if (answer["result"] is not { } result) return (false, answer.ToJsonString());
        var text = result["content"]?[0]?["text"]?.GetValue<string>() ?? "";
        return (result["isError"]?.GetValue<bool>() != true, text);
    }

    [Fact]
    public async Task Another_person_never_reads_or_changes_a_week_or_a_template()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await ToolPerson(kit, "Owner");
        var other = await ToolPerson(kit, "Other");
        var entry = await Entry(kit, owner.Session, "Fünf Frösche");
        var planned = (await Plan(kit, owner.Session, new PlanInput(1, "circle", Monday, entry))).Value;
        var template = (await As(kit, owner.Session, p => p.GetRequiredService<SaveTemplate>(), new TemplateInput("Teichwoche", Monday))).Value;
        var item = planned.Item!.Value;
        await As(kit, owner.Session, p => p.GetRequiredService<SetWeekTheme>(), new ThemeInput(Monday, Title: "Frösche"));
        var theme = ThemeSeed.IdOf(owner.Id, "autumn");

        // read: an empty week, no template, and nothing of the owner in the answer
        var seen = await Read(kit, other.Session);
        Assert.Null(seen.Id);
        Assert.True(seen.Empty);
        Assert.Empty(seen.Templates);
        var told = await Tool(kit, other.Bearer, "read_week", new { week = "2026-09-07" });
        Assert.True(told.Ok, told.Text);
        Assert.DoesNotContain("Frösche", told.Text);
        Assert.DoesNotContain("Teichwoche", told.Text);

        // change: through the services (the pages use the same) and through the tools, naming the owner's things
        Assert.False((await Plan(kit, other.Session, new PlanInput(1, "circle", Monday, entry))).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<MoveItem>(), new MoveInput(item, Day: 2))).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<RemoveItem>(), new RemoveInput(item))).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<FillFromTemplate>(), new FillInput(template.Id, Monday, true))).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<SetWeekTheme>(), new ThemeInput(Monday, theme.ToString("D")))).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<CopyWeek>(), new CopyInput(Other, Monday))).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<SaveTemplate>(), new TemplateInput("Fremd", Monday))).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<UndoWeek>(), new UndoInput(planned.Id, planned.Rev + 1))).Ok);
        foreach (var (tool, arguments) in new (string, object)[]
        {
            ("plan_item", new { day = 1, group = "circle", week = "2026-09-07", entry }),
            ("move_item", new { item, day = 2 }),
            ("remove_item", new { item }),
            ("fill_from_template", new { template = template.Id, week = "2026-09-07", add = true }),
            ("set_week_theme", new { week = "2026-09-07", theme = theme.ToString("D") }),
            ("copy_week", new { from = "2026-09-07", to = "2026-09-14" }),
            ("undo_week_change", new { id = planned.Id }),
            ("undo_week_change", new { id = template.Id }),
        })
        {
            var (ok, text) = await Tool(kit, other.Bearer, tool, arguments);
            Assert.False(ok, tool + ": " + text);
        }

        var after = await Read(kit, owner.Session);
        Assert.Equal(["Fünf Frösche"], Circle(after));
        Assert.Equal("Frösche", after.Title);
        Assert.Single(after.Templates);
        Assert.True((await Read(kit, other.Session)).Empty);
        Assert.Equal(0, await kit.ScalarAsync($"select count(*) from kt_week_items where user_id = '{other.Id}'"));
    }

    [Fact]
    public async Task The_tools_plan_undo_and_never_tell_a_note()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await ToolPerson(kit, "Owner");
        var entry = await Entry(kit, owner.Session, "Fünf Frösche");
        var made = await Tool(kit, owner.Bearer, "plan_item", new { day = 2, group = "circle", week = "2026-09-09", entry });
        Assert.True(made.Ok, made.Text);
        var id = JsonNode.Parse(made.Text)!["id"]!.GetValue<Guid>();
        var read = await Tool(kit, owner.Bearer, "read_week", new { week = "2026-09-07" });
        Assert.Contains("Fünf Frösche", read.Text);
        Assert.DoesNotContain("Zebrafink", read.Text);
        var undone = await Tool(kit, owner.Bearer, "undo_week_change", new { id });
        Assert.True(undone.Ok, undone.Text);
        Assert.True((await Read(kit, owner.Session)).Empty);

        // what a person did last is not for the AI's undo
        await Tool(kit, owner.Bearer, "plan_item", new { day = 1, group = "offer", week = "2026-09-07", text = "Spaziergang" });
        await Free(kit, owner.Session, "Von Hand");
        Assert.False((await Tool(kit, owner.Bearer, "undo_week_change", new { id })).Ok);
        Assert.Equal(["Von Hand"], Circle(await Read(kit, owner.Session)));
    }

    [Fact]
    public async Task A_day_takes_so_many_lines_and_a_text_so_many_characters()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        for (var i = 0; i < WeekRules.MaxCircle; i++) await Free(kit, owner.Token, "Kreis " + i);
        for (var i = 0; i < WeekRules.MaxOffers; i++) await Free(kit, owner.Token, "Angebot " + i, group: "offer");
        Assert.Equal("week.full", (await Plan(kit, owner.Token, new PlanInput(1, "circle", Monday, Text: "zu viel"))).Error!.Code);
        Assert.Equal("week.full", (await Plan(kit, owner.Token, new PlanInput(1, "offer", Monday, Text: "zu viel"))).Error!.Code);
        var elsewhere = await Free(kit, owner.Token, "Dienstag", day: 2);
        Assert.Equal("week.full", (await As(kit, owner.Token, p => p.GetRequiredService<MoveItem>(), new MoveInput(elsewhere.Item!.Value, Day: 1))).Error!.Code);

        Assert.False((await Plan(kit, owner.Token, new PlanInput(6, "circle", Monday, Text: "Samstag"))).Ok);
        Assert.False((await Plan(kit, owner.Token, new PlanInput(1, "lunch", Monday, Text: "x"))).Ok);
        Assert.False((await Plan(kit, owner.Token, new PlanInput(3, "circle", Monday, Text: new string('a', WeekRules.MaxText + 1)))).Ok);
        Assert.False((await Plan(kit, owner.Token, new PlanInput(3, "circle", Monday))).Ok);
        Assert.False((await Plan(kit, owner.Token, new PlanInput(3, "circle", new DateOnly(1800, 1, 6), Text: "x"))).Ok);

        // adding a template to a full day adds nothing at all
        await Free(kit, owner.Token, "Voll", week: Other);
        var template = (await As(kit, owner.Token, p => p.GetRequiredService<SaveTemplate>(), new TemplateInput("Klein", Other))).Value;
        Assert.Equal("week.full", (await As(kit, owner.Token, p => p.GetRequiredService<FillFromTemplate>(), new FillInput(template.Id, Monday, true))).Error!.Code);
        Assert.Equal(WeekRules.MaxCircle + WeekRules.MaxOffers + 1, (await Read(kit, owner.Token)).Days.Sum(d => d.Circle.Count + d.Offers.Count));
    }

    [Fact]
    public async Task Lines_move_and_a_filled_week_is_only_added_to_with_a_yes()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        await Free(kit, owner.Token, "A");
        await Free(kit, owner.Token, "B");
        var c = await Free(kit, owner.Token, "C");
        Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<MoveItem>(), new MoveInput(c.Item!.Value, Position: 1))).Ok);
        Assert.Equal(["C", "A", "B"], Circle(await Read(kit, owner.Token)));
        Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<MoveItem>(), new MoveInput(c.Item.Value, Day: 3, Group: "offer"))).Ok);
        var w = await Read(kit, owner.Token);
        Assert.Equal(["A", "B"], Circle(w));
        Assert.Equal([1, 2], w.Days[0].Circle.Select(i => i.Position));
        Assert.Equal("C", w.Days[2].Offers.Single().Title);
        Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<RemoveItem>(), new RemoveInput(w.Days[0].Circle[0].Id))).Ok);
        Assert.Equal([1], (await Read(kit, owner.Token)).Days[0].Circle.Select(i => i.Position));

        await Free(kit, owner.Token, "Ziel", week: Other);
        Assert.Equal("week.filled", (await As(kit, owner.Token, (IServiceProvider p) => p.GetRequiredService<CopyWeek>(), new CopyInput(Other, Monday))).Error!.Code);
        Assert.True((await As(kit, owner.Token, (IServiceProvider p) => p.GetRequiredService<CopyWeek>(), new CopyInput(Other, Monday, true))).Ok);
        Assert.Equal(["Ziel", "B"], Circle(await Read(kit, owner.Token, Other)));
        Assert.Equal("week.empty", (await As(kit, owner.Token, (IServiceProvider p) => p.GetRequiredService<CopyWeek>(), new CopyInput(Monday, new DateOnly(2030, 1, 7)))).Error!.Code);
    }

    [Fact]
    public async Task Undo_takes_back_exactly_the_change_and_never_a_later_one()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        Task<Result<None>> Undo(WeekDone d) => As(kit, owner.Token, p => p.GetRequiredService<UndoWeek>(), new UndoInput(d.Id, d.Rev));

        var first = await Free(kit, owner.Token, "A");
        var second = await Free(kit, owner.Token, "B");
        Assert.False((await Undo(first)).Ok);
        Assert.True((await Undo(second)).Ok);
        Assert.Equal(["A"], Circle(await Read(kit, owner.Token)));
        Assert.False((await Undo(second)).Ok);

        var removed = (await As(kit, owner.Token, p => p.GetRequiredService<RemoveItem>(), new RemoveInput(first.Item!.Value))).Value;
        Assert.True((await Undo(removed)).Ok);
        Assert.Equal(["A"], Circle(await Read(kit, owner.Token)));

        var themed = (await As(kit, owner.Token, p => p.GetRequiredService<SetWeekTheme>(), new ThemeInput(Monday, ThemeSeed.IdOf(owner.Id, "autumn").ToString("D"), "Igel"))).Value;
        Assert.Equal("autumn", (await Read(kit, owner.Token)).Theme!.Builtin);
        Assert.True((await Undo(themed)).Ok);
        var back = await Read(kit, owner.Token);
        Assert.Null(back.Theme);
        Assert.Equal("", back.Title);

        var saved = (await As(kit, owner.Token, p => p.GetRequiredService<SaveTemplate>(), new TemplateInput("Muster", Monday))).Value;
        Assert.Single((await Read(kit, owner.Token)).Templates);
        Assert.True((await Undo(saved)).Ok);
        Assert.Empty((await Read(kit, owner.Token)).Templates);
    }

    [Fact]
    public async Task An_entry_in_the_bin_stays_readable_and_one_deleted_for_good_leaves_its_title()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        var entry = await Entry(kit, owner.Token, "Alter Titel");
        await Plan(kit, owner.Token, new PlanInput(1, "circle", Monday, entry));
        Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<ChangeEntry>(), new EntryChange(entry, new EntryInput("fingergame", "Neuer Titel", Form: "finger")))).Ok);
        Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<MoveToBin>(), entry)).Ok);
        var line = (await Read(kit, owner.Token)).Days[0].Circle.Single();
        Assert.True(line.InBin);
        Assert.Equal("Neuer Titel", line.Title);
        Assert.False((await Plan(kit, owner.Token, new PlanInput(2, "circle", Monday, entry))).Ok);

        Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<DeleteForever>(), entry)).Ok);
        line = (await Read(kit, owner.Token)).Days[0].Circle.Single();
        Assert.Null(line.Entry);
        Assert.False(line.InBin);
        Assert.Equal("Neuer Titel", line.Title);

        // the person goes: entries, weeks and lines go with them
        await Plan(kit, owner.Token, new PlanInput(2, "circle", Monday, await Entry(kit, owner.Token, "Noch einer")));
        await kit.ExecAsync("delete from users where id = $1", owner.Id);
        Assert.Equal(0, await kit.ScalarAsync("select count(*) from kt_week_items"));
    }

    [Theory]
    [InlineData("2026-09-07", "2026-09-07")]      // a Monday
    [InlineData("2026-09-13", "2026-09-07")]      // a Sunday belongs to the week before
    [InlineData("2026-12-31", "2026-12-28")]
    [InlineData("2027-01-01", "2026-12-28")]      // a week over the change of year
    [InlineData("2027-01-04", "2027-01-04")]
    public void A_week_is_named_by_its_Monday(string day, string monday) => Assert.Equal(DateOnly.Parse(monday), WeekRules.MondayOf(DateOnly.Parse(day)));

    [Theory]
    [InlineData("2026-03-29T21:30:00Z", "2026-03-29")]      // summer time began that day: Berlin is two hours ahead, still Sunday
    [InlineData("2026-03-29T22:30:00Z", "2026-03-30")]
    [InlineData("2026-10-25T22:30:00Z", "2026-10-25")]      // back to winter time: one hour ahead again
    [InlineData("2026-10-25T23:30:00Z", "2026-10-26")]
    [InlineData("2026-12-31T23:30:00Z", "2027-01-01")]
    public void Today_is_the_date_in_the_persons_zone(string instant, string date) =>
        Assert.Equal(DateOnly.Parse(date), WeekRules.Today(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")));

    [Fact]
    public async Task A_get_writes_nothing()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        var entry = await Entry(kit, owner.Token, "Fünf Frösche");
        const string Rows = "select (select count(*) from kt_weeks) * 1000000 + (select count(*) from kt_week_items) * 1000 + (select count(*) from kt_themes)";
        var before = await kit.ScalarAsync(Rows);
        foreach (var url in new[] { "/week", "/week?w=2026-09-07", "/week/2026-09-09/1", "/week/2026-09-09/theme", "/week/2026-09-09/fill", "/week/2026-09-09/template", "/week/2026-09-09/copy", $"/entries/{entry}/week", $"/entries/{entry}" })
        {
            var response = await kit.Client.SendAsync(kit.Get(url, owner.Token));
            Assert.True(response.StatusCode == HttpStatusCode.OK, url + " " + (int)response.StatusCode);
        }
        Assert.Equal(before, await kit.ScalarAsync(Rows));
        Assert.Equal(HttpStatusCode.NotFound, (await kit.Client.SendAsync(kit.Get("/week/nonsense/1", owner.Token))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await kit.Client.SendAsync(kit.Get("/week/2026-09-07/6", owner.Token))).StatusCode);
    }

    [Fact]
    public async Task A_day_page_keeps_its_budget_with_full_lists()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "admin");
        await kit.SeedAsync("budget-seed.sql", owner.Id);
        for (var i = 0; i < WeekRules.MaxCircle; i++) await Free(kit, owner.Token, "Kreis " + i);
        for (var i = 0; i < WeekRules.MaxOffers; i++) await Free(kit, owner.Token, "Angebot " + i, group: "offer");
        foreach (var url in new[] { "/week?w=2026-09-07", "/week/2026-09-07/1" })
        {
            var response = await kit.Client.SendAsync(kit.Get(url, owner.Token));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var counts = Regex.Match(response.Headers.GetValues("X-Base-Counts").Single(), @"calls=(\d+), trips=(\d+), statements=\d+, bytes=(\d+)");
            Assert.True(int.Parse(counts.Groups[1].Value) <= 3, url + " calls " + counts.Groups[1].Value);
            Assert.True(int.Parse(counts.Groups[2].Value) <= 4, url + " trips " + counts.Groups[2].Value);
            Assert.True(int.Parse(counts.Groups[3].Value) <= 100_000, url + " bytes " + counts.Groups[3].Value);
        }
    }

    [GeneratedRegex("name=\"_token\" value=\"([^\"]+)\"")]
    private static partial Regex Token();

    private static async Task<HttpResponseMessage> Post(AppKit kit, string session, string url, params (string Name, string Value)[] fields)
    {
        var page = await (await kit.Client.SendAsync(kit.Get("/week/2026-09-07/1", session))).Content.ReadAsStringAsync();
        var request = kit.Get(url, session);
        request.Method = HttpMethod.Post;
        request.Content = new FormUrlEncodedContent(fields.Append(("_token", Token().Match(page).Groups[1].Value)).Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2)));
        request.Headers.Add("Origin", "http://localhost");
        return await kit.Client.SendAsync(request);
    }

    [Fact]
    public async Task The_pages_plan_move_and_remove_by_posting()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        var entry = await Entry(kit, owner.Token, "Fünf Frösche");
        await Free(kit, owner.Token, "Erst");

        var added = await Post(kit, owner.Token, $"/entries/{entry}/week", ("week", "2026-09-07"), ("day", "1"), ("group", "circle"));
        Assert.Equal(HttpStatusCode.SeeOther, added.StatusCode);
        var line = (await Read(kit, owner.Token)).Days[0].Circle[1];
        Assert.Equal("Fünf Frösche", line.Title);

        Assert.Equal(HttpStatusCode.SeeOther, (await Post(kit, owner.Token, "/week/2026-09-07/1", ("do", "move"), ("item", line.Id.ToString()), ("position", "1"))).StatusCode);
        Assert.Equal(["Fünf Frösche", "Erst"], Circle(await Read(kit, owner.Token)));
        Assert.Equal(HttpStatusCode.SeeOther, (await Post(kit, owner.Token, "/week/2026-09-07/1", ("do", "remove"), ("item", line.Id.ToString()))).StatusCode);
        Assert.Equal(["Erst"], Circle(await Read(kit, owner.Token)));
        Assert.Equal(HttpStatusCode.SeeOther, (await Post(kit, owner.Token, "/week/2026-09-07/1", ("do", "text"), ("group", "offer"), ("text", "Spaziergang"))).StatusCode);
        var done = (await Read(kit, owner.Token)).Id!.Value;
        var rev = await kit.ScalarAsync($"select rev::bigint from kt_weeks where id = '{done}'");
        Assert.Equal(HttpStatusCode.SeeOther, (await Post(kit, owner.Token, $"/week/{done}/undo/{rev}?next=%2Fweek", ("x", ""))).StatusCode);
        Assert.Empty((await Read(kit, owner.Token)).Days[0].Offers);
    }
}
