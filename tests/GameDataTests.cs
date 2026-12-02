using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace MelvorLevelUps.Tests;

public class GameDataTests
{
    // Shaped like the game's Data/Packages/MelvorBase.json: one quest, and a Mining guild of four
    // tasks worth 1 + 1 + 3 + 5 = 10 points with ranks at 0%, 20% and 100%.
    private const string Package = """
        {
          "Namespace": "MelvorBase",
          "ComponentModifierDescriptions": [
            { "Key": { "Stat": { "StatsType": "MelvorBase:Experience", "Name": "PercentXPGained" }, "LocalContextObjectCombination": ["Component"] },
              "TemplateString": "{Value:+0.##%;-#.##%} {LocalContext.Component.Entity.DisplayName} XP" },
            { "Key": { "Stat": { "StatsType": "MelvorBase:MiningAction", "Name": "FlatProductQuantity" }, "LocalContextObjectCombination": ["Component", "Item"] },
              "TemplateString": "{Value:+0;-#} base {LocalContext.Item.DisplayName} quantity gained in {LocalContext.Component.Entity.DisplayName}" },
            { "Key": { "Stat": { "StatsType": "MelvorBase:MiningAction", "Name": "FlatInterval" }, "LocalContextObjectCombination": ["Component"] },
              "TemplateString": "{Value:cond:<0?|>=0?+}{Value:intervaltime:} interval in {LocalContext.Component.Entity.DisplayName}" }
          ],
          "Objects": {
            "Currency": [{ "Id": "GoldPieces", "DisplayName": "Gold Pieces", "DisplayNameShort": "GP" }],
            "Item": [
              { "Id": "StoneArrows", "DisplayName": { "Singular": "Stone Arrow", "Plural": "Stone Arrows" }, "Description": null, "Icon": "res://Assets/Items/StoneArrows.png", "SellsFor": null, "Capabilities": {} }
            ],
            "QuestCategory": [{ "Id": "Act1", "DisplayName": "Act 1", "Icon": "res://Assets/Quests/MainQuest.png" }],
            "Quest": [
              { "Id": "MQ1", "DisplayName": "Pointy Preparation", "Description": "A concerned citizen.", "Category": "MelvorBase:Act1",
                "Rewards": { "Items": [{ "Item": "MelvorBase:StoneArrows", "Quantity": 150 }], "Currency": [{ "Currency": "MelvorBase:GoldPieces", "Quantity": 2000 }], "CustomRewards": null } }
            ],
            "MasteryGuildCategory": [{ "Id": "Novice", "BasePoints": 1 }, { "Id": "Adept", "BasePoints": 3 }, { "Id": "Intermediate", "BasePoints": 5 }],
            "MasteryGuildTask": [
              { "Id": "MiningTask1", "Category": "MelvorBase:Novice" },
              { "Id": "MiningTask2", "Category": "MelvorBase:Novice" },
              { "Id": "MiningTask3", "Category": "MelvorBase:Adept" },
              { "Id": "MiningTask4", "Category": "MelvorBase:Intermediate" }
            ],
            "MasteryGuildRank": [
              { "Id": "ExpertMiner", "DisplayName": "Expert Miner", "PointPercentRequired": 1 },
              { "Id": "MiningInitiate", "DisplayName": "Mining Initiate", "PointPercentRequired": 0 },
              { "Id": "ApprenticeMiner", "DisplayName": "Apprentice Miner", "PointPercentRequired": 0.2 }
            ],
            "MasteryGuildBonus": [
              { "Id": "MiningRank2", "CustomDescription": null,
                "Requirements": [{ "Type": "MelvorBase:MasteryGuildRank", "Data": { "Rank": "MelvorBase:ApprenticeMiner" } }],
                "Rewards": { "Bonuses": { "Global": [], "Component": [
                  { "Stat": { "StatsType": "MelvorBase:Experience", "Name": "PercentXPGained" }, "Value": 0.1,
                    "LocalContext": { "Component": { "Entity": "MelvorBase:Mining", "Component": "Experience" } } },
                  { "Stat": { "StatsType": "MelvorBase:MiningAction", "Name": "FlatProductQuantity" }, "Value": 1,
                    "LocalContext": { "Component": { "Entity": "MelvorBase:Mining", "Component": "Action" }, "Recipe": null, "Item": "MelvorBase:StoneArrows" } },
                  { "Stat": { "StatsType": "MelvorBase:MiningAction", "Name": "FlatInterval" }, "Value": -200,
                    "LocalContext": { "Component": { "Entity": "MelvorBase:Mining", "Component": "Action" } } }
                ] } } },
              { "Id": "MiningRank7", "CustomDescription": "Unlocks an extra [color=#FFD16D]Toolbelt Slot[/color] in the [img height=1.25em]res://Assets/Icons/Shop_64.png Shop",
                "Requirements": [{ "Type": "MelvorBase:MasteryGuildRank", "Data": { "Rank": "MelvorBase:ExpertMiner" } }],
                "Rewards": { "Bonuses": null } }
            ]
          },
          "EntityConfig": {
            "MelvorBase:Mining": {
              "MasteryGuildRanks": [{ "Priority": 0, "Id": "MelvorBase:MiningInitiate" }, { "Priority": 0, "Id": "MelvorBase:ApprenticeMiner" }, { "Priority": 0, "Id": "MelvorBase:ExpertMiner" }],
              "MasteryGuildTasks": [{ "Priority": 1, "Id": "MelvorBase:MiningTask1" }, { "Priority": 2, "Id": "MelvorBase:MiningTask2" }, { "Priority": 3, "Id": "MelvorBase:MiningTask3" }, { "Priority": 4, "Id": "MelvorBase:MiningTask4" }]
            },
            "MelvorBase:Bank": { "MasteryGuildRanks": [], "MasteryGuildTasks": [] }
          }
        }
        """;

