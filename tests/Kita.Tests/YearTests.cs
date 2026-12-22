using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Base.Accounts;
using Base.Core;
using Base.Service;
using Kita.Entries;
using Kita.Year;
using Microsoft.Extensions.DependencyInjection;

namespace Kita.Tests;

/// <summary>The year and the themes: only the person's own, a delete keeps the entries, the built-in themes keep their names, and the page of the year. All content is made up.</summary>
public class YearTests
{
    private static async Task<Result<TOut>> As<TIn, TOut>(AppKit kit, string token, Func<IServiceProvider, Service<TIn, TOut>> pick, TIn input)
    {
        await using var scope = kit.App.Services.CreateAsyncScope();
        var request = scope.ServiceProvider.GetRequiredService<RequestScope>();
        Assert.NotNull(await request.ResolveCallerAsync(token, default));
        return await request.Run(pick(scope.ServiceProvider), input, default);
    }

    private static async Task<(bool Ok, string Text)> Tool(AppKit kit, string bearer, string name, object arguments)
    {
        var body = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name, arguments } });
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/mcp/v1") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        request.Headers.Accept.ParseAdd("application/json");
        var answer = JsonNode.Parse(await (await kit.Client.SendAsync(request)).Content.ReadAsStringAsync())!;
        if (answer["result"] is not { } result) return (false, answer.ToJsonString());
        return (result["isError"]?.GetValue<bool>() != true, string.Join('\n', result["content"]!.AsArray().Select(c => c!["text"]?.GetValue<string>())));
    }

    private static async Task<(string Session, string Bearer, Guid Id)> ToolPerson(AppKit kit, string name)
    {
        var person = await kit.AddPersonAsync(name, "member");
        var bearer = AccessTokenStore.NewToken();
        await kit.ExecAsync("insert into access_tokens (id, user_id, name, hash, read_only, created_at, created_by, expires_at) values ($1, $2, 'test', $3, false, now(), $2, now() + interval '1 day')",
            Ids.New(), person.Id, AccessTokenStore.Hash(bearer));
        await kit.ExecAsync("insert into freed_tools (user_id, tool, mode, freed_at) select $1, t, 'do_and_tell', now() from unnest(array['add_theme','update_theme','delete_theme']) t", person.Id);
        return (person.Token, bearer, person.Id);
    }

    private static Task<Result<Guid>> Theme(AppKit kit, string session, string name, params int[] months) =>
        As(kit, session, p => p.GetRequiredService<AddTheme>(), new NewTheme(name, Months: months));

    private static async Task<string> Page(AppKit kit, string url, string token)
    {
        var response = await kit.Client.SendAsync(kit.Get(url, token));
        response.EnsureSuccessStatusCode();
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private static async Task<HttpResponseMessage> Post(AppKit kit, string session, string url, params (string Name, string Value)[] fields)
    {
        await using var scope = kit.App.Services.CreateAsyncScope();
        var caller = (await scope.ServiceProvider.GetRequiredService<RequestScope>().ResolveCallerAsync(session, default))!;
        var request = kit.Get(url, session);
        request.Method = HttpMethod.Post;
        request.Content = new FormUrlEncodedContent([new("_token", caller.FormToken), .. fields.Select(f => new KeyValuePair<string, string>(f.Name, f.Value))]);
        request.Headers.Add("Origin", "http://localhost");
        return await kit.Client.SendAsync(request);
    }

    [Fact]
    public async Task Another_persons_theme_is_never_read_changed_or_deleted()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await ToolPerson(kit, "Owner");
        var other = await ToolPerson(kit, "Other");
        var theme = (await Theme(kit, owner.Session, "Waldtiere", 10)).Value;

        Assert.DoesNotContain("Waldtiere", await Page(kit, "/jahr", other.Session));
        Assert.DoesNotContain("Waldtiere", await Page(kit, "/jahr/themen", other.Session));
        Assert.DoesNotContain((await As(kit, other.Session, p => p.GetRequiredService<ReadThemesCounted>(), new None())).Value, t => t.Id == theme);
        foreach (var url in new[] { $"/jahr/themen/{theme:D}", $"/jahr/themen/{theme:D}/delete" })
            Assert.Equal(HttpStatusCode.NotFound, (await kit.Client.SendAsync(kit.Get(url, other.Session))).StatusCode);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<UpdateTheme>(), new ThemeUpdate(theme, "Fremd"))).Ok);
        Assert.Equal(ErrorKind.NotFound, (await As(kit, other.Session, p => p.GetRequiredService<DeleteTheme>(), theme)).Error!.Kind);
        Assert.False((await Tool(kit, other.Bearer, "update_theme", new { id = theme, name = "Fremd" })).Ok);
        Assert.False((await Tool(kit, other.Bearer, "delete_theme", new { id = theme })).Ok);
        var listed = await Tool(kit, other.Bearer, "list_themes", new { });
        Assert.True(listed.Ok, listed.Text);
        Assert.DoesNotContain("Waldtiere", listed.Text);
        Assert.Equal(1, await kit.ScalarAsync("select count(*) from kt_themes where name = 'Waldtiere'"));
    }

    [Fact]
    public async Task A_deleted_theme_keeps_its_entries_and_a_restore_gives_it_back_to_them()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await ToolPerson(kit, "Owner");
        var theme = (await Theme(kit, owner.Session, "Waldtiere", 10)).Value;
        var entry = (await As(kit, owner.Session, p => p.GetRequiredService<CreateEntry>(), new EntryInput("offer", "Igel bauen", theme.ToString("D")))).Value;

        // a token cannot delete a theme without the person's approval
        Assert.False((await Tool(kit, owner.Bearer, "delete_theme", new { id = theme })).Ok);
        var question = await Page(kit, $"/jahr/themen/{theme:D}/delete", owner.Session);
        Assert.Contains("Seine Einträge bleiben", question);
        Assert.Equal(HttpStatusCode.SeeOther, (await Post(kit, owner.Session, $"/jahr/themen/{theme:D}/delete")).StatusCode);
        Assert.Equal(0, await kit.ScalarAsync("select count(*) from kt_themes where name = 'Waldtiere'"));
        Assert.Equal(1, await kit.ScalarAsync("select count(*) from kt_entries where title = 'Igel bauen' and theme_id is null and deleted_at is null"));

        var archived = JsonSerializer.Serialize(new { Name = "Waldtiere", Season = (string?)null, Months = new[] { 10 }, Colour = 3, Ritual = false, Entries = new[] { entry }, Weeks = Array.Empty<Guid>() });
        Assert.True((await As(kit, owner.Session, p => p.GetRequiredService<RestoreDeletedTheme>(), new AiArchived("theme", theme.ToString("D"), archived))).Ok);
        Assert.Equal(1, await kit.ScalarAsync("select count(*) from kt_entries e join kt_themes t on t.id = e.theme_id where t.name = 'Waldtiere'"));
    }

    [Fact]
    public async Task A_built_in_theme_keeps_its_name_and_stays_while_months_and_colour_change()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await ToolPerson(kit, "Owner");
        var autumn = (await As(kit, owner.Session, p => p.GetRequiredService<ReadThemes>(), new None())).Value.Single(t => t.Key == "autumn").Id;

        Assert.Equal("theme.builtin", (await As(kit, owner.Session, p => p.GetRequiredService<UpdateTheme>(), new ThemeUpdate(autumn, "Laubzeit"))).Error!.Code);
        Assert.Equal("theme.builtin", (await As(kit, owner.Session, p => p.GetRequiredService<DeleteTheme>(), autumn)).Error!.Code);
        Assert.Equal(HttpStatusCode.SeeOther, (await Post(kit, owner.Session, $"/jahr/themen/{autumn:D}", ("colour", "7"), ("month_11", "1"), ("month_12", "1"))).StatusCode);
        Assert.Equal(1, await kit.ScalarAsync("select count(*) from kt_themes where key = 'autumn' and name = 'Herbst' and colour = 7 and months = '{11,12}'"));
    }

    [Fact]
    public async Task A_theme_is_made_and_changed_on_its_pages_and_stands_in_its_months_of_the_year()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        Assert.Equal(HttpStatusCode.SeeOther, (await Post(kit, owner.Token, "/jahr/themen/new", ("name", "Laternenfest"), ("colour", "2"), ("month_11", "1"))).StatusCode);
        var html = await Page(kit, "/jahr", owner.Token);
        Assert.Contains("Laternenfest", html);
        // September first, August last
        Assert.True(html.IndexOf("September", StringComparison.Ordinal) < html.IndexOf("Januar", StringComparison.Ordinal));
        Assert.True(html.IndexOf("Januar", StringComparison.Ordinal) < html.IndexOf("August", StringComparison.Ordinal));
        Assert.Contains("autofocus", html);

        var empty = await Post(kit, owner.Token, "/jahr/themen/new", ("name", ""), ("colour", "2"));
        Assert.NotEqual(HttpStatusCode.SeeOther, empty.StatusCode);
    }
}
