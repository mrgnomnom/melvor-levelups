using Xunit;

namespace MelvorLevelUps.Tests;

public class LevelUpsTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(82.99, 1)]
    [InlineData(83, 2)]
    [InlineData(173.99, 2)]
    [InlineData(174, 3)]
    [InlineData(13_034_430, 98)]
    [InlineData(13_034_431, 99)]
    [InlineData(104_273_167, 120)]
    public void Level_follows_the_RuneScape_experience_table(double experience, int level)
    {
        Assert.Equal(level, Level.ForExperience(experience));
    }

    [Fact]
    public void Crossing_a_level_boundary_is_a_level_up()
    {
        Save before = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Fishing", 82));
        Save after = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Fishing", 83));

        Assert.Equal([new LevelUp("MelvorBase:Fishing", 1, 2)], LevelUps.Between(before, after));
    }

    [Fact]
    public void Several_levels_gained_at_once_are_one_level_up()
    {
        Save before = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Fishing", 0));
        Save after = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Fishing", 300));

        Assert.Equal([new LevelUp("MelvorBase:Fishing", 1, 4)], LevelUps.Between(before, after));
    }

    [Fact]
    public void Experience_gained_within_a_level_is_not_a_level_up()
    {
        Save before = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Fishing", 83));
        Save after = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Fishing", 173));

        Assert.Empty(LevelUps.Between(before, after));
    }

    [Fact]
    public void A_skill_that_was_not_there_before_is_not_a_level_up()
    {
        Save before = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Fishing", 83));
        Save after = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Fishing", 83), ("MelvorBase:Mining", 5000));

        Assert.Empty(LevelUps.Between(before, after));
    }

    [Fact]
    public void Lost_experience_is_not_a_level_up()
    {
        Save before = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Fishing", 5000));
        Save after = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Fishing", 0));

        Assert.Empty(LevelUps.Between(before, after));
    }

    [Theory]
    [InlineData(9, 10)]
    [InlineData(29, 30)]
    [InlineData(98, 99)]
    [InlineData(99, 100)]
    [InlineData(119, 120)]
    public void Reaching_a_multiple_of_10_or_99_is_a_milestone(int from, int to)
    {
        Assert.True(new LevelUp("MelvorBase:Fishing", from, to).IsMilestone);
    }

    [Theory]
    [InlineData(28, 31)]
    [InlineData(97, 100)]
    [InlineData(91, 99)]
    public void Passing_a_multiple_of_10_or_99_in_one_go_is_a_milestone(int from, int to)
    {
        Assert.True(new LevelUp("MelvorBase:Fishing", from, to).IsMilestone);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(10, 11)]
    [InlineData(30, 39)]
    [InlineData(90, 98)]
    [InlineData(100, 109)]
    public void A_level_up_between_milestones_is_not_one(int from, int to)
    {
        Assert.False(new LevelUp("MelvorBase:Fishing", from, to).IsMilestone);
    }

    [Fact]
    public void An_item_not_found_before_is_new()
    {
        Save before = FakeSave.WithItems("MelvorBase:NormalLog");
        Save after = FakeSave.WithItems("MelvorBase:StoneSword", "MelvorBase:NormalLog", "MelvorBase:Ash");

        Assert.Equal(["MelvorBase:Ash", "MelvorBase:StoneSword"], NewItems.Between(before, after));
    }

    [Fact]
    public void Finding_more_of_a_known_item_is_not_new()
    {
        Save before = FakeSave.WithItems("MelvorBase:NormalLog");
        Save after = FakeSave.WithItems("MelvorBase:NormalLog");

        Assert.Empty(NewItems.Between(before, after));
    }

    [Fact]
    public void Nothing_is_new_when_the_earlier_save_had_no_item_list()
    {
        Save before = FakeSave.Parsed("Mr Gnome");
        Save after = FakeSave.WithItems("MelvorBase:NormalLog", "MelvorBase:Ash");

        Assert.Empty(NewItems.Between(before, after));
    }

    [Fact]
    public void A_quest_that_became_completed_is_news()
    {
        Save before = FakeSave.WithQuests(("MelvorBase:MQ1", true), ("MelvorBase:MQ2", false), ("MelvorBase:MQ3", false));
        Save after = FakeSave.WithQuests(("MelvorBase:MQ1", true), ("MelvorBase:MQ2", true), ("MelvorBase:MQ3", false));

        Assert.Equal(["MelvorBase:MQ2"], QuestsCompleted.Between(before, after));
    }

    [Fact]
    public void A_completed_quest_the_earlier_save_did_not_list_is_not_news()
    {
        Save before = FakeSave.WithQuests();
        Save after = FakeSave.WithQuests(("MelvorBase:MQ1", true));

        Assert.Empty(QuestsCompleted.Between(before, after));
    }

    [Fact]
    public void Level_ups_come_back_ordered_by_skill()
    {
        Save before = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Mining", 0), ("MelvorBase:Fishing", 0));
        Save after = FakeSave.Parsed("Mr Gnome", ("MelvorBase:Mining", 83), ("MelvorBase:Fishing", 83));

        Assert.Equal(
            [new LevelUp("MelvorBase:Fishing", 1, 2), new LevelUp("MelvorBase:Mining", 1, 2)],
            LevelUps.Between(before, after));
    }
}