    private static GameData Parsed() => GameData.Parse(Encoding.UTF8.GetBytes(Package));

    private static int MiningRank(params string[] tasksDone) =>
        Parsed().MasteryGuildBySkill["MelvorBase:Mining"].RankIndex(new HashSet<string>(tasksDone));

    [Fact]
    public void A_quest_has_its_name_description_category_icon_and_rewards()
    {
        Quest quest = Parsed().Quests["MelvorBase:MQ1"];

        Assert.Equal("Pointy Preparation", quest.Name);
        Assert.Equal("A concerned citizen.", quest.Description);
        Assert.Equal("res://Assets/Quests/MainQuest.png", quest.IconPath);
        Assert.Equal(["150 Stone Arrow", "2,000 GP"], quest.Rewards);
    }

    [Fact]
    public void Only_entities_with_tasks_and_ranks_have_a_mastery_guild()
    {
        Assert.Equal(["MelvorBase:Mining"], Parsed().MasteryGuildBySkill.Keys);
    }

    [Fact]
    public void A_guilds_ranks_run_from_lowest_to_highest_and_its_icon_is_the_skills()
    {
        MasteryGuild guild = Parsed().MasteryGuildBySkill["MelvorBase:Mining"];

        Assert.Equal(["Mining Initiate", "Apprentice Miner", "Expert Miner"], guild.Ranks.Select(rank => rank.Name));
        Assert.Equal("res://Assets/Icons/Mining.png", guild.IconPath);
    }

    [Fact]
    public void Rank_follows_the_share_of_points_earned()
    {
        Assert.Equal(0, MiningRank());
        Assert.Equal(0, MiningRank("MelvorBase:MiningTask1"));
        Assert.Equal(1, MiningRank("MelvorBase:MiningTask1", "MelvorBase:MiningTask2"));
        Assert.Equal(1, MiningRank("MelvorBase:MiningTask3", "MelvorBase:MiningTask4"));
        Assert.Equal(2, MiningRank("MelvorBase:MiningTask1", "MelvorBase:MiningTask2", "MelvorBase:MiningTask3", "MelvorBase:MiningTask4"));
    }

    [Fact]
    public void A_task_the_guild_does_not_list_earns_nothing()
    {
        Assert.Equal(0, MiningRank("MelvorBase:FishingTask1", "MelvorBase:FishingTask2", "MelvorBase:FishingTask3"));
    }

    [Fact]
    public void A_ranks_bonuses_are_worded_from_the_games_templates()
    {
        MasteryRank apprentice = Parsed().MasteryGuildBySkill["MelvorBase:Mining"].Ranks[1];

        Assert.Equal(
            [
                "+10% Mining XP",
                "+1 base Stone Arrow quantity gained in Mining",
                // Its template uses a formatter this app doesn't know, so it is worded from the stat's name.
                "Flat Interval -200",
            ],
            apprentice.Bonuses);
    }

    [Fact]
    public void A_custom_bonus_description_is_used_without_its_markup()
    {
        MasteryRank expert = Parsed().MasteryGuildBySkill["MelvorBase:Mining"].Ranks[2];

        Assert.Equal(["Unlocks an extra Toolbelt Slot in the Shop"], expert.Bonuses);
    }

    [Fact]
    public void The_lowest_rank_unlocks_nothing()
    {
        Assert.Empty(Parsed().MasteryGuildBySkill["MelvorBase:Mining"].Ranks[0].Bonuses);
    }
}
