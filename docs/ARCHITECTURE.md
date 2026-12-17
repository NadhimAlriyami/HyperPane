# HyperPane architecture

Designed by Nadhim Al.riyami. WPF on .NET Framework 4.8, code-only UI (no compiled XAML) so that `build.cmd` can use the
C# 5 compiler that ships with Windows. The only markup is `src/theme.xaml`, embedded as a resource and parsed at start-up.

## Folder layout

```
HyperPane\
  HyperPane.exe          built app (single file, no dependencies)
  build.cmd              compile with %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
  build-installer.cmd    build + package with Inno Setup
  Restore-Explorer.cmd   undoes the default-file-manager switch made by versions before 1.2.1 (HKCU only)
  HyperPane.csproj       optional `dotnet build` project (same sources, LangVersion 5)
  LICENSE.txt  README.md
  installer\HyperPane.iss
  docs\ARCHITECTURE.md  docs\schema.sql
  src\
    Program.cs         entry point, single instance, tray icon + menu, global hotkey, Run key, default-file-manager registry
    MainWindow.cs      5-zone layout, tabs (TabView), filter chips, sessions and workspaces, status bar
    Actions.cs         command registration, key dispatch, context menu, clipboard / delete / rename / new / zip
    FilePane.cs        one browser pane: breadcrumbs, virtualized details table, MillerView, drag & drop, watcher
    Sidebar.cs         favorites, drives, tag smart folders, cloud/remote, recent
    Inspector.cs       previews (image / code / media / shell thumbnail), metadata, tags, folder notes, Highlighter
    Panels.cs          QueuePanel (speed graphs) and TerminalPanel
    Tools.cs           checksums, duplicates, sync/diff (with saved profiles), image converter
    Rename.cs          batch renamer: RenameSpec, Renamer engine (functions + <tags>), dialog, presets, undo
    Thumbs.cs          Grid view: virtualizing wrap panel, background thumbnail loader + disk cache, Dimensions/Duration reader
    Media.cs           FFmpeg bridge: codec probe, poster frame, converted preview cache
    SettingsWindow.cs  searchable settings, workspace manager, shortcut remapper, About
    Transfers.cs       background copy / move / extract engine with pause, cancel, conflict rules, persistence
    Files.cs           FileItem, Icons cache, Lister (FindFirstFileEx), FilterSpec, GitInfo, FolderSizer
    Core.cs            AppInfo, Log, S (settings), Theme, Tags, Fmt, PathUtil
    Keymap.cs          Cmd registry, gesture parsing, keymap import/export
    Db.cs              SQLite via winsqlite3.dll + schema
    Json.cs            tiny JSON reader/writer
    Native.cs          Win32 / shell P/Invoke
    Ui.cs              glyphs, themed buttons, menus, dialogs, Shell helpers
    theme.xaml         control styles and cell templates
    app.ico  logo.png  app.manifest  AssemblyInfo.cs
```

## State management

- **Settings**: `S` is a key/value cache over the `settings` table; `S.Set` writes through and raises `S.Changed`, which the
  window uses to re-theme or refresh panes. No settings files.
- **Session**: `MainWindow.CaptureSession()` serialises every `TabView` (layout, pin/lock/colour, each pane's path, view mode,
  sort and filter chips) to JSON. It is saved to `settings["session.last"]` every 45 s, on hide and on exit. A named
  workspace is the same JSON stored in `workspaces`.
- **Panes**: each `FilePane` owns its listing. `Reload()` cancels the previous `CancellationTokenSource`, lists + filters +
  sorts on a worker thread, then swaps `ItemsSource` on the UI thread. Git status and folder sizes arrive later and update
  rows through `INotifyPropertyChanged`. A `FileSystemWatcher` triggers a debounced refresh that keeps selection and scroll.
- **Tags**: in memory (`Tags`) backed by `tags` / `file_tags`; `Tags.Changed` refreshes rows, sidebar and inspector.
- **Transfers**: `Transfers` runs one worker thread over a job list; the UI polls `Transfers.Version` (300 ms) instead of
  receiving cross-thread events. Jobs are inserted into `transfer_jobs` when queued and deleted when finished.
- **Commands**: every action is a `Cmd` in `Keymap`; toolbar buttons, menus and keys all call `MainWindow.Do(id)`.

## Performance notes

- Directory reads use `FindFirstFileExW` with `FindExInfoBasic` + `FIND_FIRST_EX_LARGE_FETCH` and build light `FileItem` objects.
- Lists are `VirtualizingStackPanel` with container recycling: only visible rows exist. Icons are resolved per extension and cached.
- Sorting uses `StrCmpLogicalW` (Explorer's natural order) off the UI thread.
- When hidden in the tray the working set is trimmed (`SetProcessWorkingSetSize`).
