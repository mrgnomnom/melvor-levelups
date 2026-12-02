using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MelvorLevelUps;

internal sealed class GameDataException : Exception
{
    public GameDataException(string message) : base(message) { }

    public GameDataException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>An item as the game's data file describes it. <see cref="Details"/> are the tooltip
/// lines this app knows how to word: requirements, equipment stats, healing and sale price.</summary>
internal sealed record Item(
    string Id, string Name, string? Description, string IconPath, IReadOnlyList<string> Details);

internal static partial class Items
{
    /// <summary>Every item in a game data package's root object, keyed by full id.</summary>
    public static IReadOnlyDictionary<string, Item> From(JsonElement root)
    {
        if (Text(root, "Namespace") is not { } packageNamespace
            || Find(root, "Objects", "Item") is not { ValueKind: JsonValueKind.Array } items)
        {
            throw new GameDataException("The game's data has no namespace or no item list.");
        }

        var currencyNames = new Dictionary<string, string>();
        if (Find(root, "Objects", "Currency") is { ValueKind: JsonValueKind.Array } currencies)
        {
            foreach (JsonElement currency in currencies.EnumerateArray())
            {
                if (Text(currency, "Id") is { } id && Text(currency, "DisplayNameShort") is { } name)
                {
                    currencyNames[$"{packageNamespace}:{id}"] = name;
                }
            }
        }

        var byId = new Dictionary<string, Item>();
        foreach (JsonElement item in items.EnumerateArray())
        {
            if (Text(item, "Id") is not { } id)
            {
                throw new GameDataException("The game's data has an item without an id.");
            }
            string fullId = $"{packageNamespace}:{id}";
            byId[fullId] = new Item(
                fullId,
                Text(item, "DisplayName", "Singular") ?? Text(item, "DisplayName") ?? Words(fullId),
                Text(item, "Description"),
                Text(item, "Icon") ?? "",
                Details(item, currencyNames));
        }
        return byId;
    }

    /// <summary>"MelvorBase:StabAttackBonus" as "Stab Attack Bonus": what to show when the game's
    /// data has no display name for an id.</summary>
    public static string Words(string id) =>
        WordBoundary().Replace(id[(id.IndexOf(':') + 1)..], " ");

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])")]
    private static partial Regex WordBoundary();

    private static List<string> Details(JsonElement item, Dictionary<string, string> currencyNames)
    {
        var lines = new List<string>();

        if (Find(item, "Capabilities", "MelvorBase:Equipment", "Requirements") is { ValueKind: JsonValueKind.Array } requirements)
        {
            foreach (JsonElement requirement in requirements.EnumerateArray())
            {
                if (Text(requirement, "Type") == "MelvorBase:Level"
                    && Text(requirement, "Data", "Component", "Entity") is { } skill
                    && Number(requirement, "Data", "Level") is { } level)
                {
                    lines.Add($"Requires {Words(skill)} {Plain(level)}");
                }
            }
        }

        if (Find(item, "Capabilities", "MelvorBase:Equipment", "Stats", "Stats") is { ValueKind: JsonValueKind.Array } stats)
        {
            foreach (JsonElement stat in stats.EnumerateArray())
            {
                if (Text(stat, "Stat") is not { } name || Number(stat, "Value") is not { } value || value == 0)
                {
                    continue;
                }
                // The one stat that isn't a bonus: milliseconds between attacks.
                lines.Add(name == "MelvorBase:AttackInterval"
                    ? $"{Words(name)} {Plain(value / 1000)}s"
                    : $"{Words(name)} {(value > 0 ? "+" : "")}{Plain(value)}");
            }
        }

        if (Number(item, "Capabilities", "MelvorBase:Food", "BaseHealing") is { } healing)
        {
            lines.Add($"Heals {Plain(healing)}");
        }

        if (Number(item, "SellsFor", "Quantity") is { } price and > 0
            && Text(item, "SellsFor", "Currency") is { } currency)
        {
            string currencyName = currencyNames.TryGetValue(currency, out string? known) ? known : Words(currency);
            lines.Add($"Sells for {Plain(price)} {currencyName}");
        }

        return lines;
    }

    private static string Plain(double number) => number.ToString("#,0.##", CultureInfo.InvariantCulture);

    // The data is full of nulls where a capability doesn't apply, so a missing step anywhere on
    // the path is an ordinary "not there".
    public static JsonElement? Find(JsonElement from, params string[] path)
    {
        JsonElement current = from;
        foreach (string name in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
            {
                return null;
            }
        }
        return current;
    }

    public static string? Text(JsonElement from, params string[] path) =>
        Find(from, path) is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

    public static double? Number(JsonElement from, params string[] path) =>
        Find(from, path) is { ValueKind: JsonValueKind.Number } number ? number.GetDouble() : null;
}
