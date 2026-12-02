using System;
using System.Collections.Generic;
using System.Linq;

namespace MelvorLevelUps;

/// <summary>What the installed game knows about the things this app announces: names, tooltip
/// text, icons and Mastery Guild rules, read from the game's own files so it is always the
/// version being played.</summary>
internal sealed class InstalledGame : IDisposable
{
    private const string DataPath = "Data/Packages/MelvorBase.json";

    private readonly GamePack? pack;
    private readonly GameData data;

    private InstalledGame(GamePack? pack, GameData data)
    {
        this.pack = pack;
        this.data = data;
    }

    /// <summary>Knows nothing. Items and quests are then announced by a name made from their id,
    /// without cards, and mastery ranks not at all.</summary>
    public static InstalledGame Unknown { get; } = new(null, GameData.Empty);

    public static InstalledGame Load(string gameExecutablePath)
    {
        GamePack pack = GamePack.Open(gameExecutablePath);
        try
        {
            byte[] json = pack.Read(DataPath)
                ?? throw new GameDataException($"The game's resource pack has no {DataPath}.");
            return new InstalledGame(pack, GameData.Parse(json));
        }
        catch
        {
            pack.Dispose();
            throw;
        }
    }

    public string ItemName(string itemId) =>
        data.Items.TryGetValue(itemId, out Item? item) ? item.Name : Items.Words(itemId);

    public string QuestName(string questId) =>
        data.Quests.TryGetValue(questId, out Quest? quest) ? quest.Name : Items.Words(questId);

    /// <summary>The quest as a Discord card, or null for a quest the game data doesn't describe.</summary>
    public Card? QuestCard(string character, string questId)
    {
        if (!data.Quests.TryGetValue(questId, out Quest? quest))
        {
            return null;
        }

        var lines = new List<string> { Announcement.ForQuest(character, quest.Name) };
        if (quest.Description is not null)
        {
            lines.Add($"*{quest.Description}*");
        }
        if (quest.Rewards.Count > 0)
        {
            lines.Add($"Rewards: {string.Join(", ", quest.Rewards)}");
        }
        return new Card(quest.Name, string.Join('\n', lines), pack?.ReadTextureAsWebp(quest.IconPath));
    }

    /// <summary>The mastery ranks reached between two saves, one per skill that moved up, in name
    /// order: the rank's name, and a card listing what the rank unlocks.</summary>
    public IReadOnlyList<(string Name, Card Card)> MasteryRanksReached(Save before, Save after)
    {
        var reached = new List<(string Name, Card Card)>();
        foreach ((string skill, IReadOnlySet<string> doneAfter) in after.MasteryTasksDoneBySkill)
        {
            if (data.MasteryGuildBySkill.TryGetValue(skill, out MasteryGuild? guild)
                && before.MasteryTasksDoneBySkill.TryGetValue(skill, out IReadOnlySet<string>? doneBefore)
                && guild.RankIndex(doneAfter) is var index
                && index > guild.RankIndex(doneBefore))
            {
                reached.Add((guild.Ranks[index].Name, RankCard(after.Character, guild, index)));
            }
        }
        return reached.OrderBy(rank => rank.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>One card of each kind for a save, to show what announcements look like: an item
    /// it has found, a quest it has completed, and the first mastery rank above the lowest.</summary>
    public IReadOnlyList<Card> SampleCards(Save save)
    {
        var cards = new List<Card?>
        {
            save.ItemsFound.Order(StringComparer.Ordinal).Select(item => ItemCard(save.Character, item)).OfType<Card>().LastOrDefault(),
            save.QuestCompleted.Where(quest => quest.Value).Select(quest => QuestCard(save.Character, quest.Key)).OfType<Card>().FirstOrDefault(),
            save.MasteryTasksDoneBySkill.Keys.Order(StringComparer.Ordinal)
                .Where(skill => data.MasteryGuildBySkill.TryGetValue(skill, out MasteryGuild? guild) && guild.Ranks.Count > 1)
                .Select(skill => RankCard(save.Character, data.MasteryGuildBySkill[skill], 1))
                .LastOrDefault(),
        };
        return cards.OfType<Card>().ToList();
    }

    private Card RankCard(string character, MasteryGuild guild, int index)
    {
        MasteryRank rank = guild.Ranks[index];
        IEnumerable<string> lines = rank.Bonuses.Prepend(Announcement.ForMasteryRank(character, rank.Name));
        return new Card(rank.Name, string.Join('\n', lines), pack?.ReadTextureAsWebp(guild.IconPath));
    }

    /// <summary>The item's tooltip as a Discord card, or null for an item the game data doesn't
    /// describe.</summary>
    public Card? ItemCard(string character, string itemId)
    {
        if (!data.Items.TryGetValue(itemId, out Item? item))
        {
            return null;
        }

        var lines = new List<string> { Announcement.ForNewItem(character, item.Name) };
        if (item.Description is not null)
        {
            lines.Add($"*{item.Description}*");
        }
        lines.AddRange(item.Details);
        return new Card(item.Name, string.Join('\n', lines), pack?.ReadTextureAsWebp(item.IconPath));
    }

    public void Dispose() => pack?.Dispose();
}
