using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MelvorLevelUps;

/// <summary>What this app needs from a Melvor Idle 2 save. Everything goes by full id
/// (<c>MelvorBase:Woodcutting</c>).</summary>
/// <param name="ExperienceBySkill">Every value is finite and not negative.</param>
/// <param name="ItemsFound">Every item the character has ever obtained.</param>
/// <param name="QuestCompleted">Every quest the save knows, and whether it is finished.</param>
/// <param name="MasteryTasksDoneBySkill">Per skill with a Mastery Guild, its finished tasks.</param>
internal sealed record Save(
    string Character,
    IReadOnlyDictionary<string, double> ExperienceBySkill,
    IReadOnlySet<string> ItemsFound,
    IReadOnlyDictionary<string, bool> QuestCompleted,
    IReadOnlyDictionary<string, IReadOnlySet<string>> MasteryTasksDoneBySkill);

internal sealed class SaveFormatException : Exception
{
    public SaveFormatException(string message) : base(message) { }

    public SaveFormatException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Reads a save file as the game wrote it in Early Access, November 2026. The format is
/// undocumented, so this knows only the places it needs: the header for the character name, each
/// skill's Experience and MasteryGuild components, the quest list, and the statistic counting how
/// many of each item were found. Strings are length-prefixed, as .NET's BinaryWriter writes them.</summary>
internal static partial class SaveReader
{
    private const int QuestStateCompleted = 3;

    public static Save Read(ReadOnlySpan<byte> file)
    {
        byte[] data = Decompress(file);
        List<SkillSection> skills = SkillSections(data);
        try
        {
            return new Save(
                Character(data),
                skills.ToDictionary(skill => skill.Id, skill => skill.Experience),
                ItemsFound(data),
                QuestCompleted(data),
                MasteryTasksDoneBySkill(data, skills));
        }
        catch (Exception e) when (e is EndOfStreamException or FormatException or ArgumentOutOfRangeException)
        {
            throw new SaveFormatException("Save ends in the middle of a record.", e);
        }
    }

    private static byte[] Decompress(ReadOnlySpan<byte> compressed)
    {
        var output = new ArrayBufferWriter<byte>();
        var decoder = new BrotliDecoder();
        try
        {
            while (true)
            {
                OperationStatus status = decoder.Decompress(
                    compressed, output.GetSpan(64 * 1024), out int consumed, out int written);
                output.Advance(written);
                compressed = compressed[consumed..];

                switch (status)
                {
                    case OperationStatus.DestinationTooSmall:
                        continue;
                    case OperationStatus.Done:
                        return output.WrittenSpan.ToArray();
                    case OperationStatus.NeedMoreData:
                        // Once the input is used up the decoder answers NeedMoreData even while
                        // it still holds decoded bytes that didn't fit, so only a call that
                        // writes nothing means it is empty.
                        if (written > 0)
                        {
                            continue;
                        }
                        // The game flushes its brotli stream but never finishes it, so this, not
                        // Done, is how every real save ends.
                        return output.WrittenSpan.ToArray();
                    case OperationStatus.InvalidData:
                        throw new SaveFormatException("Save is not brotli-compressed data.");
                    default:
                        throw new InvalidOperationException($"Unexpected brotli status {status}.");
                }
            }
        }
        finally
        {
            decoder.Dispose();
        }
    }

    private static BinaryReader ReaderAt(byte[] data, int position)
    {
        var reader = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
        reader.BaseStream.Position = position;
        return reader;
    }

    // Header: an int32 of unknown meaning, the save's 16-byte id, then the character name.
    private static string Character(byte[] data)
    {
        using BinaryReader reader = ReaderAt(data, 0);
        reader.ReadInt32();
        reader.ReadBytes(16);
        return reader.ReadString();
    }

    /// <param name="End">Just past the section, going by the size the save states for it.</param>
    private sealed record SkillSection(string Id, double Experience, int ExperienceEnd, int End);

    // A skill is stored as its id, two int32s (section size and component count), then its first
    // component: the string "Experience" (length 10, hence \n), an int32 size of 8, and a double.
    [GeneratedRegex(
        @"(?<id>[A-Za-z0-9_]+:[A-Za-z0-9_]+)(?<size>.{4}).{4}\nExperience\x08\x00\x00\x00(?<xp>.{8})",
        RegexOptions.Singleline)]
    private static partial Regex SkillExperience();

