using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MelvorLevelUps;

/// <param name="Rewards">One line per reward, such as "150 Stone Arrows".</param>
internal sealed record Quest(string Name, string? Description, string IconPath, IReadOnlyList<string> Rewards);

/// <param name="ShareOfPoints">The fraction of all the skill's points the rank needs, 0 to 1.</param>
/// <param name="Bonuses">What reaching the rank unlocks, one line each, worded as the game does.</param>
internal sealed record MasteryRank(double ShareOfPoints, string Name, IReadOnlyList<string> Bonuses);

/// <summary>A skill's Mastery Guild: what each task is worth and the ranks its points earn.</summary>
/// <param name="PointsByTask">Every task of the skill, by full id.</param>
/// <param name="Ranks">Lowest first.</param>
internal sealed record MasteryGuild(
    string IconPath, IReadOnlyDictionary<string, int> PointsByTask, IReadOnlyList<MasteryRank> Ranks)
{
    /// <summary>How many ranks above the lowest the finished tasks earn. Tasks the guild doesn't
    /// list count for nothing.</summary>
    public int RankIndex(IReadOnlySet<string> tasksDone)
    {
        int total = PointsByTask.Values.Sum();
        if (total == 0)
        {
            return 0;
        }
        double share = (double)tasksDone.Sum(task => PointsByTask.GetValueOrDefault(task)) / total;
        return Math.Max(0, Ranks.Count(rank => rank.ShareOfPoints <= share) - 1);
    }
}

