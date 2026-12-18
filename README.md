# HyperPane

**High-speed file explorer for Windows 11 with dark and light themes — Designed & Architected by Nadhim Al.riyami**

Open source under the MIT licence (see `LICENSE.txt`). Everything needed to change and rebuild it is in this folder.

![HyperPane main window](docs/screenshot-main.png)

![Quick Look folder summary](docs/screenshot-2.png)

## Features

**Current version: 1.3.7.** Everything below can be reached from the right-click menu, the quick bar icons or the command palette, so no shortcut has to be memorised. Every feature that can be switched off has an on/off setting, and Settings > Guide explains each one.

### Getting around
- **Tabs** – each tab is its own folder view. Pin, lock to a folder, colour-code, rename, duplicate, drag to reorder, reopen the last closed tab. The session restores when you start the app.
- **Panes** – split a tab into single, dual or quad panes and copy between folders without switching.
- **Path bar** – every folder name is a button, with a drop-down of its subfolders; click the empty space to type or paste a path.
- **Command palette** – type a few letters to find any tab, workspace, favorite, recent folder or command.
- **Workspaces** – save the open tabs and pane layouts under a name and load them later; update them automatically, export and import them, and open them from the tray menu.

### Views
- **Details table, thumbnail grid and Miller columns** – three ways to see a folder: a table with choosable columns (including Dimensions and Duration), a thumbnail grid with adjustable size, or cascading columns that keep the whole path visible.
- **Flat view and search** – flat view lists every file from all subfolders (up to 400,000); search keeps only the files that match, with filters for type, size, date and tag (`ext:png,fbx`, `size:>100MB`, `modified:today`, `tag:urgent`, regex).
- **Saved searches** – a folder plus its search text and filters, repeated with one click.
- **Expand folders in place** – look inside a folder without leaving the one you are in.
- **Folder sizes and size bars** – folder sizes worked out in the background with a soft bar behind each size.
- **Keep folders on top** and **markers on thumbnails** that show what a file is without opening it.

### Selecting and previewing
- **Box selection** and **select by pattern** for picking many files at once.
- **Quick Look (Space)** – a large preview of images (scaled to fit the window), video, music, text, PDF, Office documents and 3D models. On a folder it shows a summary: total size, file types by size, the largest and most recently changed files, and the newest pictures.
- **Inspector** – preview and facts about whatever is selected, including a thumbnail grid when you select several items or a folder, plus notes and a checklist for the current folder.
- **Properties** – one window with location, size, dates, video and audio details, attributes, tags and checksums.
- **3D preview** – see FBX, OBJ and glTF models without opening any app, built into HyperPane.

### Organising
- **Colour** – give files and folders a colour from the right-click menu; it shows in Miller columns.
- **Star** for files you want to find again, and **tags** (coloured labels, several per file, with smart folders in the sidebar).
- **Copy name / copy path**, **invert selection** and **new folder with selection**, **bulk rename** (find and replace, regex, counters, many tags and presets, with undo) and **favorites** at the top of the sidebar.
- **Custom commands** – your own programs and scripts in the right-click menu.
- **Edit in your own app** – open each kind of file in the editor you prefer.

### Copying, moving and deleting
- **Drag and drop** that decides between move and copy, asks before moving, and opens folders you hover over (spring-loaded folders).
- **Folder merge** that asks how to combine folders with the same name instead of overwriting.
- **Linked panes** – two panes showing two copies of a tree (a project and its backup) follow each other.
- **Transfer queue** – copy, move and extract in the background with progress, pause, resume, cancel and conflict rules; unfinished jobs survive a restart.
- **Undo**, three levels of delete (Recycle Bin, permanent, secure wipe) and a **red quick-recycle button** next to the path bar.
- **Links** – create junctions and symbolic links from the menu.

### Tools
- **Web tabs** – a browser in a normal HyperPane tab (Microsoft Edge engine) with tabs inside the tab, tab colours, saved sign-ins, a default download folder and zoom. Show a web page beside a folder, or a folder beside a web page.
- **Clean metadata** – removes GPS, camera, author, software, edit history and hidden data from images, Office and OpenDocument files, MP3, video and plain text, and clears AI marks (prompts, generator names) and chatbot phrases. You can stamp your own author, copyright and title instead, and choose file dates, saving mode and suffix.
- **Convert and optimize** – change the format of images, video and audio, or make them smaller; originals are never changed.
- **Join and reverse videos**, straight from the right-click menu.
- **Balance audio** – makes game sounds equally loud for your target platform, sorting files into sound effects, music and speech, and exports WAV or OGG.
- **Browse inside archives** (.zip, .7z, .rar, .tar), **checksums** (MD5, SHA-256), **find duplicates** and **folder sync**.
- **Vault** – a private encrypted drive in a single file, protected by Windows BitLocker.
- **Share with phone** – share the open folder over your Wi-Fi so a phone on the same network can browse and download from it.
- **Quick zip** – "Compress to .zip" from the right-click menu, no window.
- **Export folder tree to CSV** – a button next to the path bar saves the folder structure as a spreadsheet file, one column per folder level (separator chosen in Settings).
- **Image tools** – resize, trim and slice pictures.
- **Find big and old files**, **folder snapshots** (save a folder's state and compare later) and **compare two files**.
- **Asset check** – scans a folder for Unity `.meta` problems, bad names and huge textures.
- **Rescue tools** – recent actions with restore (undo, overwritten files), an optional back up (off until you set it up in Settings) and a performance report.
- **Terminal** – a command line that starts in the folder you are viewing, and an embedded mini terminal.

### Windows integration and settings
- Starts with Windows, lives in the tray, has a global summon hotkey (default Ctrl+Alt+E), runs as a single instance and adds "Open in HyperPane" to the folder menu. It runs next to Windows Explorer and does not replace it.
- Settings: dark and light themes (Dark, Midnight, OLED and light), accent colour, density, font, remappable shortcuts with conflict detection, and a quick bar of one-click icons.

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

## Not included (honest list)

- No NTFS MFT / Everything index: search is the live filter plus Flat view of the current folder, not an instant whole-disk index.
- No built-in SFTP / FTP client and no cloud API login. Cloud = the locally synced folders; network = UNC/SMB paths.
- One main window ("New Tab" instead of "New Window").
- Git Bash / PowerShell in the mini terminal run one command at a time (not an interactive console). Use "Open terminal here" for a full one.
- FBX polygon counts and video codec names are not read (OBJ counts and average bitrate are).
- Archives open like folders (.zip, .7z, .rar, .tar), but compressing creates zip files only.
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