    private static List<SkillSection> SkillSections(byte[] data)
    {
        // Latin-1 maps every byte to one char, so match positions are byte offsets.
        string text = Encoding.Latin1.GetString(data);
        var skills = new List<SkillSection>();

        foreach (Match match in SkillExperience().Matches(text))
        {
            Group id = match.Groups["id"];
            bool lengthPrefixed = id.Index > 0 && data[id.Index - 1] == id.Length;
            if (!lengthPrefixed)
            {
                continue;
            }

            double experience = BinaryPrimitives.ReadDoubleLittleEndian(
                data.AsSpan(match.Groups["xp"].Index, sizeof(double)));
            if (!double.IsFinite(experience) || experience < 0)
            {
                throw new SaveFormatException($"{id.Value} has impossible experience {experience}.");
            }
            if (skills.Any(skill => skill.Id == id.Value))
            {
                throw new SaveFormatException($"{id.Value} appears twice in the save.");
            }

            Group size = match.Groups["size"];
            long end = size.Index + 4L + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(size.Index, 4));
            skills.Add(new SkillSection(
                id.Value, experience, match.Index + match.Length, (int)Math.Clamp(end, 0, data.Length)));
        }

        if (skills.Count == 0)
        {
            throw new SaveFormatException("No skills found; the save format has probably changed.");
        }
        return skills;
    }

    // The statistic's id. After it: an int32 size, an int32 count, then per item a double (how
    // many were found) followed by the item's id.
    private static ReadOnlySpan<byte> ItemsFoundStatistic => "\x18MelvorBase:BankItemFound"u8;

    private static HashSet<string> ItemsFound(byte[] data)
    {
        var items = new HashSet<string>();
        int statistic = data.AsSpan().IndexOf(ItemsFoundStatistic);
        if (statistic < 0)
        {
            // A character that has not found anything yet has no such statistic.
            return items;
        }

        using BinaryReader reader = ReaderAt(data, statistic + ItemsFoundStatistic.Length);
        reader.ReadInt32();
        int count = Count(reader, data);
        for (int i = 0; i < count; i++)
        {
            reader.ReadDouble();
            items.Add(reader.ReadString());
        }
        return items;
    }

    // The quest entity's id, its two int32s, then its "Quests" component. After that: an int32
    // size, an int32 count, then per quest its id, an int32 size, and a body that starts with an
    // int32 state: 0 not started, 1 in progress, 3 completed.
    [GeneratedRegex(@"\x11MelvorBase:Quests.{8}\x06Quests", RegexOptions.Singleline)]
    private static partial Regex QuestsComponent();

    private static Dictionary<string, bool> QuestCompleted(byte[] data)
    {
        var quests = new Dictionary<string, bool>();
        Match component = QuestsComponent().Match(Encoding.Latin1.GetString(data));
        if (!component.Success)
        {
            return quests;
        }

        using BinaryReader reader = ReaderAt(data, component.Index + component.Length);
        reader.ReadInt32();
        int count = Count(reader, data);
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            long bodyEnd = reader.ReadInt32() + reader.BaseStream.Position;
            quests[id] = reader.ReadInt32() == QuestStateCompleted;
            reader.BaseStream.Position = bodyEnd;
        }
        return quests;
    }

    // A skill's "MasteryGuild" component: an int32 size, a flag and, when it is set, the id of
    // the category being viewed, an int32 count, then per task its id, an int32 size, and a body:
    // a goal count byte, then per goal its id, an int32 size, a double of progress and a
    // completed flag.
    private static ReadOnlySpan<byte> MasteryGuildComponent => "\x0cMasteryGuild"u8;

    private static Dictionary<string, IReadOnlySet<string>> MasteryTasksDoneBySkill(
        byte[] data, List<SkillSection> skills)
    {
        var doneBySkill = new Dictionary<string, IReadOnlySet<string>>();
        foreach (SkillSection skill in skills)
        {
            int component = data.AsSpan(skill.ExperienceEnd, Math.Max(0, skill.End - skill.ExperienceEnd))
                .IndexOf(MasteryGuildComponent);
            if (component < 0)
            {
                continue;
            }

            using BinaryReader reader = ReaderAt(
                data, skill.ExperienceEnd + component + MasteryGuildComponent.Length);
            reader.ReadInt32();
            if (reader.ReadBoolean())
            {
                reader.ReadString();
            }

            var done = new HashSet<string>();
            int count = Count(reader, data);
            for (int i = 0; i < count; i++)
            {
                string task = reader.ReadString();
                long bodyEnd = reader.ReadInt32() + reader.BaseStream.Position;
                int goals = reader.ReadByte();
                bool allGoalsDone = goals > 0;
                for (int goal = 0; goal < goals; goal++)
                {
                    reader.ReadString();
                    long goalEnd = reader.ReadInt32() + reader.BaseStream.Position;
                    reader.ReadDouble();
                    allGoalsDone &= reader.ReadBoolean();
                    reader.BaseStream.Position = goalEnd;
                }
                if (allGoalsDone)
                {
                    done.Add(task);
                }
                reader.BaseStream.Position = bodyEnd;
            }
            doneBySkill[skill.Id] = done;
        }
        return doneBySkill;
    }

    private static int Count(BinaryReader reader, byte[] data)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > data.Length)
        {
            throw new SaveFormatException($"The save claims a list of {count} entries.");
        }
        return count;
    }
}
