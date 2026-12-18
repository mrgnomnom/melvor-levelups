using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MelvorLevelUps;

internal static class Program
{
    // The game rewrites its save every 10 seconds, so this adds at most 2 more to the delay.
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    private static async Task<int> Main(string[] args)
    {
        Log.Start();
        try
        {
            return await RunAsync(args);
        }
        catch (Exception e)
        {
            // There is no console to show the crash, so it goes to the log before the process dies.
            Log.Write($"Crashed: {e}");
            throw;
        }
    }

    private static async Task<int> RunAsync(string[] args)
    {
        // "--test-post" alone uses the running game; a game executable path after it lets the
        // card be tried while the game is closed.
        bool testPost = args is ["--test-post"] or ["--test-post", _];
        string? gameExecutable = testPost
            ? (args.Length > 1 ? args[1] : Game.ExecutablePath())
            : (args.Length > 0 ? args[0] : Game.ExecutablePath());
        if (!testPost && args.Length > 0)
        {
            // Steam's launch options put the game's own command line here. The game is started
            // before anything else that can fail, so a problem in this app never keeps it from opening.
            try
            {
                Game.Start(args);
            }
            catch (GameStartException e)
            {
                Log.Write(e.Message);
                return 1;
            }
        }

        Config config;
        try
        {
            config = Config.FromEnvironment();
        }
        catch (ConfigException e)
        {
            Log.Write(e.Message);
            return 1;
        }

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using InstalledGame game = LoadGame(gameExecutable);
        if (testPost)
        {
            return await TestPostAsync(config, http, game);
        }

        Log.Write($"Watching saves under {config.SaveRoot}");
        await WatchWhileGameRunsAsync(config, http, game);
        Log.Write("The game is not running, stopping");
        return 0;
    }

    // Without the game's own data, items and quests are still announced, by a name made from
    // their id; only cards and mastery ranks are lost.
    private static InstalledGame LoadGame(string? gameExecutable)
    {
        if (gameExecutable is null)
        {
            Log.Write("The game is not running, so its data was not read: no item cards or mastery ranks");
            return InstalledGame.Unknown;
        }
        try
        {
            return InstalledGame.Load(gameExecutable);
        }
        catch (GameDataException e)
        {
            Log.Write($"No item cards or mastery ranks: {e.Message}");
            return InstalledGame.Unknown;
        }
    }

    private static async Task WatchWhileGameRunsAsync(Config config, HttpClient http, InstalledGame game)
    {
        // Both keyed by save path. A save that can't be read keeps its last good baseline.
        var lastWrite = new Dictionary<string, DateTime>();
        var baseline = new Dictionary<string, Save>();

        using var timer = new PeriodicTimer(PollInterval);
        bool gameRunning;
        do
        {
            // Asked before reading, so the save the game writes as it closes still gets read.
            gameRunning = Game.IsRunning();

            foreach (string path in Directory.EnumerateFiles(config.SaveRoot, "*.sav", SearchOption.AllDirectories))
            {
                DateTime written = File.GetLastWriteTimeUtc(path);
                if (lastWrite.TryGetValue(path, out DateTime seen) && seen == written)
                {
                    continue;
                }

                Save save;
                try
                {
                    save = SaveReader.Read(await ReadWithoutLockingAsync(path));
                }
                catch (IOException e)
                {
                    // Usually the game is mid-write. lastWrite is left alone so the next poll retries.
                    Log.Write($"Could not read {Path.GetFileName(path)}, will retry: {e.Message}");
                    continue;
                }
                catch (SaveFormatException e)
                {
                    // Retrying the same bytes can't help; wait for the game's next write.
                    lastWrite[path] = written;
                    Log.Write($"Could not understand {Path.GetFileName(path)}: {e.Message}");
                    continue;
                }
                lastWrite[path] = written;

                if (baseline.TryGetValue(path, out Save? before))
                {
                    IReadOnlyList<LevelUp> levelUps = LevelUps.Between(before, save);
                    var ranks = game.MasteryRanksReached(before, save)
                        .Select(rank => (rank.Name, Card: (Card?)rank.Card)).ToList();
                    var quests = QuestsCompleted.Between(before, save)
                        .Select(quest => (Name: game.QuestName(quest), Card: game.QuestCard(save.Character, quest))).ToList();
                    var newItems = NewItems.Between(before, save)
                        .Select(item => (Name: game.ItemName(item), Card: game.ItemCard(save.Character, item))).ToList();

                    var everything = new News(levelUps, Names(newItems), Names(quests), Names(ranks));
                    if (everything.Any)
                    {
                        Log.Write(Announcement.Text(save.Character, everything));

                        // A card tells its own news. The text carries the level-ups and whatever got
                        // no card: Discord allows only so many, and the game's data may not know a thing.
                        var cards = new List<Card>();
                        var text = new News(
                            levelUps,
                            MasteryRanks: Uncarded(ranks, cards),
                            QuestsCompleted: Uncarded(quests, cards),
                            NewItems: Uncarded(newItems, cards));
                        await AnnounceAsync(config, http, Announcement.Text(save.Character, text), levelUps.Any(levelUp => levelUp.IsMilestone), cards);
                    }
                }
                else
                {
                    Log.Write($"Found {save.Character} with {save.ExperienceBySkill.Count} skills");
                }
                baseline[path] = save;
            }
        }
        while (gameRunning && await timer.WaitForNextTickAsync());
    }

