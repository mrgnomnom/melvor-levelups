# Melvor Level-Ups

Posts your Melvor Idle 2 progress to a Discord channel:

- **Level-ups**, with a screenshot of the game window when the level is a multiple of 10, or 99.
- **New items**, the first time you find each one, as a card with the item's icon and tooltip.
- **Completed quests**, as a card with the quest's description and rewards.
- **New Mastery Guild ranks**, as a card with the skill's icon and the bonus the rank unlocks.

The game has no mod support yet, so this is a small separate program that watches the save file. It
only reads the game's files; it never changes them or the game.

This is an unofficial fan project, not affiliated with or endorsed by Games by Malcs or Jagex. It
contains no game code or assets: icons and text are read from your own installed copy when it runs.

## Requirements

- Windows 10 or 11 (64-bit), and the Steam version of Melvor Idle 2.

## Setup

### 1. Get the program

Download `MelvorLevelUps.exe` from the
[latest release](https://github.com/mrgnomnom/melvor-levelups/releases/latest) and put it in a
folder where it can stay, for example `C:\Games\MelvorLevelUps`. Nothing else needs installing.

The file isn't signed, so Windows may warn about it when it first runs; choose **More info**, then
**Run anyway**. If you would rather build it yourself, see [Development](#development).

### 2. Make a Discord webhook

In Discord, open the settings of the channel to post in, then **Integrations**, **Webhooks**,
**New Webhook**, and **Copy Webhook URL**.

Anyone who has this URL can post to the channel. Treat it like a password and never put it in a
file you share.

### 3. Tell the program the webhook

Run this once in a terminal, with your own URL:

```
setx MELVOR_LEVELUPS_WEBHOOK_URL "https://discord.com/api/webhooks/..."
```

### 4. Check it works

Start the game, then, in a terminal opened in the program's folder, run:

```
MelvorLevelUps.exe --test-post
```

A test message should appear in the channel, with a screenshot and one sample card of each kind.
Nothing is printed in the terminal; if no message arrives, see [Troubleshooting](#troubleshooting).

### 5. Start it with the game

In Steam, right-click Melvor Idle 2, choose **Properties**, and set **Launch Options** to the full
path of the program, in quotes, followed by `%command%`. For example:

```
"C:\Games\MelvorLevelUps\MelvorLevelUps.exe" %command%
```

That's it. From now on Steam starts this program, and it starts the game. It has no window, watches
for as long as the game runs, and exits when the game closes. If it can't work, for example because
the webhook isn't set, the game still opens normally.

To remove it, clear the Launch Options box.

## What to expect

- A post arrives up to about 12 seconds after the event: the game rewrites its save every 10
  seconds, and this checks it every 2.
- Every level-up is announced, but only a milestone gets a screenshot: a level that is a multiple
  of 10, or 99. Several levels gained at once count if they pass one.
- The screenshot is therefore a little late, and usually misses the level-up popup.
- The screenshot is taken from the game window itself, so other windows in front of it never
  appear. A minimized game can't be captured; the level-up is then posted without a picture.
- Progress made while you were away is announced when you next open the game, in one message.
- Things that happen together share one message. A message carries at most 10 cards; anything
  beyond that is named in the text.
- Each card opens with its own sentence, such as "Mr Gnome achieved the Apprentice Miner Mastery!",
  so the text above the cards only carries level-ups and anything that got no card.
- An item card has the description, requirements, equipment stats, healing and sale price. It is
  the tooltip's information, not a picture of the tooltip, and leaves out bonuses the game words
  itself (toolbelt and bait effects, for instance).
- A character's very first item is not announced.

## Troubleshooting

Everything the program does is logged to `%LOCALAPPDATA%\MelvorLevelUps\log.txt`: one line per save
found, one per announcement, and any reason it couldn't post or stopped.

| Log line | Meaning |
|---|---|
| `Set MELVOR_LEVELUPS_WEBHOOK_URL ...` | Step 3 hasn't been done for this Windows user. |
| `Not posted: Discord answered 404 ...` | The webhook was deleted or the URL is wrong. |
| `Could not understand ...sav` | A game update changed the save format; see below. |
| `No item cards or mastery ranks: ...` | A game update changed the game's data files; see below. |

Other options:

- Run `MelvorLevelUps.exe` with no arguments to attach to a game that is already running.
- `--test-post` needs the game running for its cards. To try it with the game closed, add the path
  to `Melvor2.exe` after it.
- Set `MELVOR_LEVELUPS_SAVE_ROOT` if your saves aren't under
  `%APPDATA%\Games By Malcs\Melvor Idle 2`.

## Development

Building needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet test tests
dotnet publish src -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

This creates `publish\MelvorLevelUps.exe`, the same single file a release carries. Release builds
have no debug symbols, so the file doesn't record the folder it was built in.

The program is locked while the game runs, because Steam started it. To replace it during a
session, rename the old file first; the new one is used from the next launch.

## What can break

The save format is undocumented and the game is in Early Access. What `SaveReader` relies on, as of
v0.11.7-alpha:

- The file is brotli-compressed, and the stream is flushed but never finished.
- It starts with an int32, a 16-byte id, then the character name as a length-prefixed string.
- Each skill is stored as its id, two int32s, then `Experience`, an int32 of 8, and a double.
- Quests are the `Quests` component of `MelvorBase:Quests`: per quest its id, a size, and a body
  starting with an int32 state where 3 means completed (seen: 0 not started, 1 in progress).
- Mastery is each skill's `MasteryGuild` component: per task its id, a size, a goal count byte, and
  per goal an id, a size, a double of progress and a completed flag. A task is done when it has
  goals and all are completed.
- Found items are the statistic `MelvorBase:BankItemFound`: two int32s (size, count), then per item
  a double and the item's id.

If a game update changes any of this, the log says "Could not understand" for every save and
nothing is posted.

Names, tooltips, icons and mastery rules come from the Godot resource pack inside `Melvor2.exe`
(`GamePack`): pack format 4, unencrypted, in a section of the executable named `pck`, with the data
in `Data/Packages/MelvorBase.json` and icons as WebP inside `.ctex` textures. If that changes,
items and quests are announced by a name made from their id, without cards, and mastery ranks not
at all.

The save holds finished mastery tasks, not ranks. The rank is worked out as the game data implies:
a task is worth its category's base points, and a rank needs its `PointPercentRequired` share of
all the skill's points. No rank-up has been observed yet to confirm this.

The save holds experience, not levels. Levels come from the RuneScape experience table, which
matched the game for every skill checked, but the game's thresholds can be a few experience lower
(level 89: 4,842,292 in game, 4,842,295 in the table). The effect is a level-up announced one save
late, when the experience happens to land in that gap.
