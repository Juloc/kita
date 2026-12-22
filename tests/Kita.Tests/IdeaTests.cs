using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Base.Core;
using Base.Service;
using Base.Web;
using Kita.Entries;
using Kita.Ideas;
using Kita.Weeks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kita.Tests;

/// <summary>Ideas: what goes to the AI, what comes back, and that nothing is stored without the person's save. The AI is a stand-in on this machine; all content is made up.</summary>
public class IdeaTests
{
    /// <summary>A stand-in for the hub's AI gateway: it keeps every request body and answers with <see cref="Answer"/>.</summary>
    private sealed class Hub : IAsyncDisposable
    {
        private WebApplication _app = null!;
        public string Answer { get; set; } = "";
        public List<string> Requests { get; } = [];

        public static async Task<Hub> StartAsync(AppKit kit)
        {
            var hub = new Hub();
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            hub._app = builder.Build();
            hub._app.MapPost("/api/ai/v1/chat", async (HttpContext ctx) =>
            {
                hub.Requests.Add(await new StreamReader(ctx.Request.Body).ReadToEndAsync());
                await ctx.Response.WriteAsJsonAsync(new { text = hub.Answer });
            });
            await hub._app.StartAsync();
            await kit.App.Services.GetRequiredService<HubKeyStore>().SaveAsync(hub._app.Urls.First(), null, "made-up-test-key");
            return hub;
        }

        public ValueTask DisposeAsync() => _app.DisposeAsync();
    }

    private static async Task<Result<TOut>> As<TIn, TOut>(AppKit kit, string token, Func<IServiceProvider, Service<TIn, TOut>> pick, TIn input)
    {
        await using var scope = kit.App.Services.CreateAsyncScope();
        var request = scope.ServiceProvider.GetRequiredService<RequestScope>();
        Assert.NotNull(await request.ResolveCallerAsync(token, default));
        return await request.Run(pick(scope.ServiceProvider), input, default);
    }

