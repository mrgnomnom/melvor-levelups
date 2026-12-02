using Xunit;

namespace MelvorLevelUps.Tests;

public class AnnouncementTests
{
    private static readonly News Nothing = new([], [], [], []);

    [Fact]
    public void One_level_up_is_a_sentence_naming_the_new_level()
    {
        string text = Announcement.Text(
            "Mr Gnome", Nothing with { LevelUps = [new LevelUp("MelvorBase:Woodcutting", 64, 65)] });

        Assert.Equal("**Mr Gnome** reached level 65 in Woodcutting!", text);
    }

    [Fact]
    public void Several_level_ups_share_one_message()
    {
        string text = Announcement.Text(
            "Mr Gnome",
            Nothing with { LevelUps = [new LevelUp("MelvorBase:Fishing", 53, 54), new LevelUp("MelvorBase:Mining", 52, 55)] });

        Assert.Equal("**Mr Gnome** levelled up 2 skills:\n- Fishing 53 \u2192 54\n- Mining 52 \u2192 55", text);
    }

    [Fact]
    public void One_new_item_is_a_sentence_naming_it()
    {
        string text = Announcement.Text("Mr Gnome", Nothing with { NewItems = ["Stone Sword"] });

        Assert.Equal("**Mr Gnome** found a new item: Stone Sword", text);
    }

    [Fact]
    public void Several_new_items_are_listed_in_one_sentence()
    {
        string text = Announcement.Text("Mr Gnome", Nothing with { NewItems = ["Oak Log", "Stone Sword"] });

        Assert.Equal("**Mr Gnome** found 2 new items: Oak Log, Stone Sword", text);
    }

    [Fact]
    public void A_completed_quest_is_a_sentence_naming_it()
    {
        string text = Announcement.Text("Mr Gnome", Nothing with { QuestsCompleted = ["Pointy Preparation"] });

        Assert.Equal("**Mr Gnome** completed a quest: Pointy Preparation", text);
    }

    [Fact]
    public void A_mastery_rank_is_a_sentence_naming_it()
    {
        string text = Announcement.Text("Mr Gnome", Nothing with { MasteryRanks = ["Apprentice Miner"] });

        Assert.Equal("**Mr Gnome** earned a new mastery rank: Apprentice Miner", text);
    }

    [Fact]
    public void Everything_from_one_save_shares_one_message_a_line_per_kind()
    {
        string text = Announcement.Text(
            "Mr Gnome",
            new News(
                [new LevelUp("MelvorBase:Smithing", 1, 2)], ["Stone Sword"], ["Pointy Preparation"],
                ["Apprentice Miner", "Apprentice Smith"]));

        Assert.Equal(
            "**Mr Gnome** reached level 2 in Smithing!\n"
            + "**Mr Gnome** earned 2 new mastery ranks: Apprentice Miner, Apprentice Smith\n"
            + "**Mr Gnome** completed a quest: Pointy Preparation\n"
            + "**Mr Gnome** found a new item: Stone Sword",
            text);
    }

    [Fact]
    public void Each_kind_of_card_opens_with_its_own_sentence()
    {
        Assert.Equal("**Mr Gnome** achieved the Apprentice Miner Mastery!", Announcement.ForMasteryRank("Mr Gnome", "Apprentice Miner"));
        Assert.Equal("**Mr Gnome** completed the quest Pointy Preparation!", Announcement.ForQuest("Mr Gnome", "Pointy Preparation"));
        Assert.Equal("**Mr Gnome** found a new item: Stone Sword!", Announcement.ForNewItem("Mr Gnome", "Stone Sword"));
    }

    [Fact]
    public void News_with_only_carded_things_has_no_text()
    {
        Assert.Equal("", Announcement.Text("Mr Gnome", Nothing));
    }

    [Fact]
    public void News_with_nothing_in_it_is_not_news()
    {
        Assert.False(Nothing.Any);
        Assert.True((Nothing with { QuestsCompleted = ["Pointy Preparation"] }).Any);
    }
}
