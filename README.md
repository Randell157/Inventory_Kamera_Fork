# Inventory Kamera - A Genshin Data Scanner

Fan-made Genshin Impact tool that scans characters, weapons, artifacts, materials and character development items in your inventory using the OCR technique.

This scanner exports in `.GOOD`, a JSON-based exporting format, which allows you to use it with compatible online Genshin Impact tools. These tools include artifact optimizing tools including [Genshin Optimizer](https://frzyc.github.io/genshin-optimizer/#/), [SEELIE.me](https://seelie.me/) and [Aspirine's Genshin Impact Calculator](https://genshin.aspirine.su/).

> **Origin:** this project started as a fork of [taiwenlee/Inventory_Kamera](https://github.com/taiwenlee/Inventory_Kamera) (1.4.5), which is itself a fork of the original [Andrewthe13th/Inventory_Kamera](https://github.com/Andrewthe13th/Inventory_Kamera). It is now maintained as its own repository. See [Credits](#credits).

> **AI disclosure:** this fork's changes were written with [Claude Code](https://claude.com/claude-code) (Claude models) and [Google Antigravity](https://antigravity.google) (Gemini models). See [AI-assisted development](#ai-assisted-development).

## Download
[LATEST DOWNLOAD HERE](https://github.com/Randell157/Inventory_Kamera_Fork/releases/latest) <- CLICK ME NOT THE "CODE" BUTTON NEAR THE TOP OF THIS PAGE

**Tested with Genshin Impact 7.3** (Inventory Kamera 1.11.0, December 2026): a full scan of weapons, artifacts, characters, character development items, materials, and primogems and fates at 1920×1080, plus the characters' obtain dates, and the export loaded into Genshin Optimizer with no errors.

## DISCORD
The Discord server of the original Inventory Kamera project (not run by this fork): https://discord.gg/zh56aVWe3U



## Table of Contents
> **Note**
>
> Please **read the following instructions carefully** and setup before using the scanner.
- Getting Started
  - [Installing Inventory Kamera](#installing-inventory-kamera)
  - [Setting up Genshin Impact](#setting-up-genshin-impact)
  - [Settings and configurations](#how-to-configure-inventory-kamera)
  - [Running Inventory Kamera](#how-to-run-inventory-kamera)
- Scanner
  - [Updating the database](#updating-for-new-game-versions)
- Repository
  - [Reporting a bug, a scanning issue or a question](#creating-a-new-issue)
  - [Frequently Asked Questions (FAQ)](#frequently-asked-questions-faq)
  - [Changes since taiwenlee's 1.4.5](#changes-since-taiwenlees-145)
  - [AI-assisted development](#ai-assisted-development)
  - [Credits](#credits)
  - [License](#license)

## Installing Inventory Kamera

Before installing Inventory Kamera, please have **the following things installed on your device**:

- [GenshinImpact.exe](https://genshin.hoyoverse.com/) or [YuanShen.exe](https://ys.mihoyo.com/) launcher
- Windows 10 or 11 (64-bit). The .NET Framework 4.7.2 it needs is already part of Windows 10 (version 1803 or later) and Windows 11.
- [Microsoft Visual C++ Redistributable for Visual Studio 2015-2022 (x86 or x64)](https://docs.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist?view=msvc-170#visual-studio-2015-2017-2019-and-2022), _**A computer restart may be required after installing this package for the first time**_

[Download the latest version of Inventory Kamera here](https://github.com/Randell157/Inventory_Kamera_Fork/releases/latest) and unzip its files into a folder of your choosing, then launch the extracted .exe file. It will likely prompt you for Security and/or User Access. This access is required to interact with the game.

To upgrade from a previous version, download a newer release and unzip its files into the current Inventory Kamera location (allow it to replace old files when prompted) or a new folder of your choosing. From 1.7 on, `Options` → `Updates…` → `Update…` does this for you (see [Updating automatically](#updating-automatically)).

## Setting up Genshin Impact

1. Log in to Genshin Impact and click start.
2. Open [Paimon menu](https://genshin-impact.fandom.com/wiki/Paimon_Menu) (Default shortcut: `ESC`).
3. Go to `Settings` (Cog Icon ⚙) and set these settings:
   - Under `Languages`, set _Game Language_ to English.
   - The game resolution should be _16:9_ or _16:10_. If your screen has a matching native resolution, you may set _Display Mode_ under `Graphics` to fullscreen. Otherwise, you'll have to switch it to any _windowed_ resolution that matches one of these aspect ratios.
     - Some examples of good resolutions are: 1920x1080 (Full HD), 1920x1200, 2560x1440 (QHD), 3840x2160 (4K), etc.
     - Don't know if a resolution is 16:9 or 16:10? [Find out here](https://andrew.hedges.name/experiments/aspect_ratio/).
        > **Warning**
        >
        > If you have an ultrawide screen, please see [this thread in the original project](https://github.com/Andrewthe13th/Inventory_Kamera/issues/40)
        > Additionally, HDR is not currently supported. If you experience scanning issues, please make sure this is disabled in Windows Settings
   - Under `Controls`, set _Control Type_ to Keyboard.
     - If you rebound keys (inventory (default: B), character screen (default: C), or selecting character 1 (default: 1)) revert your binding to default or set up the new key binding in Inventory Kamera.

## How to configure Inventory Kamera

Inventory Kamera has three looks; switch between them from the `View` menu (your choice is remembered):

| Simple | Advanced | Classic |
| --- | --- | --- |
| <img src="docs/images/look-simple.png" alt="The Simple look" width="220"> | <img src="docs/images/look-advanced.png" alt="The Advanced look" width="420"> | <img src="docs/images/look-classic.png" alt="The Classic look" width="300"> |
| <img src="docs/images/look-simple-dark.png" alt="The Simple look in dark mode" width="220"> | <img src="docs/images/look-advanced-dark.png" alt="The Advanced look in dark mode" width="420"> | (Classic stays light on Dark; follows Gacha Savior themes with colours only) |
| <img src="docs/images/look-simple-gs-light.png" alt="The Simple look in Gacha Savior light theme" width="220"> | <img src="docs/images/look-advanced-gs-light.png" alt="The Advanced look in Gacha Savior light theme" width="420"> | <img src="docs/images/look-classic-gs-light.png" alt="The Classic look in Gacha Savior light theme" width="300"> |
| <img src="docs/images/look-simple-gs-dark.png" alt="The Simple look in Gacha Savior dark theme" width="220"> | <img src="docs/images/look-advanced-gs-dark.png" alt="The Advanced look in Gacha Savior dark theme" width="420"> | <img src="docs/images/look-classic-gs-dark.png" alt="The Classic look in Gacha Savior dark theme" width="300"> |

- **Simple** (the default for new installs): what to scan, a short line under weapons, artifacts and characters saying which options will be used, and a big `Scan Genshin` button. Click `Change` on a line to open Advanced at that setting. The `Preset` drop-down at the top sets everything at once (see "Scan presets" below). While scanning it shows progress only.
- **Advanced**: every scan option in a roomier window, with clearer "how many" controls (all or only some characters and artifact pages, star ratings for minimum rarity), plus the counts, item preview and error log.
- **Classic**: the window from earlier versions.

**Scan presets**: the `Preset` drop-down at the top of Simple's "What to scan" box and Advanced's "Scan" box (in Classic: `Preset: …` in the menu bar, where a long name is shortened) sets every scan option at once. Under **Default** are the four that come with the app: `Standard scan` (the app's defaults), `Full complete scan` (everything, nothing filtered out), `Genshin Optimizer` (weapons, artifacts and characters) and `Nothing` (unticks everything). Your own presets are listed under **Custom**. Point at a preset in the open list to see what it scans. After you change a box, the preset shows "(edited)"; the scan always uses what's ticked. Picking another preset then asks first, so you can save your changes or keep them. In Advanced, the buttons next to the drop-down save the current boxes as a new preset (`Save as…`), save changes to one of yours (`Save`, blue, or gold in the Gacha Savior themes), put the picked preset's boxes back (`Reset`), or rename or delete one of yours (`Rename…`, `Delete` in red); buttons that don't apply are greyed. In Simple, the `⋯` button has the same choices, and Classic has them at the end of its `Preset` menu. Presets don't change the export folder, scan speed, Log all screenshots, keys or custom names. On the closed drop-down, arrow keys and the mouse wheel do nothing, so a preset is never picked by accident; open the list (click, Alt+Down or F4) to pick one.

`View` → `Zoom` makes any look bigger (100% to 300%); sizes that don't fit your screen are greyed out.

`View` → `Theme` switches Simple and Advanced between Light, Dark, Match Windows (follows the Windows app mode), Gacha Savior light and Gacha Savior dark. New installs start on Match Windows. Classic keeps its own font and layout, stays light under Light, Dark and Match Windows, and takes the colours of Gacha Savior light and dark.

The `Help` menu is in all three looks. `Quick Start Guide` shows the five steps of a first scan, and `About / Credits` shows your app and game data versions, who made the app, and its license. Both open in one window that stays beside the app until you close it (`Esc` works too) or start a scan. Below those two menu items, `GitHub page`, `Latest releases` and `Report a problem (Issue page)` open this fork's pages in your browser. Classic also keeps those three links on its window (`Github Mainpage`, `Latest Releases`, `Issue Page`).

Next to the Scan button, every look shows which Genshin version its game data is for ("Game data: Genshin 7.3"). When the daily update check finds newer game data, a "7.4 available" link opens the Updates window; if the game data is missing, "Get it" downloads it. While the status line needs the room (during a scan, for example), the line steps aside.

Before starting the scanner, you can (optionally) edit the following options:

- Select which categories (weapons, artifacts, characters, items) you want to scan. Until something is ticked, the Scan button reads "Nothing selected". In Advanced and Classic, the options of an unticked category are greyed out.
- Configure minimum weapon and artifact rarity to be scanned.
- Tick `Read obtain dates` (off by default) to read the date each character joined your party from the Character Archive. With Characters ticked, the dates go into the export as `"obtained"`; without, or when some characters weren't read, they're saved to their own `genshinData_obtained_<date>.json` file. It was measured on 16:9 screens.
- Tick `Count primogems and fates` (off by default; `Primogems and fates` in Classic) to read your Primogems, Intertwined and Acquaint Fates, Masterless Starglitter and Stardust from the Wish screen at the end of the scan. They're saved to their own `genshinData_currency_<date>.json` file with the pulls you have available. It works on its own too, needs a 16:9 screen, and uses the game's default F3 and Q keys.
- "Delay per item" sets the scan speed. **Auto** (recommended) waits for each weapon and artifact card, and each character screen, to finish loading before reading it; it is usually both the fastest and the most reliable choice. The fixed speeds (Fastest 100 ms to Slowest 300 ms) also check the card; pick a slower one if menus or characters are misread. Hover over it to see every wait and the trade-offs. In the Classic look, you can switch the drop-down to a slider with Options → Scan Speed Control → Slider.
- Constellations and talent levels are read straight from the lists on the character screen, at every speed; anything unclear is clicked and read the old way.
- Set the folder the exports are saved to (`Save exports to` in Simple and Advanced, `File Location` in Classic).
- Inventory Kamera uses the default keybinds to open the inventory (B) and character screens (C). If you changed them in the game, set the same keys under `Options`.

## How to run Inventory Kamera

1. Start the Inventory Kamera scan by **leaving the game with the Paimon Menu open** and clicking `Scan Genshin`. On 16:9 screens it also finds its own way to the Paimon menu from the open world or the inventory.
> **Warning**
>
> While scanning, **do not use your mouse or keyboard**. The scanner uses keyboard and mouse input to automate scanning.
>
> If you want to stop the scan early, press any key, click, scroll or move the mouse while it's scanning. Once it's saving its files, it finishes. A popup confirms the stop, and a stopped scan doesn't save an export file. If you want only `ENTER` to stop it, untick `Options` → `Keyboard or mouse stops the scan`.
>
> The scan also stops by itself if Genshin stops being the window in front, for example after Alt-Tab.

2. Wait for Inventory Kamera to scan everything you ticked. When it's done, a window shows what was exported, what changed since your last scan, your pulls available (when you counted primogems), the files and any errors. `Open folder` opens Explorer with the new files selected.

3. Press `Open export folder` to open that folder in File Explorer. To load the export into [Genshin Optimizer](https://frzyc.github.io/genshin-optimizer/#/), press `Open Genshin Optimizer`: it copies the data to your clipboard and opens the site.




## Updating for new game versions

Inventory Kamera uses lists of valid items and characters to assist with text recognition. These lists are kept locally in the `inventorylists` folder. These lists should be updated every time a new version of the game is released, and it can be done either automatically or manually.

### Updating automatically

Each time the application starts, Inventory Kamera checks for a newer version of itself, and once a day for newer Genshin game data. If it finds one, a small window asks: `Update now`, `Remind me later` (asks again the next day) or `Skip this version`. If you close that window, it asks again the next day, or sooner when something newer turns up. Until you update or skip, a blue `⬆ Update to …` button stays at the right end of the menu bar; click it to open the Updates window. Inventory Kamera syncs with [Dimbreath's Anime Game Data Repo](https://gitlab.com/Dimbreath/AnimeGameData2) for new game versions. Big thanks for all the hard work done there.

Open `Updates…` under `Options` to see what's new, read the release notes, and update the game data (or check both right away with `Check now`). Untick `Check when the app starts` there to check only when you click `Check now`. For a new version of the app, `Update…` downloads the release zip from this repository's GitHub releases, checks it against GitHub's SHA-256 checksum (it refuses a download that doesn't match or has no checksum), replaces the program files and restarts. Your settings, lookup tables, logs and exports are not touched. `Skip this version` and `Remind me later` hide the notice. `Download again` forces the game data download when no new Genshin Impact version is detected. A normal update also refreshes characters already in your lists, so corrected game data reaches older installs too. `Verify files` checks for missing or damaged app files and can repair them.

### Updating manually

> **Warning**
> 
> This option should only be necessary if Inventory Kamera's game data update (`Options` → `Updates…`) reports an error or the generated outputs are invalid.

The materials and weapons lists are kept in a simple key:value JSON-readable format. 'value' is the name of an item in [PascalCase](<https://en.wikipedia.org/wiki/Naming_convention_(programming)#Examples_of_multiple-word_identifier_formats>) and 'key' is whatever 'value' is but in lowercase. 

The format for manually updating characters and artifacts is slightly different. The key for both json files is still the lowercase version of the character/artifact set name in PascalCase, and the value is in the following example formats:

characters.json
```json
"albedo": {
    "GOOD": "Albedo",
    "ConstellationName": [
      "Princeps Cretaceus"
    ],
    "ConstellationOrder": [
      "skill",
      "burst"
    ],
    "Element": [
      "geo"
    ],
    "WeaponType": 0
  },


"traveler": {
    "GOOD": "Traveler",
    "Element": [
      "electro",
      "pyro",
      "dendro",
      "geo",
      "hydro",
      "anemo"
    ],
    "ConstellationOrder": {
      "electro": [
        "burst",
        "skill"
      ],
      "dendro": [
        "skill",
        "burst"
      ],
      "geo": [
        "burst",
        "skill"
      ],
      "hydro": [
        "skill",
        "burst"
      ],
      "anemo": [
        "burst",
        "skill"
      ]
    },
    "WeaponType": 0
  },
```
Note: The ConstellationName value is formatted as an array. This primarily applies to only the traveler as the male and female versions of the characters have different constellation names.
Note: The Traveler is a unique case in which constellation skill orders are provided for each currently available element.

The character's name is as it appears in the party menu on the right side of the in-world UI or the character's menu screen in the top left corner. The constellation order depends on which talent the third constellation upgrades for each character.

Weapon type values are as follows:

0 = Sword, 1 = Claymore, 2 = Polearm, 3 = Bow, 4 = Catalyst

artifacts.json
```json
"adventurer": {
    "setName": "Adventurer",
    "GOOD": "Adventurer",
    "normalizedName": "adventurer",
    "artifacts": {
      "goblet": {
        "artifactName": "Adventurer's Golden Goblet",
        "GOOD": "AdventurersGoldenGoblet",
        "normalizedName": "adventurersgoldengoblet"
      },
      "plume": {
        "artifactName": "Adventurer's Tail Feather",
        "GOOD": "AdventurersTailFeather",
        "normalizedName": "adventurerstailfeather"
      },
      "circlet": {
        "artifactName": "Adventurer's Bandana",
        "GOOD": "AdventurersBandana",
        "normalizedName": "adventurersbandana"
      },
      "flower": {
        "artifactName": "Adventurer's Flower",
        "GOOD": "AdventurersFlower",
        "normalizedName": "adventurersflower"
      },
      "sands": {
        "artifactName": "Adventurer's Pocket Watch",
        "GOOD": "AdventurersPocketWatch",
        "normalizedName": "adventurerspocketwatch"
      }
    }
  },
```

Consider using [a JSON text validator](https://jsonlint.com/) after following this manual method. Support may or may not be provided if you choose this route.

### Creating a new issue

Open issues for this fork at [github.com/Randell157/Inventory_Kamera_Fork/issues](https://github.com/Randell157/Inventory_Kamera_Fork/issues) (in the app: `Help` → `Report a problem (Issue page)`). We would **love to have Screenshots (especially video recordings!) and Error Logs as evidence**. These can be very helpful for debugging your problem. Add it to the issue via drag-and-drop or by attaching the file to the template. Inventory Kamera may place screenshots in the `logging` folder (divided into categories) when it thinks it encountered an issue. Attaching a zipped copy of your `logging` folder is the best way to submit logs. You may tick `Log all screenshots` (in Advanced and Classic) to save screenshots in most areas, which helps when reporting a problem.

## Frequently Asked Questions (FAQ)

#### Can Inventory Kamera get me banned?

According to [HoYoverse's response to Script, Plug-In, and Third-Party Software](https://genshin.hoyoverse.com/en/news/detail/5763), we believe, no.

The scanner does not provide any exploits or game progression. It only takes screenshots of a portion of the game window, processes the image and exports the data. The account will still be yours to keep. We do not provide any account exchanges or primogem top-ups. Game interaction is limited to only menu navigation.

In addition, we have not received any warnings about the application development.
However, that does not mean it will stay that way forever! We are at the mercy of HoYoverse.

#### What Languages does Inventory Kamera support?

Inventory Kamera only supports _**English**_ currently. This limitation is due to only having a trained dataset available for the English language. The in-game "Game Language" option must be set to English. Scanning efficiency is not guaranteed for other languages. More languages may be implemented in the future but there are no current plans.

## Changes since taiwenlee's 1.4.5

Everything this project changed compared to [taiwenlee/Inventory_Kamera](https://github.com/taiwenlee/Inventory_Kamera) 1.4.5, the version it started from. The version in brackets is the release that brought it. Exports are still GOOD format, and settings from 1.4.5 carry over. Each release's full notes are on the [releases page](https://github.com/Randell157/Inventory_Kamera_Fork/releases).

### Look and feel
- Number-box up/down arrows are now dark right away when the app starts in Dark or Gacha Savior dark (before, they stayed white until you switched themes with the window open). (1.11.0)
- The pop-ups in the menus now match the theme. Before, they were always white in Simple and Advanced. In Classic, they now follow the two Gacha Savior themes, and look the same as before in Light and Dark. (1.11.0)
- In Classic, `View` → `Theme` → `Dark` is now greyed out as `Dark (Simple and Advanced only)`, since Classic stays light under Dark. When Dark is saved from Simple or Advanced, Classic shows `Light` ticked instead, and your saved Dark theme comes back when you switch back. `Match Windows` still works. (1.11.0)
- **Quick Start Guide and About / Credits** are new at the top of the `Help` menu, and Classic now has a `Help` menu too. The guide walks you through your first scan in five steps. About shows your app and game data versions, who made the app, and its license. They share one window that stays beside the app and closes when a scan starts. (1.11.0)
- In Classic, you can now read the greyed-out labels in Gacha Savior dark (before, they were almost black), and labels no longer overlap the boxes or text next to them. (1.11.0)
- Pointing at one of the four built-in scan presets (`Standard scan`, `Full complete scan`, `Genshin Optimizer`, `Nothing`) in the open `Preset` list or Classic's `Preset` menu now shows a short description of what it is for, above the list of sections it scans (`Nothing` shows just the description). In Classic, the menu's pop-ups now stay up for 20 seconds instead of 5, long enough to read them. (1.10.1)
- **Gacha Savior light and dark themes.** `View` → `Theme` (now in all three looks) adds **Gacha Savior light** (warm parchment with antique gold accents and an espresso menu bar) and **Gacha Savior dark** (deep plum-night with warm gold accents). Simple, Advanced and the app's popups use bundled **Cinzel** headings and **Nunito Sans** UI text (loaded into memory with automatic fallback to Segoe UI if the font files are missing); on Windows 11 the title bar matches the menu bar (Windows 10 keeps its own). Classic takes the colours only and keeps its own font and layout. In Advanced's preset toolbar, `Save` and `Delete` use calmer outlined buttons so `Scan Genshin` stays the main action (the `Delete preset` confirmation dialog keeps its solid red button). Static helper notes (`= …`) use muted grey in the Gacha Savior themes, dark menu items show a thin gold marker on hover, dialogs add a gold hairline divider, the scan-complete window's error count opens the log file, and an invalid preset name disables `Save` or `Rename` until edited. (1.10.0)
- **Scan presets.** A `Preset` drop-down at the top of Simple's "What to scan" and Advanced's "Scan" box sets every scan option at once: which sections are ticked and their limits (rarity, level, artifact pages, how many characters, equip options). Four come with the app, under **Default**: `Standard scan` (the app's defaults), `Full complete scan` (everything, nothing filtered out), `Genshin Optimizer` (weapons, artifacts and characters) and `Nothing`. Pointing at one in the open list shows what it scans. Change a box after picking one and it shows "(edited)"; the scan always uses what's ticked, and picking another preset asks before your changes are lost. Save the boxes as your own preset (listed under **Custom**), save changes to it, reset it, rename or delete it: with buttons next to the drop-down in Advanced (Save in blue, Delete in red), the `⋯` button in Simple, and the `Preset: …` menu in Classic's menu bar. New installs start on Standard scan; after updating, your settings open on the default preset they match exactly, or on "Standard scan (edited)", with nothing changed. (1.10.0)
- Simple's `Use standard settings` link and its "More options: View → Advanced" line are gone: picking `Standard scan` does the same (and also unticks `Read obtain dates` and `Count primogems and fates`), and `View` lists Advanced. Simple and Advanced keep their sizes, so 175 % still fits a 1080p screen. (1.10.0)
- After using dark mode, greyed links could be drawn almost black once you switched back to Light. Windows Forms works out that colour once for the whole app, and it was sometimes worked out from a background that had already gone dark. (1.10.0)
- **Three looks** from a new `View` menu: Simple (the default for new installs), Advanced and Classic (the 1.4.5 window). Switching is instant and remembered. (1.7.0)
- **Simple** shows what to scan, one line per category with the options in use, `Change` links that open Advanced at that setting, and `Use standard settings`. While scanning it shows progress only. (1.7.0)
- **Advanced** has every option in a roomier window, with clearer "how many" controls and star ratings for minimum rarity. (1.7.0)
- **`View` → `Zoom`** from 100% to 300% in every look, including checkboxes and menu ticks drawn sharp at the zoomed size. (1.7.0, 1.7.1, 1.7.3)
- **"Game data: Genshin 7.2"** next to the Scan button, with "7.3 available" or "Get it" links. (1.7.1)
- **`Help` menu** in Simple and Advanced with the GitHub page, releases and issue page. (1.7.3)
- **"Delay per item" drop-down** replaces the three-step speed slider, with tooltips for every wait; the slider is still under `Options` → `Scan Speed Control`. (1.6.0)
- A summary popup and a flashing taskbar icon when a scan finishes; no Genshin Optimizer prompt after every scan. (1.5.0)
- Readable contrast for the status text, links and error box; long status messages wrap onto two lines. (1.6.0, 1.6.1)
- Name boxes: no false yellow warning for the Wanderer's and mannequins' own names, one hover tip, and emptied boxes refill their default. (1.6.0)
- **Dark mode** for Simple and Advanced: `View` → `Theme` → Light, Dark or Match Windows (follows the Windows app mode, also while the app is open). New installs start on Match Windows; existing ones stay light until you switch. Windows, menus, tooltips, the Updates window and the app's own popups go dark; Classic keeps its own look, and Windows' message boxes and folder picker stay as Windows draws them. (1.8.0)
- The Scan button is greyed out and reads "Nothing selected" until something to scan is ticked, so an empty scan can't start by accident. (1.8.0)
- In Advanced and Classic, a category's options are greyed out while it's unticked, and your values come back when you tick it again. Custom names grey out only when nothing in the scan uses them. (1.8.0)
- Tooltips say plainly what each option does, one idea per line and the same in every look, and most stay up for 20 seconds instead of 5. The scan speed tooltip now says "Items read at the same time" instead of "OCR workers" and "Added waiting per 1,000 items" instead of "Waiting for 1,000 items". (1.8.0)
- An empty Traveler name box shows, in grey, the name read from the game at the last scan (for example "Aether (from the game)"), or "Read from the game" before your first scan. The box stays empty, so each scan reads the name again; type a name to use your own. (1.8.0)
- Advanced shows the talent levels under the constellation while characters are scanned. (1.8.0)
- The "3★ and up" text in Simple's summary lines and next to Advanced's rarity stars draws the ★ in the same style as the text. Before, it came from a fallback font and looked heavier than the digits, most visibly at 150% and 175% zoom. (1.9.0)
- **New scan-complete window** instead of Windows' message box, dark in dark mode: pulls available first (when primogems were counted), then what was exported, what changed since your last scan (for example "Since 3 Dec, 19:33: +3 weapons, −4 artifacts", compared with the newest earlier export and currency file in the same folder, only for categories both scans have and this scan read in full, so "Only the first 5 characters" isn't shown as 93 fewer; a changed rarity or level filter does show up as a change), the files and the errors. `Open folder` opens Explorer with the new files selected. (1.9.0)
- The update popup's text now grows with `View` → `Zoom` like the rest of the popup; before, most of it stayed at 100%. (1.9.0)
- Switching between Simple, Advanced and Classic, or changing the zoom, shows the window fully drawn at once. Before, its checkboxes, boxes and buttons appeared as white boxes for a moment, most visibly in dark mode. (1.9.0)
- In dark mode, tooltips appear dark at once. Before, each one flashed white first, most visibly while pointing at the choices in the open "Delay per item" list. (1.9.1)

### Scanning speed and reliability
- **Touching the keyboard or mouse now stops a scan.** Press a key, click, scroll or move the mouse to stop it, just like with `ENTER`. Nothing is saved, and the app tells you what stopped the scan. A tiny bump of the mouse doesn't count. Moving the mouse in the first 2 seconds after you click `Scan Genshin` doesn't count either. This is on by default. If you want only `ENTER` to stop a scan, untick `Keyboard or mouse stops the scan` at the bottom of `Options`. You can do this in any look. (1.11.0)
- While this is on, the line by the Scan button reminds you to keep your hands off the keyboard and mouse. (1.11.0)
- If the app can't read the Traveler's name at the start of a scan, it now counts 1 error instead of 2, and no longer adds a blank line to the error log. (1.11.0)
- **Auto scan speed** (the default for new installs): each weapon and artifact card, and each character screen, is read as soon as it has finished loading. (1.6.0, 1.6.1)
- **Faster character scan:** constellations and talent levels are read from the lists on the character screen instead of clicking each one (about 4 s per character on Auto). (1.6.0)
- Cards are read only once they stop changing, so no stale locks or doubled artifacts. (1.6.0)
- Inventory tabs are confirmed by name before scanning. (1.5.0)
- The character scan starts at party slot 1 (the saved slot-1 key is repaired). (1.5.1)
- Scans start on the first press: the last scan's screenshots are cleared in the background. (1.5.1)
- A scan started outside the Paimon menu opens it first (one Esc, or two from a screen such as the Inventory), so the Traveler's name is read from the right screen. If the menu still isn't recognised, the scan goes on and the error log says to start on the Paimon menu. This works on 16:9 screens; on others, still start on the Paimon menu. (1.8.0)
- A scan uses the settings as they were when you pressed Scan. Boxes changed during a scan apply to the next one, instead of changing the rest of the scan and which files it writes. (1.9.0)
- A scan stops by itself when Genshin isn't the window in front (for example after Alt-Tab or a click on another window), instead of sending its clicks and key presses to that window. It waits half a second first, then stops like `ENTER` does, saves nothing, and says why and during which part of the scan. (1.9.0)
- Stopping a scan with `ENTER` now shows a popup ("You stopped the scan with Enter. Nothing was saved.") and a red status line, instead of only changing the status line. Once the scan has finished reading and is saving its files, `ENTER` no longer interrupts it, so a file can't be cut off halfway. (1.9.0)
- On 16:9 screens, a scan started in the open world now opens the Paimon menu first. Before, blue-grey stone on screen could be taken for the menu's tiles; the scan then skipped opening the menu, read the Traveler's name from the wrong screen and never reached the inventory. (1.9.5)
- When an inventory tab doesn't appear, the status line says so ("Finding Weapons tab, try 2 of 5…") instead of "Scanning", and after two failed tries the scan opens the inventory again from the Paimon menu. If the tab still doesn't appear, the scan goes back to the Paimon menu before reporting it, so the next part of the scan starts from the right screen. On 16:9 screens, tabs are only clicked while the inventory is showing: before, a scan whose inventory didn't open clicked in the game world, which made the character attack. (1.9.5)
- Starting a new scan a few seconds after the last one no longer leaves empty `old-…` folders in `logging`. (1.9.5)
- Inventory Kamera no longer crashes when it's started from another folder (for example from a command line or a shortcut whose "Start in" folder is somewhere else). It now always uses its own folder for its OCR data, lookup tables, default export folder and the scan's screenshots in `logging`; before, it looked for them in the folder it was started from. (1.9.5)

### Exported data
- Character obtain dates now accept a slash misread as `{` (such as `1/2{2024`), and the scan-complete window now shows an **Obtain dates** section listing any character whose date couldn't be read. (1.11.0)
- **Cryo Traveler** is scanned. (1.5.0)
- **Material counts** read correctly, including counts that 1.4.5 exported as 0 or junk; an unreadable count is left out and logged instead of exported as 0. (1.5.0, 1.6.0)
- **Character ascension** is checked against the game's real level caps. (1.5.0)
- **Weapon and artifact locks** are read from the red padlock, so locked items export as locked. (1.5.1, 1.6.0)
- The Traveler no longer gets a made-up extra weapon, and starter weapons get their own ids. (1.5.1)
- Equipped items keep their holder even when a portrait covers the "Equipped" bar. (1.6.0)
- Long or cut-off character names are read correctly. (1.6.0)
- **Read obtain dates** (new, off by default, in every look): reads the date each character joined your party from the Character Archive, a page at a time, stopping after Amber and going back to the Paimon menu. With Characters ticked, each character in the export gets `"obtained": "yyyy-MM-dd"`; with only this ticked, the dates go to their own `genshinData_obtained_<date>.json` file. The Traveler gets Amber's date, and characters you don't own are skipped. If it loses its place and three pages bring no new character, it stops and says so in the log. While it runs, Advanced and Classic show each character's name and date. With the option off, the export is exactly as before. Measured on 16:9 screens; elsewhere some dates may be missed, and the log says so. In Advanced it has its own box, and in Simple `Use standard settings` moved to the Materials row to make room. (1.8.0)
- Characters holding a weapon below your minimum weapon rarity or level get their real weapon in the export, not a made-up 1★ starter weapon. This applies when characters are scanned with weapons equipped; spare weapons below the minimum are still left out. The weapon scan then goes through the whole list, so it takes a little longer if you keep many low weapons. (1.8.0)
- **Count primogems and fates**: at the end of a scan, Inventory Kamera opens the Wish screen (F3), reads Primogems, Intertwined and Acquaint Fates, Masterless Starglitter and Stardust, and returns to the Paimon menu. They go to their own `genshinData_currency_<date>.json` file with `pullsAvailable` (Primogems ÷ 160 + Intertwined Fates + Starglitter ÷ 5, rounded down). A number that can't be read is left empty and reported, never guessed. 16:9 screens only; uses the game's default F3 and Q keys. Turn it on with the `Count primogems and fates` box (Simple, Advanced) or `Primogems and fates` (Classic); it works on its own too, without anything else ticked. (1.9.0)
- Obtain dates are no longer lost when Characters is ticked but only some characters, or none, were read (for example with "Only the first 5 characters"). All the dates then also go to their own `genshinData_obtained_<date>.json` file, as when only Read obtain dates is ticked. (1.9.0)
- `Open Genshin Optimizer` after a scan sends the same data the scan wrote to its file, even if options were changed since. (1.9.0)
- `Read obtain dates` finds the Character Archive tile in the Paimon menu's new layout (with the Miliastra tiles), where the tile's picture gets read as part of its name. Before, no dates were read and the error log said "No obtain dates were read". (1.9.0)
- `Count primogems and fates` reads small counts correctly. With few primogems or fates, the counters at the top right of the Wish screen are narrower, and the icon next to the number could be read as a digit: 136 primogems were saved as 4136, 0 Intertwined Fates weren't read, and on the Standard banner the primogems were reported as cut off. The numbers are now found next to their `+` buttons, wherever the counters sit. (1.9.5)

### Game data and updates
- **Verify files** in `Options` → `Updates…` checks the app's own files and lists any that are missing or damaged. It works without internet. `Repair` downloads the same version again from GitHub, replaces the files and restarts the app; your settings, game data, logs and exports are kept. If a newer version is out, `Update…` fixes the files instead. (1.11.0)
- After an update, files the new version no longer uses move to a `Remove` folder inside the app's folder, and a popup says so once. You can delete the folder yourself or click `Delete it for me` in that popup, which deletes only the files the app moved. Before, old files stayed in the app's folder. (1.11.0)
- **One Updates window** (`Options` → `Updates…`) for the app and the game data, with release notes, `Check now`, `Skip this version` and `Remind me later`. (1.7.0)
- **One-click app update** that checks the download against GitHub's SHA-256 checksum, replaces the program files and restarts; settings, lookup tables, logs and exports are not touched. (1.7.0)
- A once-a-day check, a blue `⬆ Update to …` button in the menu bar, and a launch popup when something new is found. (1.7.0, 1.7.2)
- **The app checks for a newer version of itself every time it starts**, with automatic checks on, instead of once a day, so a release published after that day's check is offered at the next start. The game data is still checked once a day. The update popup still comes at most once a day (the blue button stays), unless it has a newer version or newer game data to show than last time. In `Options` → `Updates…`, the switch now reads `Check when the app starts`, and the game data line says when game data was last checked if that wasn't with the app's last check. (1.9.2)
- The Updates window no longer opens with the release notes highlighted. (1.9.2)
- `Update game data` now saves the new game version. Before, the new items arrived but the lookup tables kept their old version number, so the app showed "Genshin Impact 7.2" next to "Newest 7.3" and every update said "Already up to date (7.2)". `Download again` already worked. The Updates window now says "Updated to game data 7.3" when only the version number changed. (1.9.3)
- When GitLab's download limit stops `Update game data`, the Updates window now says until when GitLab asked to wait and that your current game data still works for scans. Before, it showed the first-install message ("couldn't download the game data it needs…"), and the line with the time to try again was cut off. (1.9.3)
- In `Options` → `Updates…`, a grey note next to `Download again` says that GitLab allows only a few downloads an hour, so click it once. Each click downloads all the game data again, and several clicks in a row can make GitLab refuse downloads for a while. (1.9.4)
- Updating the lookup tables also refreshes characters already in your lists, and constellation talents come from the game's own skill links. (1.6.0)
- The first lookup-table download happens after the window opens, with a clear popup on success or failure; `Scan Genshin` waits until the tables are there. (1.6.1)
- The update check and all links point to this repository. (1.5.0)

### Under the hood
- The download is about 13 MB smaller (16 MB once unzipped), because files the app never used are gone, including an extra text-reading model. (1.11.0)
- Builds with the `dotnet` CLI (SDK-style projects, adapted from dmitry-shishkin's 1.4.11), plus an offline MSTest test project. (1.5.0)
- Dead code, an unused library and the last compiler warnings removed. (1.6.0)

## AI-assisted development

The changes in this fork, from version 1.5.0 on, were made with AI coding tools: [Claude Code](https://claude.com/claude-code) (Anthropic's Claude models) and, from version 1.10.0, also [Google Antigravity](https://antigravity.google) (Google's Gemini models). These tools wrote the code, tests and documentation changes. The maintainer directed the work, reviewed it, and checked fixes with real in-game scans before they were committed. Commits written this way generally carry a `Co-Authored-By:` line naming Claude or Gemini.

The code inherited from Andrewthe13th, taiwenlee and dmitry-shishkin (see [Credits](#credits)) is their own work and is not covered by this note.

## Credits

This project started as a fork of [taiwenlee/Inventory_Kamera](https://github.com/taiwenlee/Inventory_Kamera), which is itself a fork of [Andrewthe13th/Inventory_Kamera](https://github.com/Andrewthe13th/Inventory_Kamera), and is now maintained as its own repository. The source code lives at [Randell157/Inventory_Kamera_Fork](https://github.com/Randell157/Inventory_Kamera_Fork).

- [Andrewthe13th/Inventory_Kamera](https://github.com/Andrewthe13th/Inventory_Kamera): the original Inventory Kamera.
- [taiwenlee/Inventory_Kamera](https://github.com/taiwenlee/Inventory_Kamera): the fork this project started from (version 1.4.5).
- [dmitry-shishkin/Inventory_Kamera](https://github.com/dmitry-shishkin/Inventory_Kamera): the SDK-style build setup, the Cryo Traveler lookup fix and the material quantity reader (with their offline tests and recorded game data) are adapted from its 1.4.11 release (MIT).
- [Cinzel](https://github.com/NDISCOVER/Cinzel) (Copyright 2020 The Cinzel Project Authors, [SIL Open Font License 1.1](InventoryKamera/fonts/Cinzel-OFL.txt)): heading font in the Gacha Savior themes.
- [Nunito Sans](https://github.com/Fonthausen/NunitoSans) (Copyright 2016 The Nunito Sans Project Authors, [SIL Open Font License 1.1](InventoryKamera/fonts/NunitoSans-OFL.txt)): UI font in the Gacha Savior themes.

## License

- This project is distributed under the [MIT license](LICENSE).
- This project uses third-party libraries and other resources that may be distributed under other licenses.

---

All rights reserved by © Cognosphere Pte. Ltd. This project is not affiliated with nor endorsed by HoYoverse. Genshin Impact™ and other properties belong to their respective owners.
