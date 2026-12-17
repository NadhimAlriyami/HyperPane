# HyperPane

**High-speed file explorer for Windows 11 with dark and light themes — Designed & Architected by Nadhim Al.riyami**

Open source under the MIT licence (see `LICENSE.txt`). Everything needed to change and rebuild it is in this folder.

![HyperPane main window](docs/screenshot-main.png)

![Quick Look folder summary](docs/screenshot-2.png)

## Run / build

| What | How |
|---|---|
| Run | double-click `HyperPane.exe` |
| Rebuild after editing `src\` | double-click `build.cmd` (uses the C# compiler built into Windows; nothing to install) |
| Make an installer | `build-installer.cmd` (needs free Inno Setup 6: `winget install JRSoftware.InnoSetup`) → `installer\Output\HyperPane-Setup.exe` with Author: Nadhim Al.riyami |
| Optional SDK build | `dotnet build -c Release` (uses `HyperPane.csproj`) |
| Emergency: give folders back to Explorer | `Restore-Explorer.cmd` |

Requirements: Windows 10 2004+ / Windows 11, x64. Uses .NET Framework 4.8 and SQLite (`winsqlite3.dll`), both part of Windows.
Source is written in C# 5 on purpose so the in-box compiler can build it.

## Using HyperPane next to Windows Explorer

HyperPane runs alongside Explorer and does not take over the folder "open" handler. Open it from the tray icon, with the
global hotkey (default Ctrl+Alt+E), or with **Open in HyperPane** in the folder right-click menu (Settings > General & Startup).
Earlier versions shipped `Make-HyperPane-Default.cmd` to replace Explorer; it was removed in 1.2.1 because antivirus
software (Kaspersky System Watcher) treats rewriting those registry entries as malware behaviour. If you ran it before,
`Restore-Explorer.cmd` undoes it; you can delete `Make-HyperPane-Default.cmd` if it is still in the folder.

## Video and audio preview (FFmpeg)

The inspector first tries the Windows media engine. If that fails (missing codec, or Windows Media Player components not
installed) and `ffmpeg.exe` is found, HyperPane plays the file itself: FFmpeg decodes frames and sound and HyperPane
displays them, so no Windows codec is needed for any format. FFmpeg is looked for in Settings > Performance > FFmpeg,
next to HyperPane, in sibling app folders such as `GameAudioBalancer`, and on PATH. The preview is 360p / 24 fps.

## Search box

Typing filters the current folder as you type (names, or extensions like `.png .mp3`). **Enter** searches the folder and
all subfolders and adds a Folder column; **Esc** or the Clear button on the blue bar returns to the normal view.
The funnel button adds filters by type, size, date and tag.

## Selecting and dragging

Press on a name or icon and drag to move / copy (same drive = move, other drive = copy, Shift = move, Ctrl = copy).
Press on the empty part of a row and drag to sweep-select a range of rows. Drop targets: panes, folders, sidebar,
breadcrumbs and tabs. "Copy to / Move to" in the right-click menu lists other panes, tabs and favorites.

## Thumbnail grid, Dimensions and Duration (1.2)

- **Grid** button in the command bar or **Ctrl+G** switches a pane between the details table and a thumbnail grid. Ctrl + mouse wheel changes the thumbnail size (64–256 px); the choice is saved per pane.
- Thumbnails load in the background, only for what is on screen, so a folder with 100,000 files still opens instantly. Images use the Windows thumbnail provider; videos fall back to an FFmpeg frame when Windows has none. Results are cached in `%LOCALAPPDATA%\HyperPane\thumbs` (size limit in Settings, default 512 MB).
- New **Dimensions** and **Duration** columns (right-click the column header to show or hide). Click the header to sort by pixel count or length; right-click empty space ▸ **Sort by** does the same in grid view.
- Dragging files over a tab opens it only after the pointer rests there for 2 seconds, so crossing the tab strip does not switch tabs. The delay is in Settings > Tabs & Workspaces (milliseconds, 0 = immediately).
- **Tabs can be dragged** left and right to reorder them. Ctrl+Shift+PageUp / PageDown moves the current tab. Pinned tabs stay at the front.

## Copy / move progress and paste (1.3)

- Copy and move show a **small progress window** like Windows Explorer: one progress bar per transfer with pause and cancel,
  and it closes by itself when the transfer finishes. It stays open only if something failed. Closing it does not stop the copy.
  The docked queue at the bottom is still there (Ctrl+Q, or turn the small window off in Settings > File Operations & Safety).
- The overwrite / skip / rename question always opens in front of the progress window. Overwriting clears read-only and
  hidden flags on the old file, stops HyperPane's own preview of it and retries for a moment if the file is busy.
  If it still fails, the progress window stays open and shows the Windows reason (also written to `error.log`).
- **Paste (Ctrl+V) also works for pictures and text.** After "Copy image" in a browser, paste in a folder to get
  `Pasted image <date time>.png`; with text on the clipboard you get `Pasted text <date time>.txt` (UTF-8).
  If the clipboard holds both, HyperPane asks which one to save.

## Safety when dragging (1.3.4)

- **Flat view and search results show files from all subfolders in one list.** Dropping those rows back on the same list
  does nothing (before 1.3.4 it moved them out of their subfolders into the top folder).
- A move by drag and drop asks "Move … to …?" first (Settings > File Operations & Safety to turn off). Copies never ask.
- A drag only starts after the pointer moves 10 px, so a shaky click does not start one.
- Every move, overwrite and delete is recorded in `%LOCALAPPDATA%\HyperPane\operations.log`
  (Settings > File Operations & Safety > Operations history), so a missing file can be traced.

## Workspaces

Save the open tabs and pane layouts as a named workspace (Ctrl+Shift+S) and load it from the **Workspaces** menu.
Every workspace in that menu has a small save button on the right that overwrites it with the tabs open now.
After adding, closing or reordering tabs, **Workspaces ▸ Update “name” with current tabs** (Ctrl+Alt+S) writes them back to the
workspace you last loaded or saved (ticked in the menu). Settings > Tabs & Workspaces has an **Update** button per workspace
and an option to keep the active workspace up to date automatically.

## Batch rename

Rename (Ctrl+Shift+R, or F2 with several items) stacks functions, modelled on Flash Renamer: Find & Replace with wildcards
(`*` = anything, so `*` alone is the whole name; `:` = one or more; `?` = one character), skip / max count, regex with
`$1`, swap mode; Add text at position; Remove characters; Add counter; Free format; Move section; Casing; Spaces;
Zero-pad numbers. Tags work in every text box: `<Name> <Ext> <FullName> <Counter> <NumFiles> <Parent> <Parent-2> <Date>
<Date-yyyyMMdd> <Time> <CDate> <NowDate> <NowTime> <Size> <SizeB> <Width> <Height> <Left-3> <Right-3> <Mid-2-6> <FLetter>
<Rnd4> <Clipboard>`. Counter setup: start, step, digits / auto padding, restart per folder. Presets and Undo are in the window.

## What is in version 1.0

- **Tabs & workspaces** – pin, lock to a folder, colour-code, rename, duplicate; session auto-restore; named workspaces (save / load / default / export & import `.json`), also in the tray menu.
- **Chip filter bar** – `.mp3 .png` (typed directly), `ext:png,fbx` `size:>100MB` `size:1MB..50MB` `modified:today|week|>30d|<7d|2026-01-31` `tag:urgent` `type:dir` `regex:^IMG_`, free text, regex toggle.
- **Views** – virtualized details table (Name, Size, File Age, Ext, Modified, Git; right-click the header to choose columns), Miller columns, single / dual / quad panes, Flat view (flatten all subfolders, up to 400,000 files).
- **Breadcrumbs** – click a segment, `›` lists its subfolders, click empty space (Ctrl+L) to type or paste a path.
- **Sidebar** – favorites, drives with capacity bars, tag smart folders, OneDrive / Google Drive / Dropbox folders, saved network (SMB / WSL) paths, recent folders.
- **Inspector** – zoomable image preview, syntax-coloured code preview, scrubbable audio/video player, metadata (resolution, duration, bitrate, line count, OBJ vertex/face count), tags, per-folder notes + checklist stored in the database (optional export to `HyperPane-notes.md`).
- **Transfer queue** – copy / move / zip-extract in the background with speed graph, pause / resume / cancel, conflict rules (Ask, Skip, Overwrite if newer, Auto-rename); unfinished jobs survive a restart (they come back paused).
- **Tools** – bulk rename with live preview (find/replace, regex, `{n:000}` patterns), MD5 / SHA-256 checksums with verify, duplicate finder, folder sync / diff, image converter (PNG/JPG/BMP/TIFF/GIF + resize), compress to zip, open terminal here, embedded mini terminal (Ctrl+`).
- **Windows integration** – start with Windows (`--minimized`), close / minimize to tray, tray menu, global summon hotkey (default Ctrl+Alt+E), single instance, default-file-manager switch, "Open in HyperPane" folder menu.
- **Settings (Ctrl+,)** – searchable; dark and light themes (Dark / Midnight / OLED / light), accent colour, density, font; shortcut remapper with conflict detection and keymap export / import; About & credits.

