using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace MelvorLevelUps;

/// <summary>The Godot resource pack embedded in the game's executable: every file the game ships,
/// by its <c>res://</c> path. Written against pack format 4 (Godot 4.7), unencrypted.</summary>
internal sealed partial class GamePack : IDisposable
{
    private const uint PackMagic = 0x43504447; // "GDPC"
    private const uint EncryptedDirectory = 0x1;
    private const uint OffsetsRelativeToPack = 0x2;

    private readonly FileStream executable;
    private readonly Dictionary<string, (long Offset, int Size)> files;

    private GamePack(FileStream executable, Dictionary<string, (long Offset, int Size)> files)
    {
        this.executable = executable;
        this.files = files;
    }

    public static GamePack Open(string executablePath)
    {
        FileStream executable;
        try
        {
            // Share everything: this must never stop Steam from updating the game.
            executable = new FileStream(
                executablePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }
        catch (IOException e)
        {
            throw new GameDataException($"Could not open {executablePath}: {e.Message}", e);
        }

        try
        {
            return new GamePack(executable, Directory(executable));
        }
        catch (Exception e)
        {
            executable.Dispose();
            if (e is IOException)
            {
                throw new GameDataException("The game's resource pack ends early or can't be read.", e);
            }
            throw;
        }
    }

    /// <summary>The file at a <c>res://</c> path, or null when the pack has no such file.</summary>
    public byte[]? Read(string resourcePath)
    {
        if (!files.TryGetValue(WithoutScheme(resourcePath), out (long Offset, int Size) file))
        {
            return null;
        }
        byte[] content = new byte[file.Size];
        executable.Position = file.Offset;
        executable.ReadExactly(content);
        return content;
    }

    /// <summary>The picture behind a texture path such as <c>res://Assets/Items/Stick.png</c>, as
    /// the WebP file Godot stored for it. Null when there is none in that form.</summary>
    public byte[]? ReadTextureAsWebp(string texturePath)
    {
        // Godot replaces each source image with a .ctex file and leaves a note saying where it is.
        if (Read(texturePath + ".import") is not { } importNote)
        {
            return null;
        }
        Match imported = ImportedPath().Match(Encoding.UTF8.GetString(importNote));
        if (!imported.Success || Read(imported.Groups[1].Value) is not { } texture)
        {
            return null;
        }
        return Textures.WebpInside(texture);
    }

    public void Dispose() => executable.Dispose();

    [GeneratedRegex("^path=\"([^\"]+)\"", RegexOptions.Multiline)]
    private static partial Regex ImportedPath();

    private static string WithoutScheme(string resourcePath) =>
        resourcePath.StartsWith("res://", StringComparison.Ordinal) ? resourcePath[6..] : resourcePath;

    private static Dictionary<string, (long, int)> Directory(FileStream executable)
    {
        using var reader = new BinaryReader(executable, Encoding.UTF8, leaveOpen: true);
        long pack = PackSectionStart(reader);

        executable.Position = pack;
        if (reader.ReadUInt32() != PackMagic)
        {
            throw new GameDataException("The executable's pck section is not a Godot pack.");
        }
        uint format = reader.ReadUInt32();
        if (format != 4)
        {
            throw new GameDataException($"The game's resource pack is format {format}; only 4 is understood.");
        }
        executable.Position += 12; // engine version: major, minor, patch
        uint flags = reader.ReadUInt32();
        if ((flags & EncryptedDirectory) != 0)
        {
            throw new GameDataException("The game's resource pack is encrypted.");
        }
        long relativeTo = (flags & OffsetsRelativeToPack) != 0 ? pack : 0;
        long filesStart = relativeTo + reader.ReadInt64();
        long directoryStart = relativeTo + reader.ReadInt64();

        executable.Position = directoryStart;
        int count = reader.ReadInt32();
        var files = new Dictionary<string, (long, int)>(count);
        for (int i = 0; i < count; i++)
        {
            // Paths are padded with zero bytes to a multiple of four.
            string path = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32())).TrimEnd('\0');
            long offset = reader.ReadInt64();
            long size = reader.ReadInt64();
            executable.Position += 16 + 4; // MD5, then per-file flags
            files[path] = (filesStart + offset, checked((int)size));
        }
        return files;
    }

    // Godot's exporter puts the pack in a section of the Windows executable named "pck".
    private static long PackSectionStart(BinaryReader reader)
    {
        Stream executable = reader.BaseStream;
        executable.Position = 0x3C;
        long peHeader = reader.ReadUInt32();

        executable.Position = peHeader + 6;
        int sectionCount = reader.ReadUInt16();
        executable.Position = peHeader + 20;
        int optionalHeaderSize = reader.ReadUInt16();

        long sectionTable = peHeader + 24 + optionalHeaderSize;
        Span<byte> section = stackalloc byte[40];
        for (int i = 0; i < sectionCount; i++)
        {
            executable.Position = sectionTable + (40 * i);
            executable.ReadExactly(section);
            if (Encoding.ASCII.GetString(section[..8]).TrimEnd('\0') == "pck")
            {
                return BinaryPrimitives.ReadUInt32LittleEndian(section[20..]);
            }
        }
        throw new GameDataException("The executable has no embedded resource pack.");
    }
}

internal static class Textures
{
    /// <summary>The WebP file a Godot <c>.ctex</c> texture wraps, or null when the texture holds
    /// its pixels some other way.</summary>
    public static byte[]? WebpInside(ReadOnlySpan<byte> texture)
    {
        // A WebP file is a RIFF container: "RIFF", the length of what follows, then "WEBP".
        int riff = texture.IndexOf("RIFF"u8);
        if (riff < 0 || texture.Length < riff + 12 || !texture.Slice(riff + 8, 4).SequenceEqual("WEBP"u8))
        {
            return null;
        }
        long length = 8L + BinaryPrimitives.ReadUInt32LittleEndian(texture[(riff + 4)..]);
        return length <= texture.Length - riff ? texture.Slice(riff, (int)length).ToArray() : null;
    }
}
