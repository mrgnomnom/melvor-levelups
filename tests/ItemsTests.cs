using System.Collections.Generic;
using System.Text;
using Xunit;

namespace MelvorLevelUps.Tests;

public class ItemsTests
{
    // Shaped like the game's Data/Packages/MelvorBase.json, cut down to three items.
    private const string Package = """
        {
          "Namespace": "MelvorBase",
          "Objects": {
            "Currency": [{ "Id": "GoldPieces", "DisplayName": "Gold Pieces", "DisplayNameShort": "GP" }],
            "Item": [
              {
                "Id": "StoneSword",
                "DisplayName": { "Singular": "Stone Sword", "Plural": "Stone Swords" },
                "Description": null,
                "Icon": "res://Assets/Items/StoneSword.png",
                "SellsFor": { "Currency": "MelvorBase:GoldPieces", "Quantity": 1100 },
                "Capabilities": {
                  "MelvorBase:Equipment": {
                    "Requirements": [
                      { "Type": "MelvorBase:Level", "Data": { "Component": { "Entity": "MelvorBase:Attack", "Component": "Experience" }, "Level": 1 } }
                    ],
                    "Stats": { "Stats": [
                      { "Stat": "MelvorBase:AttackInterval", "Value": 2700 },
                      { "Stat": "MelvorBase:StabAttackBonus", "Value": 13 },
                      { "Stat": "MelvorBase:CrushDefenceBonus", "Value": -2 },
                      { "Stat": "MelvorBase:SlashAttackBonus", "Value": 0 }
                    ] }
                  }
                }
              },
              {
                "Id": "Beef",
                "DisplayName": { "Singular": "Beef", "Plural": "Beef" },
                "Description": "Tasty.",
                "Icon": "res://Assets/Items/Beef.png",
                "SellsFor": { "Currency": "MelvorBase:GoldPieces", "Quantity": 0 },
                "Capabilities": { "MelvorBase:Food": { "BaseHealing": 21, "Bonuses": null } }
              },
              {
                "Id": "NormalLog",
                "DisplayName": { "Singular": "Normal Log", "Plural": "Normal Logs" },
                "Description": null,
                "Icon": "res://Assets/Items/NormalLog.png",
                "SellsFor": { "Currency": "MelvorBase:SlayerCoins", "Quantity": 2 },
                "Capabilities": {}
              }
            ]
          }
        }
        """;

    private static IReadOnlyDictionary<string, Item> Parsed() => GameData.Parse(Encoding.UTF8.GetBytes(Package)).Items;

    [Fact]
    public void Items_are_keyed_by_full_id_and_carry_name_and_icon()
    {
        Item sword = Parsed()["MelvorBase:StoneSword"];

        Assert.Equal("Stone Sword", sword.Name);
        Assert.Equal("res://Assets/Items/StoneSword.png", sword.IconPath);
        Assert.Null(sword.Description);
    }

    [Fact]
    public void Equipment_lists_requirements_then_nonzero_stats_then_price()
    {
        Assert.Equal(
            [
                "Requires Attack 1",
                "Attack Interval 2.7s",
                "Stab Attack Bonus +13",
                "Crush Defence Bonus -2",
                "Sells for 1,100 GP",
            ],
            Parsed()["MelvorBase:StoneSword"].Details);
    }

    [Fact]
    public void Food_says_what_it_heals_and_a_worthless_item_has_no_price()
    {
        Item beef = Parsed()["MelvorBase:Beef"];

        Assert.Equal("Tasty.", beef.Description);
        Assert.Equal(["Heals 21"], beef.Details);
    }

    [Fact]
    public void A_currency_without_a_short_name_is_worded_from_its_id()
    {
        Assert.Equal(["Sells for 2 Slayer Coins"], Parsed()["MelvorBase:NormalLog"].Details);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{ \"Objects\": { \"Item\": [] } }")]
    [InlineData("{ \"Namespace\": \"MelvorBase\", \"Objects\": {} }")]
    public void Data_that_is_not_an_item_package_is_rejected(string json)
    {
        Assert.Throws<GameDataException>(() => GameData.Parse(Encoding.UTF8.GetBytes(json)));
    }

    [Theory]
    [InlineData("MelvorBase:StabAttackBonus", "Stab Attack Bonus")]
    [InlineData("MelvorBase:Woodcutting", "Woodcutting")]
    [InlineData("MelvorBase:Tier2Chest", "Tier2 Chest")]
    public void An_id_becomes_words(string id, string words)
    {
        Assert.Equal(words, Items.Words(id));
    }

    [Fact]
    public void A_webp_is_found_inside_a_godot_texture()
    {
        byte[] webp = [.. "RIFF"u8, 8, 0, 0, 0, .. "WEBP"u8, 1, 2, 3, 4];
        byte[] texture = [.. "GST2"u8, 0, 0, 0, 0, .. webp, 9, 9];

        Assert.Equal(webp, Textures.WebpInside(texture));
    }

    [Fact]
    public void A_texture_stored_some_other_way_has_no_webp()
    {
        Assert.Null(Textures.WebpInside([.. "GST2"u8, 0, 0, 0, 0, 0x89, 0x50, 0x4E, 0x47]));
    }
}
