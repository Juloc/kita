using Base.Core;
using Base.Service;
using Kita.Entries;
using Microsoft.Extensions.DependencyInjection;

namespace Kita.Tests;

/// <summary>AUTH-12: a person reads, changes and deletes only their own entries. One test per service family; the search words are pure logic.</summary>
public class EntrySecurityTests
{
    private static OfferInput Offer(string title) => new(title, null, "3", "6", "20", "4–6", "Gruppenraum", "Ein Ziel", "", ["natur"], "Kastanien\nSchalen", "Ankommen: Im Kreis sitzen\nSortieren");

    private static async Task<Result<TOut>> As<TIn, TOut>(AppKit kit, string token, Func<IServiceProvider, Service<TIn, TOut>> pick, TIn input)
    {
        await using var scope = kit.App.Services.CreateAsyncScope();
        var request = scope.ServiceProvider.GetRequiredService<RequestScope>();
        Assert.NotNull(await request.ResolveCallerAsync(token, default));
        return await request.Run(pick(scope.ServiceProvider), input, default);
    }

    [Fact]
    public async Task Another_person_cannot_read_change_or_delete_an_entry()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        var other = await kit.AddPersonAsync("Other", "member");
        var made = await As(kit, owner.Token, p => p.GetRequiredService<CreateOffer>(), Offer("Kastanien zählen"));
        Assert.True(made.Ok);
        var id = made.Value;

        // read: the owner sees the entry with its parts, the other person gets "not found"
        var own = await As(kit, owner.Token, p => p.GetRequiredService<ReadEntry>(), id);
        Assert.True(own.Ok);
        Assert.Equal(4, own.Value.Parts.Count);
        Assert.False((await As(kit, other.Token, p => p.GetRequiredService<ReadEntry>(), id)).Ok);
        var list = await As(kit, other.Token, p => p.GetRequiredService<ReadEntries>(), new EntriesQuery());
        Assert.True(list.Ok);
        Assert.Empty(list.Value.Entries.Items);

        // change: the other person's update and heart find nothing and change nothing
        Assert.False((await As(kit, other.Token, p => p.GetRequiredService<UpdateOffer>(), new OfferChange(id, Offer("Gekapert")))).Ok);
        Assert.False((await As(kit, other.Token, p => p.GetRequiredService<SetFavourite>(), new FavouriteChange(id, true))).Ok);
        var after = await As(kit, owner.Token, p => p.GetRequiredService<ReadEntry>(), id);
        Assert.Equal("Kastanien zählen", after.Value.Entry.Title);
        Assert.False(after.Value.Entry.Favourite);

        // delete: the other person's delete and undo find nothing; the owner's delete works
        Assert.False((await As(kit, other.Token, p => p.GetRequiredService<DeleteEntry>(), id)).Ok);
        Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<ReadEntry>(), id)).Ok);
        Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<DeleteEntry>(), id)).Ok);
        Assert.False((await As(kit, owner.Token, p => p.GetRequiredService<ReadEntry>(), id)).Ok);
    }

    [Fact]
    public async Task A_theme_of_another_person_cannot_be_used()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        var other = await kit.AddPersonAsync("Other", "member");
        // the owner's first write stores the built-in themes
        Assert.True((await As(kit, owner.Token, p => p.GetRequiredService<CreateOffer>(), Offer("Erstes"))).Ok);
        var themes = await As(kit, owner.Token, p => p.GetRequiredService<ReadThemes>(), new None());
        Assert.Equal(10, themes.Value.Count);
        var result = await As(kit, other.Token, p => p.GetRequiredService<CreateOffer>(), Offer("Mit fremdem Thema") with { Theme = themes.Value[0].Id.ToString("D") });
        Assert.False(result.Ok);
    }

    [Fact]
    public async Task The_search_finds_by_word_and_by_part_of_the_title()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await kit.AddPersonAsync("Owner", "member");
        await As(kit, owner.Token, p => p.GetRequiredService<CreateOffer>(), Offer("Kastanien zählen"));
        await As(kit, owner.Token, p => p.GetRequiredService<CreateOffer>(), Offer("Laterne basteln") with { Goal = "Mit Kleber arbeiten" });
        async Task<int> Count(string q) => (await As(kit, owner.Token, p => p.GetRequiredService<ReadEntries>(), new EntriesQuery(Search: q))).Value.Entries.Items.Count;
        Assert.Equal(1, await Count("kasta"));         // a part of the title
        Assert.Equal(1, await Count("Kleber"));        // a word of the goal
        Assert.Equal(0, await Count("Schneemann"));
        Assert.Equal(2, await Count(""));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("Igel", "%Igel%")]
    [InlineData("100%_a", "%100\\%\\_a%")]
    public void The_search_pattern_takes_percent_and_underscore_literally(string? input, string? expected) => Assert.Equal(expected, KitaWords.SearchPattern(input));

    [Fact]
    public void The_input_names_every_wrong_field_at_once()
    {
        var (_, check) = OfferChecks.Clean(Offer("") with { AgeFrom = "9", AgeTo = "4", Duration = "abc", Areas = ["unbekannt"] });
        Assert.False(check.Ok);
        Assert.Equal(["age_to", "areas", "duration", "title"], check.Error!.Fields!.Keys.Order());
    }
}
