using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace MelvorLevelUps.Tests;

/// <summary>What a fake save holds beyond its skills. Quest states are the save's own numbers:
/// 0 not started, 1 in progress, 3 completed.</summary>
internal sealed record FakeSaveExtras(
    string[]? ItemsFound = null,
    (string Quest, int State)[]? Quests = null,
    (string Skill, string Task, double Progress, bool Done)[]? MasteryTasks = null);

/// <summary>Builds save files laid out like the game's, as far as SaveReader's knowledge goes.</summary>
internal static class FakeSave
{
    public static byte[] Uncompressed(string character, params (string Skill, double Experience)[] skills) =>
        Uncompressed(character, new FakeSaveExtras(), skills);

    public static byte[] Uncompressed(
        string character, FakeSaveExtras extras, params (string Skill, double Experience)[] skills)
    {
        using var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes))
        {
            writer.Write(32);
            writer.Write(Guid.NewGuid().ToByteArray());
            writer.Write(character);
            writer.Write("Test");
            writer.Write(0L);

            if (extras.ItemsFound is { Length: > 0 } itemsFound)
            {
                writer.Write("MelvorBase:BankItemFound");
                writer.Write(2935); // size
                writer.Write(itemsFound.Length);
                foreach (string item in itemsFound)
                {
                    writer.Write(742.0); // how many were found
                    writer.Write(item);
                }
            }

            if (extras.Quests is { } quests)
            {
                writer.Write("MelvorBase:Quests");
                writer.Write(4200); // entity size
                writer.Write(2); // component count
                writer.Write("Quests");
                writer.Write(4121); // component size
                writer.Write(quests.Length);
                foreach ((string quest, int state) in quests)
                {
                    writer.Write(quest);
                    writer.Write(12); // body size
                    writer.Write(state);
                    writer.Write(3); // steps
                    writer.Write(0); // the steps' own data, cut short
                }
            }

            // The sidebar lists skill ids with no data after them; they must not read as skills.
            foreach ((string skill, _) in skills)
            {
                writer.Write(skill);
            }

            foreach ((string skill, double experience) in skills)
            {
                byte[] section = SkillSection(
                    experience, (extras.MasteryTasks ?? []).Where(task => task.Skill == skill).ToArray());
                writer.Write(skill);
                writer.Write(section.Length);
                writer.Write(section);
            }

            // Mastery records also pair a skill id with "Experience", in a different layout.
            foreach ((string skill, _) in skills)
            {
                writer.Write(skill);
                writer.Write("Experience");
                writer.Write(300);
                writer.Write(9.28);
            }
        }
        return bytes.ToArray();
    }

    private static byte[] SkillSection(
        double experience, (string Skill, string Task, double Progress, bool Done)[] masteryTasks)
    {
        using var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes))
        {
            writer.Write(10); // component count
            writer.Write("Experience");
            writer.Write(sizeof(double));
            writer.Write(experience);

            if (masteryTasks.Length > 0)
            {
                writer.Write("MasteryGuild");
                writer.Write(4957); // size
                writer.Write(true);
                writer.Write("MelvorBase:Novice"); // the category being viewed
                writer.Write(masteryTasks.Length + 1);

                writer.Write("MelvorBase:NeverStartedTask");
                writer.Write(2);
                writer.Write((byte)0); // no goals yet
                writer.Write((byte)1);

                foreach ((_, string task, double progress, bool done) in masteryTasks)
                {
                    writer.Write(task);
                    writer.Write(18);
                    writer.Write((byte)1); // goals
                    writer.Write("0");
                    writer.Write(10);
                    writer.Write(progress);
                    writer.Write(done);
                    writer.Write(!done);
                    writer.Write((byte)1);
                }
            }

            writer.Write("Toolbelt");
            writer.Write(0);
        }
        return bytes.ToArray();
    }

    /// <summary>Compressed the way the game does it: flushed but never finished.</summary>
    public static byte[] AsTheGameWritesIt(string character, params (string Skill, double Experience)[] skills) =>
        AsTheGameWritesIt(character, new FakeSaveExtras(), skills);

    public static byte[] AsTheGameWritesIt(
        string character, FakeSaveExtras extras, params (string Skill, double Experience)[] skills)
    {
        byte[] data = Uncompressed(character, extras, skills);
        byte[] compressed = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length) + 64];
        using var encoder = new BrotliEncoder(quality: 5, window: 22);
        encoder.Compress(data, compressed, out _, out int written, isFinalBlock: false);
        encoder.Flush(compressed.AsSpan(written), out int flushed);
        return compressed[..(written + flushed)];
    }

    public static byte[] Finished(string character, params (string Skill, double Experience)[] skills)
    {
        using var compressed = new MemoryStream();
        using (var brotli = new BrotliStream(compressed, CompressionLevel.Fastest))
        {
            brotli.Write(Uncompressed(character, skills));
        }
        return compressed.ToArray();
    }

    /// <summary>A save as SaveReader would return it, with nothing but skills; add the rest with
    /// a <c>with</c> expression.</summary>
    public static Save Parsed(string character, params (string Skill, double Experience)[] skills) =>
        new(
            character,
            skills.ToDictionary(skill => skill.Skill, skill => skill.Experience),
            new HashSet<string>(),
            new Dictionary<string, bool>(),
            new Dictionary<string, IReadOnlySet<string>>());

    public static Save WithItems(params string[] itemsFound) =>
        Parsed("Mr Gnome") with { ItemsFound = new HashSet<string>(itemsFound) };

    public static Save WithQuests(params (string Quest, bool Completed)[] quests) =>
        Parsed("Mr Gnome") with { QuestCompleted = quests.ToDictionary(quest => quest.Quest, quest => quest.Completed) };

    public static Save WithMasteryTasksDone(string skill, params string[] tasks) =>
        Parsed("Mr Gnome") with
        {
            MasteryTasksDoneBySkill = new Dictionary<string, IReadOnlySet<string>> { [skill] = new HashSet<string>(tasks) },
        };
}
