using Base.Core;
using Base.Service;
using Kita.Entries;
using Microsoft.Extensions.DependencyInjection;

namespace Kita.Tests;

/// <summary>The built-in themes: a GET shows them without writing, the first write stores them under the same ids, and each language shows its own word.</summary>
public class ThemeTests
{
    private static async Task<Result<TOut>> As<TIn, TOut>(AppKit kit, string token, Func<IServiceProvider, Service<TIn, TOut>> pick, TIn input)
    {
        await using var scope = kit.App.Services.CreateAsyncScope();
        var request = scope.ServiceProvider.GetRequiredService<RequestScope>();
        Assert.NotNull(await request.ResolveCallerAsync(token, default));
        return await request.Run(pick(scope.ServiceProvider), input, default);
    }

    private static async Task<string> Page(AppKit kit, string url, string token, string language)
    {
        var request = kit.Get(url, token);
        request.Headers.Add("Accept-Language", language);
        var response = await kit.Client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return System.Net.WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private static async Task<long> ThemeRows(AppKit kit) => await kit.ScalarAsync("select count(*) from kt_themes");

    [Fact]
    public async Task A_get_shows_the_built_in_themes_and_writes_nothing_and_the_first_write_keeps_their_ids()
    {
        await using var kit = await AppKit.StartAsync();
        var person = await kit.AddPersonAsync("Person", "member");

        foreach (var url in new[] { "/", "/entries/new" }) Assert.Contains("Eingewöhnung", await Page(kit, url, person.Token, "de"));
        Assert.Equal(0, await ThemeRows(kit));

        var shown = (await As(kit, person.Token, p => p.GetRequiredService<ReadThemes>(), new None())).Value;
        var offer = new OfferInput("Laub", shown[2].Id.ToString("D"), null, null, null, "", "", "", "", [], "", "");
        var made = await As(kit, person.Token, p => p.GetRequiredService<CreateOffer>(), offer);
        Assert.True(made.Ok);
        Assert.Equal(10, await ThemeRows(kit));
        var stored = (await As(kit, person.Token, p => p.GetRequiredService<ReadThemes>(), new None())).Value;
        Assert.Equal(shown.Select(t => t.Id), stored.Select(t => t.Id));
        var entry = (await As(kit, person.Token, p => p.GetRequiredService<ReadEntry>(), made.Value)).Value.Entry;
        Assert.Equal("autumn", entry.ThemeKey);
    }

    [Theory]
    [InlineData("de", "Herbst")]
    [InlineData("en", "Autumn")]
    [InlineData("id", "Musim gugur")]
    public async Task A_built_in_theme_shows_the_word_of_the_language(string language, string word)
    {
        // Kita does not offer Indonesian yet; the test lists it to see that its words are there
        await using var kit = await AppKit.StartAsync(options: o => o with { Languages = ["de", "en", "id"] });
        var person = await kit.AddPersonAsync("Person", "member");
        var themes = (await As(kit, person.Token, p => p.GetRequiredService<ReadThemes>(), new None())).Value;
        var made = await As(kit, person.Token, p => p.GetRequiredService<CreateOffer>(), new OfferInput("Laub", themes[2].Id.ToString("D"), null, null, null, "", "", "", "", [], "", ""));
        foreach (var url in new[] { "/", "/entries/new", $"/entries/{made.Value:D}" }) Assert.Contains(word, await Page(kit, url, person.Token, language));
    }

    [Fact]
    public async Task The_edit_page_keeps_three_trips()
    {
        await using var kit = await AppKit.StartAsync();
        var person = await kit.AddPersonAsync("Person", "member");
        var made = await As(kit, person.Token, p => p.GetRequiredService<CreateOffer>(), new OfferInput("Laub", null, null, null, null, "", "", "", "", [], "Schalen", "Sortieren"));
        var response = await kit.Client.SendAsync(kit.Get($"/entries/{made.Value:D}/edit", person.Token));
        response.EnsureSuccessStatusCode();
        var counts = response.Headers.GetValues("X-Base-Counts").Single();
        Assert.Matches(@"trips=[1-3],", counts);
    }
}
