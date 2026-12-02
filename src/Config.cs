using System;
using System.IO;

namespace MelvorLevelUps;

internal sealed class ConfigException(string message) : Exception(message);

/// <summary>Settings read once at startup. Deliberately not a record: a generated ToString would
/// print the webhook URL, which is a secret.</summary>
internal sealed class Config
{
    public const string WebhookVariable = "MELVOR_LEVELUPS_WEBHOOK_URL";
    public const string SaveRootVariable = "MELVOR_LEVELUPS_SAVE_ROOT";

    private Config(Uri webhookUrl, string saveRoot)
    {
        WebhookUrl = webhookUrl;
        SaveRoot = saveRoot;
    }

    public Uri WebhookUrl { get; }

    /// <summary>The game's user data folder; saves are the .sav files anywhere under it.</summary>
    public string SaveRoot { get; }

    public static Config FromEnvironment()
    {
        // Steam hands its children the environment it started with, so a variable stored with
        // setx since then is only visible in the user's saved settings.
        string? webhook = Environment.GetEnvironmentVariable(WebhookVariable)
            ?? Environment.GetEnvironmentVariable(WebhookVariable, EnvironmentVariableTarget.User);
        if (string.IsNullOrWhiteSpace(webhook))
        {
            throw new ConfigException(
                $"Set {WebhookVariable} to the Discord webhook URL of the channel to post in.");
        }
        if (!Uri.TryCreate(webhook, UriKind.Absolute, out Uri? webhookUrl)
            || (webhookUrl.Scheme != Uri.UriSchemeHttps && webhookUrl.Scheme != Uri.UriSchemeHttp))
        {
            throw new ConfigException($"{WebhookVariable} is not a web address.");
        }

        string saveRoot = Environment.GetEnvironmentVariable(SaveRootVariable) is { Length: > 0 } custom
            ? custom
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Games By Malcs", "Melvor Idle 2");
        if (!Directory.Exists(saveRoot))
        {
            throw new ConfigException(
                $"No Melvor Idle 2 data at {saveRoot}. Run the game once, or set {SaveRootVariable}.");
        }

        return new Config(webhookUrl, saveRoot);
    }
}
