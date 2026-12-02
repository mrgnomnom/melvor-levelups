using System.Collections.Generic;
using System.Linq;

namespace MelvorLevelUps;

/// <summary>Everything worth announcing that changed between two reads of one save. The three
/// name lists hold display names.</summary>
internal sealed record News(
    IReadOnlyList<LevelUp> LevelUps,
    IReadOnlyList<string> NewItems,
    IReadOnlyList<string> QuestsCompleted,
    IReadOnlyList<string> MasteryRanks)
{
    public bool Any => LevelUps.Count + NewItems.Count + QuestsCompleted.Count + MasteryRanks.Count > 0;
}

internal static class Announcement
{
    /// <summary>The Discord message for one save's news, a line per kind. Several of a kind
    /// happen when the game applies offline progress, so they share the line.</summary>
    public static string Text(string character, News news)
    {
        var parts = new List<string>();

        if (news.LevelUps.Count == 1)
        {
            LevelUp only = news.LevelUps[0];
            parts.Add($"**{character}** reached level {only.To} in {Items.Words(only.Skill)}!");
        }
        else if (news.LevelUps.Count > 1)
        {
            IEnumerable<string> lines = news.LevelUps.Select(
                levelUp => $"- {Items.Words(levelUp.Skill)} {levelUp.From} \u2192 {levelUp.To}");
            parts.Add($"**{character}** levelled up {news.LevelUps.Count} skills:\n{string.Join('\n', lines)}");
        }

        AddNames(parts, character, news.MasteryRanks, "earned a new mastery rank", "earned {0} new mastery ranks");
        AddNames(parts, character, news.QuestsCompleted, "completed a quest", "completed {0} quests");
        AddNames(parts, character, news.NewItems, "found a new item", "found {0} new items");

        return string.Join('\n', parts);
    }

    /// <summary>The sentences that open a card. A card tells its own news, so the message text
    /// leaves out whatever has one.</summary>
    public static string ForNewItem(string character, string item) => $"**{character}** found a new item: {item}!";

    public static string ForQuest(string character, string quest) => $"**{character}** completed the quest {quest}!";

    public static string ForMasteryRank(string character, string rank) => $"**{character}** achieved the {rank} Mastery!";

    private static void AddNames(
        List<string> parts, string character, IReadOnlyList<string> names, string one, string several)
    {
        if (names.Count == 1)
        {
            parts.Add($"**{character}** {one}: {names[0]}");
        }
        else if (names.Count > 1)
        {
            parts.Add($"**{character}** {string.Format(several, names.Count)}: {string.Join(", ", names)}");
        }
    }
}
