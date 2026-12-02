using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MelvorLevelUps;

internal sealed class DiscordPostException : Exception
{
    public DiscordPostException(string message) : base(message) { }

    public DiscordPostException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>A titled box under the message, with a small picture in its corner when there is one.</summary>
internal sealed record Card(string Title, string Body, byte[]? IconWebp);

internal sealed record Post(string Content, IReadOnlyList<Card> Cards, byte[]? ScreenshotPng)
{
    /// <summary>Discord refuses a message with more embeds than this.</summary>
    public const int MostCards = 10;
}

internal static class Discord
{
    /// <summary>Posts one message to a webhook. No retries: a webhook post can't be made
    /// idempotent, and a missed announcement is better than a duplicated one.</summary>
    public static async Task PostAsync(HttpClient http, Uri webhookUrl, Post post, CancellationToken cancel)
    {
        using var form = new MultipartFormDataContent();
        var embeds = new List<Dictionary<string, object>>();
        int fileCount = 0;

        void Attach(byte[] file, string mediaType, string name)
        {
            var content = new ByteArrayContent(file);
            content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
            form.Add(content, $"files[{fileCount++}]", name);
        }

        if (post.ScreenshotPng is not null)
        {
            Attach(post.ScreenshotPng, "image/png", "levelup.png");
        }
        foreach (Card card in post.Cards)
        {
            var embed = new Dictionary<string, object> { ["title"] = card.Title, ["description"] = card.Body };
            if (card.IconWebp is not null)
            {
                string name = $"icon{embeds.Count}.webp";
                Attach(card.IconWebp, "image/webp", name);
                // An attachment an embed points at is shown only inside that embed.
                embed["thumbnail"] = new Dictionary<string, string> { ["url"] = $"attachment://{name}" };
            }
            embeds.Add(embed);
        }

        // The character name comes from the save file, so it must not be able to ping anyone.
        string payload = JsonSerializer.Serialize(
            new { content = post.Content, embeds, allowed_mentions = new { parse = Array.Empty<string>() } });
        form.Add(new StringContent(payload, Encoding.UTF8, "application/json"), "payload_json");

        HttpResponseMessage response;
        try
        {
            response = await http.PostAsync(webhookUrl, form, cancel);
        }
        catch (HttpRequestException e)
        {
            throw new DiscordPostException("Could not reach Discord.", e);
        }
        catch (TaskCanceledException e) when (!cancel.IsCancellationRequested)
        {
            throw new DiscordPostException("Discord did not answer in time.", e);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                string body = await response.Content.ReadAsStringAsync(cancel);
                throw new DiscordPostException($"Discord answered {(int)response.StatusCode}: {body}");
            }
        }
    }
}
