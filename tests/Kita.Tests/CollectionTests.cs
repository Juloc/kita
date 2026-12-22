using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Base.Accounts;
using Base.Core;
using Base.Service;
using Kita.Entries;
using Kita.Songs;
using Microsoft.Extensions.DependencyInjection;

namespace Kita.Tests;

/// <summary>The four kinds: one pattern of read, change, delete and find, the limits, the song format through save and read, and the tools. All content is made up.</summary>
public class CollectionTests
{
    private const string Sheet = "{start_of_verse: 1}\n[C]Die Schnecke [G]Berta kriecht\n[Am]langsam durch das [F]Beet\n{end_of_verse}\n{start_of_chorus}\n[C]Kriech, [G]kriech\n{end_of_chorus}\n";

    private static EntryInput Input(string kind) => kind switch
    {
        "offer" => new("offer", "Blätter sortieren", Notes: "Geheimnotiz Zebrafink", Material: "Körbe\nLupen"),
        "song" => new("song", "Berta die Schnecke", Notes: "Geheimnotiz Zebrafink", Tonality: "C", Capo: "2", Chordpro: Sheet),
        "fingergame" => new("fingergame", "Fünf Frösche", Notes: "Geheimnotiz Zebrafink", Form: "finger", Lines: "Der erste hüpft ins Gras | Daumen zeigen\nDer zweite quakt | Zeigefinger zeigen"),
        _ => new("book", "Der Mondkäfer", Notes: "Geheimnotiz Zebrafink", Author: "Pia Beispiel"),
    };

    private static string WordOf(string kind) => kind switch { "offer" => "Blätter", "song" => "Schnecke", "fingergame" => "quakt", _ => "Beispiel" };

    private static async Task<Result<TOut>> As<TIn, TOut>(AppKit kit, string token, Func<IServiceProvider, Service<TIn, TOut>> pick, TIn input)
    {
        await using var scope = kit.App.Services.CreateAsyncScope();
        var request = scope.ServiceProvider.GetRequiredService<RequestScope>();
        Assert.NotNull(await request.ResolveCallerAsync(token, default));
        return await request.Run(pick(scope.ServiceProvider), input, default);
    }

    private static Task<Result<Guid>> Create(AppKit kit, string token, EntryInput input) => As(kit, token, p => p.GetRequiredService<CreateEntry>(), input);

    private static async Task<IReadOnlyList<EntryRow>> Find(AppKit kit, string token, EntryFilter filter) => (await As(kit, token, p => p.GetRequiredService<ListEntries>(), filter)).Value.Items;

    /// <summary>A person with an access token of the tool door and every write tool freed, so a call runs.</summary>
    private static async Task<(Guid Id, string Session, string Bearer)> ToolPerson(AppKit kit, string name)
    {
        var person = await kit.AddPersonAsync(name, "member");
        var bearer = AccessTokenStore.NewToken();
        await kit.ExecAsync("insert into access_tokens (id, user_id, name, hash, read_only, created_at, created_by, expires_at) values ($1, $2, 'test', $3, false, now(), $2, now() + interval '1 day')",
            Ids.New(), person.Id, AccessTokenStore.Hash(bearer));
        await kit.ExecAsync("insert into freed_tools (user_id, tool, mode, freed_at) select $1, t, 'do_and_tell', now() from unnest(array['add_entry','update_entry','set_favourite','set_material_ready','move_to_bin','add_theme','update_theme']) t", person.Id);
        await kit.ExecAsync("insert into freed_tools (user_id, tool, mode, freed_at) values ($1, 'restore', 'free', now())", person.Id);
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
        var result = answer["result"];
        if (result is null) return (false, answer.ToJsonString());
        var text = string.Join('\n', result["content"]!.AsArray().Select(c => c!["text"]?.GetValue<string>()));
        return (result["isError"]?.GetValue<bool>() != true, text);
    }