## Added since the first version

- **Web tabs** – a built-in browser (Edge WebView2) in a tab, with tabs inside the tab, tab colours, workspaces that remember them, a default download folder and zoom. Show a web page beside a folder, or a folder beside a web page.
- **Quick Look (Space)** – images scaled to fit the window, video and audio, 3D models (FBX, OBJ, glTF), and a folder summary: total size, file types by size, largest and most recent files, newest pictures.
- **Inspector for several items and folders** – selecting many files, or one folder, shows a thumbnail grid of what is inside.
- **Clean metadata** – removes camera, GPS, author, software and hidden data from images, Office and OpenDocument files, MP3, video and plain text; clears AI marks and chatbot phrases; can stamp your own author, copyright and title instead.
- **Optimize, convert, join and reverse** – smaller images and videos, format conversion, and joining or reversing videos.
- **Audio balance for games** – sorts files into sound effects, music and speech, measures loudness, and exports balanced WAV or OGG.
- **Miller columns, quick recycle button, linked panes, spring-loaded folders, folder merge, undo, vault, links and archive browsing.**

## Not in 1.0 (honest list)

- No NTFS MFT / Everything index: search is the live filter plus Flat view of the current folder, not an instant whole-disk index.
- No built-in SFTP / FTP client and no cloud API login. Cloud = the locally synced folders; network = UNC/SMB paths.
- One main window ("New Tab" instead of "New Window").
- Git Bash / PowerShell in the mini terminal run one command at a time (not an interactive console). Use "Open terminal here" for a full one.
- FBX polygon counts and video codec names are not read (OBJ counts and average bitrate are).
- Archive extraction is zip only.
- Tags live in HyperPane's database keyed by path; they follow renames and moves done inside HyperPane, not ones done elsewhere.

