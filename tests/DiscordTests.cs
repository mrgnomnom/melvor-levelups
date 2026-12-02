using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace MelvorLevelUps.Tests;

public class DiscordTests
{
    private static readonly Uri Webhook = new("https://discord.test/api/webhooks/1/token");

    [Fact]
    public async Task Posts_the_text_with_pings_disabled_and_the_screenshot_attached()
    {
        var discord = new FakeDiscord(HttpStatusCode.NoContent);
        using var http = new HttpClient(discord);

        await Discord.PostAsync(http, Webhook, new Post("@everyone levelled", [], [0x89, 0x50]), CancellationToken.None);

        Assert.Equal(Webhook, discord.RequestedUrl);
        Assert.Contains("name=payload_json", discord.Body);
        Assert.Contains("\"content\":\"@everyone levelled\"", discord.Body);
        Assert.Contains("\"allowed_mentions\":{\"parse\":[]}", discord.Body);
        Assert.Contains("filename=levelup.png", discord.Body);
    }

    [Fact]
    public async Task Posts_text_alone_when_there_is_nothing_to_attach()
    {
        var discord = new FakeDiscord(HttpStatusCode.NoContent);
        using var http = new HttpClient(discord);

        await Discord.PostAsync(http, Webhook, new Post("levelled", [], null), CancellationToken.None);

        Assert.DoesNotContain("filename=", discord.Body);
        Assert.Contains("\"embeds\":[]", discord.Body);
    }

    [Fact]
    public async Task A_card_becomes_an_embed_whose_thumbnail_is_its_attached_icon()
    {
        var discord = new FakeDiscord(HttpStatusCode.NoContent);
        using var http = new HttpClient(discord);
        var cards = new[]
        {
            new Card("Stone Sword", "Sells for 11 GP", [0x52, 0x49]),
            new Card("Oak Log", "Sells for 5 GP", [0x52, 0x49]),
        };

        await Discord.PostAsync(http, Webhook, new Post("found", cards, null), CancellationToken.None);

        Assert.Contains(
            "{\"title\":\"Stone Sword\",\"description\":\"Sells for 11 GP\",\"thumbnail\":{\"url\":\"attachment://icon0.webp\"}}",
            discord.Body);
        Assert.Contains("\"thumbnail\":{\"url\":\"attachment://icon1.webp\"}", discord.Body);
        Assert.Contains("filename=icon0.webp", discord.Body);
        Assert.Contains("filename=icon1.webp", discord.Body);
    }

    [Fact]
    public async Task A_card_without_an_icon_is_an_embed_without_a_thumbnail()
    {
        var discord = new FakeDiscord(HttpStatusCode.NoContent);
        using var http = new HttpClient(discord);

        await Discord.PostAsync(
            http, Webhook, new Post("found", [new Card("Stone Sword", "Sells for 11 GP", null)], null), CancellationToken.None);

        Assert.Contains("\"embeds\":[{\"title\":\"Stone Sword\",\"description\":\"Sells for 11 GP\"}]", discord.Body);
        Assert.DoesNotContain("filename=", discord.Body);
    }

    [Fact]
    public async Task A_refusal_from_Discord_is_an_error_carrying_its_answer()
    {
        var discord = new FakeDiscord(HttpStatusCode.NotFound, "{\"message\": \"Unknown Webhook\"}");
        using var http = new HttpClient(discord);

        DiscordPostException error = await Assert.ThrowsAsync<DiscordPostException>(
            () => Discord.PostAsync(http, Webhook, new Post("levelled", [], null), CancellationToken.None));

        Assert.Contains("404", error.Message);
        Assert.Contains("Unknown Webhook", error.Message);
    }

    private sealed class FakeDiscord(HttpStatusCode status, string answer = "") : HttpMessageHandler
    {
        public Uri? RequestedUrl { get; private set; }

        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancel)
        {
            RequestedUrl = request.RequestUri;
            Body = await request.Content!.ReadAsStringAsync(cancel);
            return new HttpResponseMessage(status) { Content = new StringContent(answer) };
        }
    }
}