/// <summary>What the game's data package (<c>Data/Packages/MelvorBase.json</c>) says about the
/// things this app announces. Everything is keyed by full id.</summary>
internal sealed partial record GameData(
    IReadOnlyDictionary<string, Item> Items,
    IReadOnlyDictionary<string, Quest> Quests,
    IReadOnlyDictionary<string, MasteryGuild> MasteryGuildBySkill)
{
    public static GameData Empty { get; } = new(
        new Dictionary<string, Item>(), new Dictionary<string, Quest>(), new Dictionary<string, MasteryGuild>());

    public static GameData Parse(ReadOnlySpan<byte> packageJson)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(packageJson.ToArray());
        }
        catch (JsonException e)
        {
            throw new GameDataException("The game's data is not JSON.", e);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            IReadOnlyDictionary<string, Item> items = MelvorLevelUps.Items.From(root);
            string prefix = Text(root, "Namespace") + ":";
            Func<string, string> itemName = id =>
                items.TryGetValue(id, out Item? item) ? item.Name : MelvorLevelUps.Items.Words(id);
            return new GameData(
                items, ParseQuests(root, prefix, itemName), ParseMasteryGuilds(root, prefix, itemName));
        }
    }

    private static Dictionary<string, Quest> ParseQuests(JsonElement root, string prefix, Func<string, string> itemName)
    {
        Dictionary<string, string> iconByCategory = Objects(root, "QuestCategory")
            .Where(category => Text(category, "Id") is not null)
            .ToDictionary(category => prefix + Text(category, "Id"), category => Text(category, "Icon") ?? "");
        Dictionary<string, string> currencyNames = Objects(root, "Currency")
            .Where(currency => Text(currency, "Id") is not null && Text(currency, "DisplayNameShort") is not null)
            .ToDictionary(currency => prefix + Text(currency, "Id"), currency => Text(currency, "DisplayNameShort")!);

        var quests = new Dictionary<string, Quest>();
        foreach (JsonElement quest in Objects(root, "Quest"))
        {
            if (Text(quest, "Id") is not { } id)
            {
                continue;
            }
            var rewards = new List<string>();
            foreach (JsonElement reward in List(quest, "Rewards", "Items"))
            {
                if (Text(reward, "Item") is { } item && Number(reward, "Quantity") is { } quantity)
                {
                    rewards.Add($"{Plain(quantity)} {itemName(item)}");
                }
            }
            foreach (JsonElement reward in List(quest, "Rewards", "Currency"))
            {
                if (Text(reward, "Currency") is { } currency && Number(reward, "Quantity") is { } quantity)
                {
                    rewards.Add($"{Plain(quantity)} {currencyNames.GetValueOrDefault(currency) ?? MelvorLevelUps.Items.Words(currency)}");
                }
            }
            quests[prefix + id] = new Quest(
                Text(quest, "DisplayName") ?? MelvorLevelUps.Items.Words(id),
                Text(quest, "Description"),
                iconByCategory.GetValueOrDefault(Text(quest, "Category") ?? "") ?? "",
                rewards);
        }
        return quests;
    }

    // A task is worth its category's base points. Which tasks and ranks belong to which skill is
    // in the skill's entity configuration. A rank's bonuses are the MasteryGuildBonus objects that
    // require it.
    private static Dictionary<string, MasteryGuild> ParseMasteryGuilds(
        JsonElement root, string prefix, Func<string, string> itemName)
    {
        Dictionary<string, int> pointsByCategory = Objects(root, "MasteryGuildCategory")
            .Where(category => Text(category, "Id") is not null && Number(category, "BasePoints") is not null)
            .ToDictionary(category => prefix + Text(category, "Id"), category => (int)Number(category, "BasePoints")!.Value);
        Dictionary<string, int> pointsByTask = Objects(root, "MasteryGuildTask")
            .Where(task => Text(task, "Id") is not null)
            .ToDictionary(
                task => prefix + Text(task, "Id"),
                task => pointsByCategory.GetValueOrDefault(Text(task, "Category") ?? ""));

        var templates = new Dictionary<string, string>();
        foreach (JsonElement description in List(root, "ComponentModifierDescriptions"))
        {
            if (Text(description, "TemplateString") is { } template
                && MelvorLevelUps.Items.Find(description, "Key", "Stat") is { } stat)
            {
                IEnumerable<string> context = List(description, "Key", "LocalContextObjectCombination")
                    .Select(part => part.GetString() ?? "");
                templates[TemplateKey(stat, context)] = template;
            }
        }

        var bonusesByRank = new Dictionary<string, List<string>>();
        foreach (JsonElement bonus in Objects(root, "MasteryGuildBonus"))
        {
            List<string> lines = BonusLines(bonus, templates, itemName);
            foreach (JsonElement requirement in List(bonus, "Requirements"))
            {
                if (Text(requirement, "Type") == "MelvorBase:MasteryGuildRank"
                    && Text(requirement, "Data", "Rank") is { } rank)
                {
                    if (!bonusesByRank.TryGetValue(rank, out List<string>? known))
                    {
                        bonusesByRank[rank] = known = [];
                    }
                    known.AddRange(lines);
                }
            }
        }

        Dictionary<string, MasteryRank> ranks = Objects(root, "MasteryGuildRank")
            .Where(rank => Text(rank, "Id") is not null && Number(rank, "PointPercentRequired") is not null)
            .ToDictionary(
                rank => prefix + Text(rank, "Id"),
                rank => new MasteryRank(
                    Number(rank, "PointPercentRequired")!.Value,
                    Text(rank, "DisplayName") ?? MelvorLevelUps.Items.Words(Text(rank, "Id")!),
                    bonusesByRank.GetValueOrDefault(prefix + Text(rank, "Id")) ?? []));

        var guilds = new Dictionary<string, MasteryGuild>();
        if (MelvorLevelUps.Items.Find(root, "EntityConfig") is not { ValueKind: JsonValueKind.Object } entities)
        {
            return guilds;
        }
        foreach (JsonProperty entity in entities.EnumerateObject())
        {
            List<string> tasks = Ids(entity.Value, "MasteryGuildTasks");
            List<string> entityRanks = Ids(entity.Value, "MasteryGuildRanks");
            if (tasks.Count == 0 || entityRanks.Count == 0)
            {
                continue;
            }
            guilds[entity.Name] = new MasteryGuild(
                // Skill icons are not in the data; the game's files name them after the skill.
                $"res://Assets/Icons/{entity.Name[(entity.Name.IndexOf(':') + 1)..]}.png",
                tasks.ToDictionary(task => task, task => pointsByTask.GetValueOrDefault(task)),
                entityRanks.Where(ranks.ContainsKey).Select(rank => ranks[rank]).OrderBy(rank => rank.ShareOfPoints).ToList());
        }
        return guilds;
    }

    private static List<string> BonusLines(
        JsonElement bonus, Dictionary<string, string> templates, Func<string, string> itemName)
    {
        if (Text(bonus, "CustomDescription") is { } custom)
        {
            // The game's own text, minus its colour markup.
            return Markup().Replace(custom, "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        }

        var lines = new List<string>();
        foreach (JsonElement modifier in List(bonus, "Rewards", "Bonuses", "Component"))
        {
            if (MelvorLevelUps.Items.Find(modifier, "Stat") is not { } stat || Number(modifier, "Value") is not { } value)
            {
                continue;
            }
            var context = new Dictionary<string, string>();
            if (MelvorLevelUps.Items.Find(modifier, "LocalContext") is { ValueKind: JsonValueKind.Object } local)
            {
                foreach (JsonProperty part in local.EnumerateObject())
                {
                    string? id = part.Value.ValueKind == JsonValueKind.String
                        ? part.Value.GetString()
                        : Text(part.Value, "Entity");
                    if (id is not null)
                    {
                        context[part.Name] = part.Name == "Item" ? itemName(id) : MelvorLevelUps.Items.Words(id);
                    }
                }
            }

            string line = templates.TryGetValue(TemplateKey(stat, context.Keys), out string? template)
                && Fill(template, value, context) is { } filled
                    ? filled
                    : $"{MelvorLevelUps.Items.Words(Text(stat, "Name") ?? "Bonus")} {value.ToString("+0.##;-0.##", CultureInfo.InvariantCulture)}";
            if (!lines.Contains(line))
            {
                lines.Add(line);
            }
        }
        return lines;
    }

    private static string TemplateKey(JsonElement stat, IEnumerable<string> contextParts) =>
        $"{Text(stat, "StatsType")}|{Text(stat, "Name")}|{string.Join(',', contextParts.Order(StringComparer.Ordinal))}";

    // The game's templates are SmartFormat strings. The two placeholder kinds that cover nearly
    // all of them are understood here: {Value:<.NET number format>} and
    // {LocalContext.<part>...DisplayName}. Null when a template uses anything else.
    private static string? Fill(string template, double value, Dictionary<string, string> context)
    {
        bool understood = true;
        string filled = Placeholder().Replace(template, match =>
        {
            string name = match.Groups["name"].Value;
            string format = match.Groups["format"].Value;
            if (name == "Value" && !format.Contains(':'))
            {
                return value.ToString(format, CultureInfo.InvariantCulture);
            }
            string[] path = name.Split('.');
            if (path is ["LocalContext", var part, .., "DisplayName"] && context.TryGetValue(part, out string? display))
            {
                return display;
            }
            understood = false;
            return "";
        });
        return understood ? filled : null;
    }

    [GeneratedRegex(@"\{(?<name>[^{}:]+)(?::(?<format>[^{}]*))?\}")]
    private static partial Regex Placeholder();

    // BBCode: an inline image is its tag followed by the picture's path; other tags wrap text.
    [GeneratedRegex(@"\[img[^\]]*\]\S+\s?|\[/?[a-z]+(=[^\]]*)?\]")]
    private static partial Regex Markup();

    private static string Plain(double number) => number.ToString("#,0.##", CultureInfo.InvariantCulture);

    private static IEnumerable<JsonElement> Objects(JsonElement root, string kind) => List(root, "Objects", kind);

    private static IEnumerable<JsonElement> List(JsonElement from, params string[] path) =>
        MelvorLevelUps.Items.Find(from, path) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : [];

    private static List<string> Ids(JsonElement entity, string list) =>
        List(entity, list).Select(entry => Text(entry, "Id")).OfType<string>().ToList();

    private static string? Text(JsonElement from, params string[] path) => MelvorLevelUps.Items.Text(from, path);

    private static double? Number(JsonElement from, params string[] path) => MelvorLevelUps.Items.Number(from, path);
}
