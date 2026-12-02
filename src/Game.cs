using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace MelvorLevelUps;

internal sealed class GameStartException(string message, Exception inner) : Exception(message, inner);

internal sealed class ScreenshotException(string message) : Exception(message);

/// <summary>The running Melvor Idle 2 process: whether it exists, starting it, and its window.</summary>
internal static class Game
{
    private const string ProcessName = "Melvor2";

    private const uint ClientOnly = 0x1;

    // Without this, PrintWindow returns black for windows drawn by the GPU, as the game's is.
    private const uint RenderFullContent = 0x2;

    private static readonly IntPtr PerMonitorAwareV2 = new(-4);

    static Game()
    {
        // Otherwise Windows reports the window's size in scaled units on a high-DPI display and
        // the screenshot comes out cropped. Failure means awareness was already set, which is fine.
        SetProcessDpiAwarenessContext(PerMonitorAwareV2);
    }

    public static bool IsRunning()
    {
        Process[] processes = Process.GetProcessesByName(ProcessName);
        foreach (Process process in processes)
        {
            process.Dispose();
        }
        return processes.Length > 0;
    }

    /// <summary>Where the running game's executable is, or null when it isn't running.</summary>
    public static string? ExecutablePath()
    {
        Process[] processes = Process.GetProcessesByName(ProcessName);
        try
        {
            return processes.FirstOrDefault()?.MainModule?.FileName;
        }
        catch (Win32Exception)
        {
            // The process ended, or belongs to another user, between being listed and being asked.
            return null;
        }
        finally
        {
            foreach (Process process in processes)
            {
                process.Dispose();
            }
        }
    }

    /// <summary>Starts the game from the command line Steam passes for <c>%command%</c>: the
    /// executable, then its arguments. The working directory and environment are inherited,
    /// because Steam sets both up for the game.</summary>
    public static void Start(string[] command)
    {
        var start = new ProcessStartInfo(command[0]) { UseShellExecute = false };
        foreach (string argument in command.Skip(1))
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using Process? game = Process.Start(start);
        }
        catch (Win32Exception e)
        {
            throw new GameStartException($"Could not start {command[0]}: {e.Message}", e);
        }
    }

    /// <summary>A PNG of the game window's contents, taken from the window itself so nothing in
    /// front of it can end up in the picture. Null when there is nothing to capture: the game
    /// isn't running, or its window is minimized.</summary>
    public static byte[]? CapturePng()
    {
        IntPtr window = FindWindow();
        if (window == IntPtr.Zero || IsIconic(window))
        {
            return null;
        }
        if (!GetClientRect(window, out Rect client) || client.Right <= 0 || client.Bottom <= 0)
        {
            return null;
        }

        using var bitmap = new Bitmap(client.Right, client.Bottom);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            IntPtr deviceContext = graphics.GetHdc();
            try
            {
                if (!PrintWindow(window, deviceContext, ClientOnly | RenderFullContent))
                {
                    throw new ScreenshotException("Windows refused to draw the game window.");
                }
            }
            finally
            {
                graphics.ReleaseHdc(deviceContext);
            }
        }

        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        return png.ToArray();
    }

    private static IntPtr FindWindow()
    {
        Process[] processes = Process.GetProcessesByName(ProcessName);
        try
        {
            return processes
                .Select(process => process.MainWindowHandle)
                .FirstOrDefault(handle => handle != IntPtr.Zero);
        }
        finally
        {
            foreach (Process process in processes)
            {
                process.Dispose();
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr window, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr window, IntPtr deviceContext, uint flags);
}