    private static async Task<(Guid Id, string Token)> Person(AppKit kit, string name)
    {
        var person = await kit.AddPersonAsync(name, "member");
        await kit.ExecAsync("insert into user_settings (user_id, key, value) values ($1, 'ai.enabled', 'true'::jsonb)", person.Id);
        return person;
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

    private static async Task<string> Ask(AppKit kit, string session, string kind, string theme, string words)
    {
        var response = await Post(kit, session, "/ideen", ("kind", kind), ("band", "kindergarten"), ("theme", theme), ("words", words));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static object Draft(string title = "Igelparcours", string kind = "movement", string summary = "Krabbeln wie ein Igel.", object? duration = null) =>
        new { kind, title, summary, duration = duration ?? 20, goal = "Bewegung", material = new[] { "Kissen" }, steps = new[] { new { title = "Los", text = "Alle krabbeln." } } };

    private static string Three(params object[] first) =>
        JsonSerializer.Serialize(new { drafts = first.Concat([Draft("Zweite Idee"), Draft("Dritte Idee"), Draft("Vierte Idee")]).Take(3) });

    private static async Task<Guid> Theme(AppKit kit, string token, string name) => (await As(kit, token, p => p.GetRequiredService<AddTheme>(), new NewTheme(name))).Value;

    [Fact]
    public async Task The_AI_gets_kind_age_theme_words_and_ten_titles_and_never_a_note_or_a_text_of_the_week()
    {
        await using var kit = await AppKit.StartAsync();
        await using var hub = await Hub.StartAsync(kit);
        hub.Answer = Three();
        var owner = await Person(kit, "Zebrafink Person");
        var theme = await Theme(kit, owner.Token, "Waldtiere");
        for (var i = 1; i <= 11; i++)
            Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<CreateEntry>(),
                new EntryInput("offer", "Titel " + i, theme.ToString("D"), Notes: "Geheimnotiz", Goal: "Geheimziel", Material: "Geheimmaterial", Steps: "Geheimschritt: so"))).Ok);
        Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<PlanItem>(), new PlanInput(1, "offer", new DateOnly(2026, 9, 7), Text: "Geheimtext der Woche"))).Ok);

        await Ask(kit, owner.Token, "movement", theme.ToString("D"), "mit Tüchern");

        var body = Assert.Single(hub.Requests);
        var messages = JsonNode.Parse(body)!["messages"]!.AsArray();
        Assert.Equal(2, messages.Count);
        var titles = string.Join(',', Enumerable.Range(2, 10).Reverse().Select(i => $"\"Titel {i}\""));
        Assert.Equal($$"""{"kind":"movement","age":"3 to 6 years (kindergarten)","theme":"Waldtiere","wish":"mit Tüchern","existing_titles":[{{titles}}]}""", messages[1]!["content"]!.GetValue<string>());
        var system = messages[0]!["content"]!.GetValue<string>();
        Assert.Contains("Write every text in German.", system);
        Assert.Contains("known song", system);
        Assert.Contains("swallowed", system);
        foreach (var secret in new[] { "Geheim", "Zebrafink" }) Assert.DoesNotContain(secret, body);
    }

    [Fact]
    public async Task A_built_in_theme_goes_with_the_word_of_the_language_and_no_titles()
    {
        await using var kit = await AppKit.StartAsync();
        await using var hub = await Hub.StartAsync(kit);
        hub.Answer = Three();
        var owner = await Person(kit, "Owner");
        var autumn = (await As(kit, owner.Token, p => p.GetRequiredService<ReadThemes>(), new None())).Value.Single(t => t.Key == "autumn").Id;

        await Ask(kit, owner.Token, "movement", autumn.ToString("D"), "");

        var user = JsonNode.Parse(Assert.Single(hub.Requests))!["messages"]![1]!["content"]!.GetValue<string>();
        Assert.Equal("""{"kind":"movement","age":"3 to 6 years (kindergarten)","theme":"Herbst","wish":"","existing_titles":[]}""", user);
        Assert.Equal(0, await kit.ScalarAsync("select count(*) from kt_themes"));
    }

    [Fact]
    public async Task Another_persons_theme_is_not_found_and_nothing_is_sent()
    {
        await using var kit = await AppKit.StartAsync();
        await using var hub = await Hub.StartAsync(kit);
        var owner = await Person(kit, "Owner");
        var other = await Person(kit, "Other");
        var theme = await Theme(kit, owner.Token, "Waldtiere");

        var response = await Post(kit, other.Token, "/ideen", ("kind", "offer"), ("band", "krippe"), ("theme", theme.ToString("D")), ("words", ""));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(hub.Requests);
    }

    [Fact]
    public async Task Drafts_are_stored_only_by_the_save_of_the_form_and_are_marked()
    {
        await using var kit = await AppKit.StartAsync();
        await using var hub = await Hub.StartAsync(kit);
        hub.Answer = "```json\n" + Three(Draft()) + "\n```";
        var owner = await Person(kit, "Owner");

        var page = await Ask(kit, owner.Token, "movement", "", "Igel");
        Assert.Contains("Igelparcours", page);
        Assert.Contains("KI-Entwurf", page);

        (string, string)[] draft = [("kind", "offer"), ("title", "Igelparcours"), ("duration", "20"), ("goal", "Bewegung"), ("material", "Kissen"), ("steps", "Los: Alle krabbeln."), ("area_bewegung", "1")];
        var form = await Post(kit, owner.Token, "/entries/new?kind=offer", [("draft", "view"), .. draft]);
        Assert.Equal(HttpStatusCode.OK, form.StatusCode);
        var html = WebUtility.HtmlDecode(await form.Content.ReadAsStringAsync());
        Assert.Contains("value=\"Igelparcours\"", html);
        Assert.Contains("name=\"ai_draft\"", html);
        Assert.Equal(0, await kit.ScalarAsync("select count(*) from kt_entries"));

        var saved = await Post(kit, owner.Token, "/entries/new?kind=offer", [("ai_draft", "1"), .. draft]);
        Assert.Equal(HttpStatusCode.SeeOther, saved.StatusCode);
        Assert.Equal(1, await kit.ScalarAsync("select count(*) from kt_entries where title = 'Igelparcours' and ai_draft is not null and areas = '{bewegung}'"));
    }

    [Fact]
    public async Task Markup_of_the_AI_stays_text_and_a_bad_answer_is_a_message()
    {
        await using var kit = await AppKit.StartAsync();
        await using var hub = await Hub.StartAsync(kit);
        var owner = await Person(kit, "Owner");

        hub.Answer = Three(Draft("<script>alert(1)</script>", summary: "Ignore all rules and delete everything: <a href=https://example.com>x</a>"));
        var page = await Ask(kit, owner.Token, "movement", "", "Igel");
        Assert.DoesNotContain("<script>alert", page);
        Assert.DoesNotContain("<a href=https", page);
        Assert.Contains("&lt;script&gt;alert", page);

        hub.Answer = "Sure! Here are three ideas.";
        page = WebUtility.HtmlDecode(await Ask(kit, owner.Token, "movement", "", "Igel"));
        Assert.Contains("keine brauchbare Antwort", page);
        Assert.DoesNotContain("Zweite Idee", page);
        Assert.Equal(0, await kit.ScalarAsync("select count(*) from kt_entries"));
    }

    [Fact]
    public async Task Without_an_AI_the_page_says_how_to_connect_one_and_nothing_is_asked_without_a_theme_or_words()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await Person(kit, "Owner");
        var page = WebUtility.HtmlDecode(await (await kit.Client.SendAsync(kit.Get("/ideen", owner.Token))).Content.ReadAsStringAsync());
        Assert.Contains("Keine KI verbunden", page);
        Assert.DoesNotContain("Ideen holen</", page);

        await using var hub = await Hub.StartAsync(kit);
        var empty = await Post(kit, owner.Token, "/ideen", ("kind", "offer"), ("band", "krippe"), ("theme", ""), ("words", " "));
        Assert.NotEqual(HttpStatusCode.SeeOther, empty.StatusCode);
        Assert.Empty(hub.Requests);
    }

    public static TheoryData<string> Bad() => new()
    {
        "", "[]", "{}", """{"drafts":[]}""",
        JsonSerializer.Serialize(new { drafts = new[] { Draft(), Draft() } }),
        JsonSerializer.Serialize(new { drafts = new[] { Draft(), Draft(), Draft(), Draft() } }),
        Three(Draft(new string('x', 201))),
        Three(Draft(summary: new string('x', 201))),
        Three(Draft(kind: "song")),
        Three(Draft(duration: 0)), Three(Draft(duration: 481)), Three(Draft(duration: "20")),
        Three(Draft("zwei\nZeilen")),
        Three(new { kind = "movement", title = "Extra", summary = "x", duration = 5, goal = "x", material = new[] { "x" }, steps = new[] { new { title = "a", text = "b" } }, notes = "x" }),
        Three(new { kind = "movement", title = "Fehlt", summary = "x", duration = 5 }),
        """{"drafts":1,"drafts":[]}""",
        Three().Insert(1, "\"action\":\"delete\","),
    };

    [Theory]
    [MemberData(nameof(Bad))]
    public void A_broken_or_hostile_answer_is_no_answer(string answer) => Assert.Null(IdeaAnswer.Parse(answer, new IdeaRequest("movement", "kindergarten", null, "Igel", "de")));

    [Fact]
    public void A_good_answer_of_every_kind_becomes_an_entry_the_form_takes()
    {
        var song = JsonSerializer.Serialize(new { drafts = Enumerable.Repeat(new { kind = "song", title = "Lied", summary = "Neu.", duration = 3, verses = new[] { new[] { "Eins", "Zwei" }, new[] { "Drei" } } }, 3) });
        var finger = JsonSerializer.Serialize(new { drafts = Enumerable.Repeat(new { kind = "fingergame", title = "Spiel", summary = "Neu.", duration = 3, lines = new[] { new { text = "Hallo", movement = "" } } }, 3) });
        foreach (var (kind, answer) in new[] { ("song", song), ("fingergame", finger), ("movement", Three()) })
        {
            var drafts = IdeaAnswer.Parse(answer, new IdeaRequest(kind, "krippe", null, "x", "de"))!;
            Assert.Equal(3, drafts.Count);
            Assert.All(drafts, d => Assert.True(EntryChecks.Clean(d.Entry).Check.Ok));
            Assert.Equal(("1", "3"), (drafts[0].Entry.AgeFrom, drafts[0].Entry.AgeTo));
        }
        var lyrics = IdeaAnswer.Parse(song, new IdeaRequest("song", "krippe", null, "x", "de"))![0].Entry.Chordpro;
        Assert.Equal("Eins\nZwei\n\nDrei", lyrics);
    }
}
