using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MelvorLevelUps.Tests;

public class SaveReaderTests
{
    [Fact]
    public void Reads_character_and_experience_from_a_save_the_game_never_finished_compressing()
    {
        byte[] file = FakeSave.AsTheGameWritesIt(
            "Mr Gnome", ("MelvorBase:Woodcutting", 427260.82), ("MelvorBase:Fishing", 0));

        Save save = SaveReader.Read(file);

        Assert.Equal("Mr Gnome", save.Character);
        Assert.Equal(
            new Dictionary<string, double>
            {
                ["MelvorBase:Woodcutting"] = 427260.82,
                ["MelvorBase:Fishing"] = 0,
            },
            save.ExperienceBySkill);
    }

    [Fact]
    public void Reads_every_skill_of_a_save_far_bigger_than_its_compressed_size()
    {
        // A real save is about 60 KB on disk and 1 MB decompressed.
        (string Skill, double Experience)[] skills = Enumerable.Range(0, 5000)
            .Select(i => ($"MelvorBase:Skill{i}", (double)i))
            .ToArray();
        byte[] file = FakeSave.AsTheGameWritesIt("Mr Gnome", skills);

        Save save = SaveReader.Read(file);

        Assert.Equal(5000, save.ExperienceBySkill.Count);
        Assert.Equal(4999, save.ExperienceBySkill["MelvorBase:Skill4999"]);
    }

    [Fact]
    public void Reads_every_item_the_character_has_found()
    {
        byte[] file = FakeSave.AsTheGameWritesIt(
            "Mr Gnome",
            new FakeSaveExtras(ItemsFound: ["MelvorBase:NormalLog", "MelvorBase:StoneSword"]),
            ("MelvorBase:Mining", 1));

        Save save = SaveReader.Read(file);

        Assert.Equal(new HashSet<string> { "MelvorBase:NormalLog", "MelvorBase:StoneSword" }, save.ItemsFound);
    }

    [Fact]
    public void A_character_that_has_found_nothing_has_no_items()
    {
        byte[] file = FakeSave.AsTheGameWritesIt("Mr Gnome", ("MelvorBase:Mining", 1));

        Assert.Empty(SaveReader.Read(file).ItemsFound);
    }

    [Fact]
    public void Reads_which_quests_are_completed()
    {
        byte[] file = FakeSave.AsTheGameWritesIt(
            "Mr Gnome",
            new FakeSaveExtras(Quests: [("MelvorBase:MQ1", 3), ("MelvorBase:MQ2", 1), ("MelvorBase:MQ3", 0)]),
            ("MelvorBase:Mining", 1));

        Save save = SaveReader.Read(file);

        Assert.Equal(
            new Dictionary<string, bool>
            {
                ["MelvorBase:MQ1"] = true,
                ["MelvorBase:MQ2"] = false,
                ["MelvorBase:MQ3"] = false,
            },
            save.QuestCompleted);
    }

    [Fact]
    public void Reads_each_skills_finished_mastery_tasks()
    {
        byte[] file = FakeSave.AsTheGameWritesIt(
            "Mr Gnome",
            new FakeSaveExtras(MasteryTasks:
            [
                ("MelvorBase:Mining", "MelvorBase:MiningTask7", 250, true),
                ("MelvorBase:Mining", "MelvorBase:MiningTask8", 83, false),
                ("MelvorBase:Fishing", "MelvorBase:FishingTask10", 200, true),
            ]),
            ("MelvorBase:Mining", 1), ("MelvorBase:Fishing", 1), ("MelvorBase:Attack", 1));

        Save save = SaveReader.Read(file);

        Assert.Equal(["MelvorBase:Fishing", "MelvorBase:Mining"], save.MasteryTasksDoneBySkill.Keys.Order());
        Assert.Equal(new HashSet<string> { "MelvorBase:MiningTask7" }, save.MasteryTasksDoneBySkill["MelvorBase:Mining"]);
        Assert.Equal(new HashSet<string> { "MelvorBase:FishingTask10" }, save.MasteryTasksDoneBySkill["MelvorBase:Fishing"]);
    }

    [Fact]
    public void A_save_without_quests_or_mastery_has_none()
    {
        Save save = SaveReader.Read(FakeSave.AsTheGameWritesIt("Mr Gnome", ("MelvorBase:Mining", 1)));

        Assert.Empty(save.QuestCompleted);
        Assert.Empty(save.MasteryTasksDoneBySkill);
    }

    [Fact]
    public void Reads_a_properly_finished_brotli_stream_too()
    {
        byte[] file = FakeSave.Finished("Mr Gnome", ("MelvorBase:Mining", 123865.72));

        Save save = SaveReader.Read(file);

        Assert.Equal(123865.72, save.ExperienceBySkill["MelvorBase:Mining"]);
    }

    [Fact]
    public void Rejects_a_file_that_is_not_brotli()
    {
        byte[] file = FakeSave.Uncompressed("Mr Gnome", ("MelvorBase:Mining", 1));

        Assert.Throws<SaveFormatException>(() => SaveReader.Read(file));
    }

    [Fact]
    public void Rejects_an_empty_file()
    {
        Assert.Throws<SaveFormatException>(() => SaveReader.Read([]));
    }

    [Fact]
    public void Rejects_a_save_with_no_skills()
    {
        byte[] file = FakeSave.AsTheGameWritesIt("Mr Gnome");

        Assert.Throws<SaveFormatException>(() => SaveReader.Read(file));
    }

    [Fact]
    public void Rejects_experience_that_is_not_a_number()
    {
        byte[] file = FakeSave.AsTheGameWritesIt("Mr Gnome", ("MelvorBase:Mining", double.NaN));

        Assert.Throws<SaveFormatException>(() => SaveReader.Read(file));
    }
}