    private static List<string> Names(List<(string Name, Card? Card)> things) =>
        things.Select(thing => thing.Name).ToList();

    // Moves each thing's card into cards while there is room, and returns the names left over.
    private static List<string> Uncarded(List<(string Name, Card? Card)> things, List<Card> cards)
    {
        var names = new List<string>();
        foreach ((string name, Card? card) in things)
        {
            if (card is not null && cards.Count < Post.MostCards)
            {
                cards.Add(card);
            }
            else
            {
                names.Add(name);
            }
        }
        return names;
    }

    private static async Task AnnounceAsync(
        Config config, HttpClient http, string text, bool withScreenshot, IReadOnlyList<Card> cards)
    {
        // The screenshot is for milestone level-ups; ranks, quests and items are shown by their cards.
        byte[]? screenshot = withScreenshot ? ScreenshotIfPossible() : null;

        try
        {
            await Discord.PostAsync(http, config.WebhookUrl, new Post(text, cards, screenshot), CancellationToken.None);
        }
        catch (DiscordPostException e)
        {
            // Carry on watching: one lost announcement shouldn't end the session.
            Log.Write($"Not posted: {e.Message}");
        }
    }

    // Checks the webhook and shows in the channel what the posts will look like: a screenshot as
    // for a level-up, and one card of each kind.
    private static async Task<int> TestPostAsync(Config config, HttpClient http, InstalledGame game)
    {
        const string text = "Test post from Melvor Level-Ups. A level-up to a multiple of 10, or to 99, comes with a screenshot like this one; a new item, a completed quest and a new mastery rank each come with a card like these.";
        IReadOnlyList<Card> cards = await NewestSaveAsync(config) is { } save ? game.SampleCards(save) : [];

        try
        {
            await Discord.PostAsync(
                http, config.WebhookUrl, new Post(text, cards, ScreenshotIfPossible()), CancellationToken.None);
        }
        catch (DiscordPostException e)
        {
            Log.Write($"Test post not sent: {e.Message}");
            return 1;
        }
        Log.Write($"Test post sent with {cards.Count} card(s)");
        return 0;
    }

    private static async Task<Save?> NewestSaveAsync(Config config)
    {
        string? newest = Directory.EnumerateFiles(config.SaveRoot, "*.sav", SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        if (newest is null)
        {
            return null;
        }
        try
        {
            return SaveReader.Read(await ReadWithoutLockingAsync(newest));
        }
        catch (Exception e) when (e is IOException or SaveFormatException)
        {
            Log.Write($"Could not read {Path.GetFileName(newest)} for the test card: {e.Message}");
            return null;
        }
    }

    private static byte[]? ScreenshotIfPossible()
    {
        try
        {
            return Game.CapturePng();
        }
        catch (ScreenshotException e)
        {
            // The text is the news; it goes out without a picture.
            Log.Write($"No screenshot: {e.Message}");
            return null;
        }
    }

    private static async Task<byte[]> ReadWithoutLockingAsync(string path)
    {
        // Share everything: the game must still be able to write, replace or delete its save
        // while this has it open.
        await using var file = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 4096, useAsync: true);
        using var bytes = new MemoryStream();
        await file.CopyToAsync(bytes);
        return bytes.ToArray();
    }
}