## Default shortcuts (all remappable)

Ctrl+T new tab · Ctrl+W close tab · Ctrl+Tab next tab · Alt+←/→ back/forward · Alt+↑ up · Ctrl+R refresh · Ctrl+L path · Ctrl+F filter ·
Ctrl+1 / 2 / 4 single / dual / quad · Tab switch pane · Ctrl+U swap panes · F5 copy to other pane · F6 move to other pane ·
Ctrl+M Miller · Ctrl+G thumbnail grid · Ctrl+Shift+F flat · Ctrl+H hidden files · Ctrl+B sidebar · Ctrl+I inspector · Ctrl+` terminal · Ctrl+Q queue ·
F2 rename · Del delete · Shift+Del delete permanently · Ctrl+Shift+N new folder · Ctrl+Shift+C copy path · Alt+Enter properties ·
Ctrl+Shift+R bulk rename · Ctrl+Shift+Y sync · Ctrl+Shift+U duplicates · Ctrl+Shift+H checksums · Ctrl+Shift+S save workspace · Ctrl+, settings.
Mouse: middle-click a folder = open in background tab; middle-click a tab = close.

## Data

`%LOCALAPPDATA%\HyperPane\hyperpane.db` (settings, workspaces, tags, notes, queue) and `error.log`; `thumbs\` holds the thumbnail cache. Delete the folder to reset HyperPane.