    [Theory]
    [InlineData("offer")]
    [InlineData("song")]
    [InlineData("fingergame")]
    [InlineData("book")]
    public async Task Another_person_never_reads_changes_deletes_or_finds_an_entry(string kind)
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await ToolPerson(kit, "Owner");
        var other = await ToolPerson(kit, "Other");
        var id = (await Create(kit, owner.Session, Input(kind))).Value;

        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<ShowEntry>(), id)).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<ChangeEntry>(), new EntryChange(id, Input(kind) with { Title = "Gekapert" }))).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<SetFavourite>(), new FavouriteChange(id, true))).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<SetMaterialReady>(), new MaterialChange(id, 0, true))).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<MoveToBin>(), id)).Ok);
        Assert.Empty(await Find(kit, other.Session, new EntryFilter(Search: WordOf(kind))));
        Assert.Single(await Find(kit, owner.Session, new EntryFilter(Search: WordOf(kind))));

        foreach (var (tool, arguments) in new (string, object)[]
        {
            ("read_entry", new { id }), ("update_entry", new { id, title = "Gekapert" }), ("set_favourite", new { id, favourite = true }),
            ("set_material_ready", new { id, position = 0, ready = true }), ("move_to_bin", new { id }),
        })
        {
            var (ok, text) = await Tool(kit, other.Bearer, tool, arguments);
            Assert.False(ok, tool + ": " + text);
            Assert.DoesNotContain(WordOf(kind), text);
        }
        var found = await Tool(kit, other.Bearer, "search_entries", new { search = WordOf(kind) });
        Assert.True(found.Ok, found.Text);
        Assert.DoesNotContain(id.ToString(), found.Text);

        // in the bin it is still only the owner's to bring back or delete
        Assert.True((await As(kit, owner.Session, p => p.GetRequiredService<MoveToBin>(), id)).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<Restore>(), id)).Ok);
        Assert.False((await Tool(kit, other.Bearer, "restore", new { id })).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<DeleteForever>(), id)).Ok);
        Assert.False((await As(kit, other.Session, p => p.GetRequiredService<PreviewDeleteForever>(), id)).Ok);
        Assert.True((await As(kit, owner.Session, p => p.GetRequiredService<Restore>(), id)).Ok);

        var still = (await As(kit, owner.Session, p => p.GetRequiredService<ShowEntry>(), id)).Value;
        Assert.Equal(Input(kind).Title, still.Entry.Title);
        Assert.False(still.Entry.Favourite);
    }

    [Theory]
    [InlineData("offer")]
    [InlineData("song")]
    [InlineData("fingergame")]
    [InlineData("book")]
    public async Task A_note_never_leaves_through_a_tool(string kind)
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await ToolPerson(kit, "Owner");
        var id = (await Create(kit, owner.Session, Input(kind))).Value;
        var read = await Tool(kit, owner.Bearer, "read_entry", new { id });
        Assert.True(read.Ok, read.Text);
        Assert.Contains(Input(kind).Title, read.Text);
        Assert.DoesNotContain("Zebrafink", read.Text);
        Assert.DoesNotContain("[removed]", read.Text);
        var list = await Tool(kit, owner.Bearer, "search_entries", new { });
        Assert.Contains(id.ToString(), list.Text);
        Assert.DoesNotContain("Zebrafink", list.Text);
        // nor is it found by its words, which would tell what it says; the person's own search finds it
        Assert.DoesNotContain(id.ToString(), (await Tool(kit, owner.Bearer, "search_entries", new { search = "Zebrafink" })).Text);
        Assert.Single(await Find(kit, owner.Session, new EntryFilter(Search: "Zebrafink")));

        // an AI's change keeps the note, marks the entry as a draft and can be taken back
        var changed = await Tool(kit, owner.Bearer, "update_entry", new { id, title = "Neuer Titel" });
        Assert.True(changed.Ok, changed.Text);
        Assert.DoesNotContain("Zebrafink", changed.Text);
        var after = (await As(kit, owner.Session, p => p.GetRequiredService<ShowEntry>(), id)).Value;
        Assert.Equal("Neuer Titel", after.Entry.Title);
        Assert.Equal(Input(kind).Notes, after.Entry.Notes);
        Assert.NotNull(after.Entry.AiDraft);
        Assert.True((await As(kit, owner.Session, p => p.GetRequiredService<UndoUpdateEntry>(), id)).Ok);
        var back = (await As(kit, owner.Session, p => p.GetRequiredService<ShowEntry>(), id)).Value;
        Assert.Equal((Input(kind).Title, Input(kind).Notes, null), (back.Entry.Title, back.Entry.Notes, back.Entry.AiDraft));
    }

    [Fact]
    public async Task The_tools_add_read_in_another_key_and_delete_with_a_copy()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await ToolPerson(kit, "Owner");
        var made = await Tool(kit, owner.Bearer, "add_entry", new { kind = "song", title = "Regenwurm Rudi", tonality = "C", chordpro = "[C]Rudi [G]wohnt im Beet\n" });
        Assert.True(made.Ok, made.Text);
        var id = (await Find(kit, owner.Session, new EntryFilter(Search: "Rudi"))).Single().Id;
        var read = await Tool(kit, owner.Bearer, "read_entry", new { id, transpose = 2 });
        Assert.True(read.Ok, read.Text);
        Assert.Contains("\"tonality\":\"D\"", read.Text);
        Assert.Contains("[D]Rudi [A]wohnt", read.Text);
        Assert.Contains("\"aiDraft\":true", read.Text);

        var themes = await Tool(kit, owner.Bearer, "list_themes", new { });
        Assert.True(themes.Ok, themes.Text);
        Assert.DoesNotContain("[removed]", themes.Text);
        var theme = await Tool(kit, owner.Bearer, "add_theme", new { name = "Regentage", months = new[] { 4, 10 } });
        Assert.True(theme.Ok, theme.Text);

        // delete for good needs the person's approval, which a token cannot give
        Assert.True((await Tool(kit, owner.Bearer, "move_to_bin", new { id })).Ok);
        Assert.False((await Tool(kit, owner.Bearer, "delete_forever", new { id })).Ok);
        Assert.True((await As(kit, owner.Session, p => p.GetRequiredService<DeleteForever>(), id)).Ok);
        Assert.Equal(0, await kit.ScalarAsync("select count(*) from kt_songs"));
    }

    [Fact]
    public async Task A_song_comes_back_as_it_was_saved_and_reading_in_another_key_stores_nothing()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        // the sheet names title, key and capo itself; the imported one replaces the typed text
        var file = "{title: Rudi}\n{key: G}\n{capo: 3}\n{c: ruhig}\n" + Sheet;
        var id = (await Create(kit, owner.Token, new EntryInput("song", "", Tonality: "C", Chordpro: "alt", Import: file))).Value;
        var d = (await As(kit, owner.Token, p => p.GetRequiredService<ShowEntry>(), id)).Value;
        Assert.Equal("Rudi", d.Entry.Title);
        Assert.Equal(ChordPro.Parse(file).Value, EntryChecks.SheetOf(d.Entry.Title, d.Song!));
        Assert.Equal("A", EntryChecks.SheetOf(d.Entry.Title, d.Song!, 2).Key);

        // saving the edit form again changes nothing
        Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<ChangeEntry>(), new EntryChange(id, EntryChecks.InputOf(d)))).Ok);
        Assert.Equal(d.Song, (await As(kit, owner.Token, p => p.GetRequiredService<ShowEntry>(), id)).Value.Song);
        var page = await kit.Client.SendAsync(kit.Get($"/entries/{id:D}?up=2", owner.Token));
        var html = System.Net.WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
        Assert.Contains("Die Schnecke Berta kriecht", html);
        Assert.Contains(">A</dd>", html);
        Assert.Equal(d.Song, (await As(kit, owner.Token, p => p.GetRequiredService<ShowEntry>(), id)).Value.Song);
    }

    [Theory]
    [InlineData("chordpro", "song")]
    [InlineData("tonality", "song")]
    [InlineData("capo", "song")]
    [InlineData("form", "fingergame")]
    [InlineData("lines", "fingergame")]
    [InlineData("author", "book")]
    [InlineData("material", "offer")]
    [InlineData("steps", "offer")]
    [InlineData("notes", "book")]
    [InlineData("title", "book")]
    [InlineData("areas", "offer")]
    public void Every_field_and_list_has_a_limit(string field, string kind)
    {
        var lines = (int n) => string.Join('\n', Enumerable.Repeat("a", n));
        var i = Input(kind);
        i = field switch
        {
            "chordpro" => i with { Chordpro = lines(ChordPro.MaxLines + 1) },
            "tonality" => i with { Tonality = new string('C', EntryChecks.MaxTonality + 1) },
            "capo" => i with { Capo = "13" },
            "form" => i with { Form = "tanz" },
            "lines" => i with { Lines = lines(EntryChecks.MaxFingerLines + 1) },
            "author" => i with { Author = new string('a', EntryChecks.MaxAuthor + 1) },
            "material" => i with { Material = lines(EntryChecks.MaxMaterial + 1) },
            "steps" => i with { Steps = lines(EntryChecks.MaxSteps + 1) },
            "notes" => i with { Notes = new string('a', EntryChecks.MaxNotes + 1) },
            "title" => i with { Title = new string('a', EntryChecks.MaxTitle + 1) },
            _ => i with { Areas = ["unbekannt"] },
        };
        var (_, check) = EntryChecks.Clean(i);
        Assert.False(check.Ok);
        Assert.Contains(field, check.Error!.Fields!.Keys);
    }

    [Fact]
    public async Task Filters_take_several_values_and_the_table_pages_by_its_sort()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        foreach (var kind in KitaWords.Kinds) Assert.True((await Create(kit, owner.Token, Input(kind))).Ok);
        Assert.Equal(2, (await Find(kit, owner.Token, new EntryFilter(Kinds: ["song", "book"]))).Count);
        var titles = new List<string>();
        string? after = null;
        do
        {
            var page = (await As(kit, owner.Token, p => p.GetRequiredService<ListEntries>(), new EntryFilter(Sort: "title", Descending: false, After: after, Limit: 3))).Value;
            titles.AddRange(page.Items.Select(e => e.Title));
            after = page.Next;
        } while (after is not null);
        Assert.Equal(["Berta die Schnecke", "Blätter sortieren", "Der Mondkäfer", "Fünf Frösche"], titles);
        foreach (var url in new[] { "/", "/?view=table&sort=kind&dir=asc", "/?kind=song&kind=book&band=krippe", "/entries/new?kind=song", "/entries/new?kind=fingergame", "/entries/new?kind=book" })
        {
            var response = await kit.Client.SendAsync(kit.Get(url, owner.Token));
            Assert.True(response.IsSuccessStatusCode, url + " " + (int)response.StatusCode);
        }
    }
}
