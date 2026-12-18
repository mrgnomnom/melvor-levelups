using System;
using System.Collections.Generic;
using System.Linq;

namespace MelvorLevelUps;

internal static class Level
{
    /// <summary>The save stores experience only. This is the RuneScape curve: level 2 at 83, level
    /// 99 at 13,034,431. It gave the level the game showed for all 13 trained skills checked, but
    /// the game's own thresholds can sit a few experience lower (it shows 4,842,292 for level 89,
    /// this says 4,842,295), so a level-up can be announced one save late.</summary>
    /// <param name="experience">Finite and not negative, as <see cref="SaveReader"/> guarantees.</param>
    public static int ForExperience(double experience)
    {
        int level = 1;
        double points = 0;
        while (true)
        {
            points += Math.Floor(level + 300 * Math.Pow(2, level / 7.0));
            double neededForNextLevel = Math.Floor(points / 4);
            if (experience < neededForNextLevel)
            {
                return level;
            }
            level++;
        }
    }
}

internal static class NewItems
{
    /// <summary>Ids of items found for the first time between two saves, in id order. Nothing
    /// when <paramref name="before"/> has no items at all: a save read without its item list
    /// would otherwise turn the whole collection into news on the next read.</summary>
    public static IReadOnlyList<string> Between(Save before, Save after) =>
        before.ItemsFound.Count == 0
            ? []
            : after.ItemsFound.Except(before.ItemsFound).OrderBy(id => id, StringComparer.Ordinal).ToList();
}

internal static class QuestsCompleted
{
    /// <summary>Ids of quests finished between two saves, in id order. A quest the earlier save
    /// didn't list is not news: there is nothing to compare it with.</summary>
    public static IReadOnlyList<string> Between(Save before, Save after) =>
        after.QuestCompleted
            .Where(quest => quest.Value
                && before.QuestCompleted.TryGetValue(quest.Key, out bool wasCompleted) && !wasCompleted)
            .Select(quest => quest.Key)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
}

internal sealed record LevelUp(string Skill, int From, int To)
{
    /// <summary>Whether this reached or passed a level worth a screenshot: a multiple of 10, or
    /// 99. Passing counts because several levels can arrive in one save, after time away.</summary>
    public bool IsMilestone => To / 10 > From / 10 || (From < 99 && To >= 99);
}

internal static class LevelUps
{
    /// <summary>Skills whose level is higher in <paramref name="after"/>, ordered by skill id.
    /// A skill missing from <paramref name="before"/> is not a level-up: there is nothing to
    /// compare it with.</summary>
    public static IReadOnlyList<LevelUp> Between(Save before, Save after)
    {
        var levelUps = new List<LevelUp>();
        foreach ((string skill, double experience) in after.ExperienceBySkill)
        {
            if (!before.ExperienceBySkill.TryGetValue(skill, out double earlier))
            {
                continue;
            }

            int from = Level.ForExperience(earlier);
            int to = Level.ForExperience(experience);
            if (to > from)
            {
                levelUps.Add(new LevelUp(skill, from, to));
            }
        }
        return levelUps.OrderBy(levelUp => levelUp.Skill, StringComparer.Ordinal).ToList();
    }
}
