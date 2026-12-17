// HyperPane - Designed by Nadhim Al.riyami
// Searchable Settings & Preferences window (Ctrl+,) including Workspaces manager, shortcut remapper and About.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HyperPane
{
    sealed class SettingsWindow : Window
    {
        readonly MainWindow host;
        readonly ListBox cats = new ListBox();
        readonly StackPanel page = new StackPanel();
        readonly TextBox search = new TextBox();
        readonly TextBlock searchHint = new TextBlock();

        sealed class Def
        {
            public string Cat, Label, Help, Kind, Key, DefVal; public string[] Options; public Action Click; public string ButtonText;
            public Func<bool> GetBool; public Action<bool> SetBool;
        }
        readonly List<Def> defs = new List<Def>();
        static readonly string[] Categories = { "General & Startup", "Appearance & Layout", "Performance & Indexing", "Tabs & Workspaces", "File Operations & Safety", "Editors & Open with", "Metadata", "Audio Balance", "Keyboard Shortcuts", "Guide", "About & Credits" };

        public SettingsWindow(MainWindow h, string category)
        {
            host = h;
            Title = "HyperPane Settings"; Width = 980; Height = 680; MinWidth = 760; MinHeight = 460;
            WindowStartupLocation = h.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            ShowInTaskbar = !h.IsVisible; UseLayoutRounding = true;
            SetResourceReference(BackgroundProperty, "Bg"); SetResourceReference(ForegroundProperty, "Text");
            SetResourceReference(FontSizeProperty, "FontSz"); SetResourceReference(FontFamilyProperty, "FontFam");
            BorderThickness = new Thickness(1); SetResourceReference(BorderBrushProperty, "Edge");
            SourceInitialized += delegate { Native.DarkTitleBar(this, Theme.Bg); };
            S.Changed += OnThemeKey; Closed += delegate { S.Changed -= OnThemeKey; };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape && !(Keyboard.FocusedElement is TextBox && ((TextBox)Keyboard.FocusedElement).Tag as string == "capture")) { Close(); e.Handled = true; } };

            Define();

            Grid g = new Grid();
            ColumnDefinition c0 = new ColumnDefinition(); c0.Width = new GridLength(250);
            g.ColumnDefinitions.Add(c0); g.ColumnDefinitions.Add(new ColumnDefinition());
            Border left = new Border(); left.SetResourceReference(Border.BackgroundProperty, "Panel"); left.Padding = new Thickness(12);
            DockPanel lp = new DockPanel();
            Grid sg = new Grid(); sg.Margin = new Thickness(0, 0, 0, 12);
            searchHint.Text = "Search settings\u2026"; searchHint.IsHitTestVisible = false; searchHint.Margin = new Thickness(9, 0, 0, 0); searchHint.VerticalAlignment = VerticalAlignment.Center;
            searchHint.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            search.Height = 30;
            search.TextChanged += delegate { searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Render(); };
            sg.Children.Add(search); sg.Children.Add(searchHint);
            DockPanel.SetDock(sg, Dock.Top); lp.Children.Add(sg);
            TextBlock credit = Ui.Label(AppInfo.Credit, true); credit.FontSize = 11; credit.TextWrapping = TextWrapping.Wrap; credit.Margin = new Thickness(4, 8, 0, 0);
            DockPanel.SetDock(credit, Dock.Bottom); lp.Children.Add(credit);
            foreach (string c in Categories) cats.Items.Add(c);
            cats.SelectedItem = category != null && Categories.Contains(category) ? category : Categories[0];
            cats.SelectionChanged += delegate { if (search.Text.Length > 0) search.Text = ""; else Render(); };
            lp.Children.Add(cats);
            left.Child = lp;
            g.Children.Add(left);
            ScrollViewer sv = new ScrollViewer(); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; sv.Focusable = false;
            page.Margin = new Thickness(28, 20, 28, 28);
            sv.Content = page; Grid.SetColumn(sv, 1); g.Children.Add(sv);
            Content = g;
            Render();
        }

        void OnThemeKey(string key) { if (key == "ui.theme") Dispatcher.BeginInvoke(new Action(delegate { Native.DarkTitleBar(this, Theme.Bg); })); }

        // ------------------------------------------------------------------ definitions
        void Toggle(string cat, string key, bool def, string label, string help) { Def d = new Def(); d.Cat = cat; d.Kind = "toggle"; d.Key = key; d.DefVal = def ? "1" : "0"; d.Label = label; d.Help = help; defs.Add(d); }
        void Choice(string cat, string key, string def, string label, string help, params string[] options) { Def d = new Def(); d.Cat = cat; d.Kind = "choice"; d.Key = key; d.DefVal = def; d.Label = label; d.Help = help; d.Options = options; defs.Add(d); }
        void Field(string cat, string key, string def, string label, string help, string kind) { Def d = new Def(); d.Cat = cat; d.Kind = kind; d.Key = key; d.DefVal = def; d.Label = label; d.Help = help; defs.Add(d); }
        void Btn(string cat, string label, string help, string button, Action click) { Def d = new Def(); d.Cat = cat; d.Kind = "button"; d.Label = label; d.Help = help; d.ButtonText = button; d.Click = click; defs.Add(d); }
        void Custom(string cat, string label, string help, Func<bool> get, Action<bool> set) { Def d = new Def(); d.Cat = cat; d.Kind = "ctoggle"; d.Label = label; d.Help = help; d.GetBool = get; d.SetBool = set; defs.Add(d); }

        void Define()
        {
            string c = Categories[0];
            Custom(c, "Start with Windows", "Registers HyperPane under HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run so it launches when you sign in.",
                delegate { return App.GetAutoStart(); }, delegate(bool on) { App.SetAutoStart(on); });
            if (App.IsDefaultFileManager())
                Btn(c, "Folders currently open in HyperPane instead of Explorer",
                    "Left over from an earlier version. Run " + App.RestoreScript + " to give folders, drives and Win+E back to Windows Explorer.",
                    "Show the script", delegate
                    {
                        string dir = System.IO.Path.GetDirectoryName(AppInfo.ExePath);
                        if (!Native.RevealInExplorer(System.IO.Path.Combine(dir, App.RestoreScript))) host.NavigateActive(dir);
                    });
            Custom(c, "Show \u201COpen in HyperPane\u201D in the folder right-click menu", "Adds an entry to Explorer's context menu for folders and folder backgrounds (current user only).",
                delegate { return App.HasFolderVerb(); }, delegate(bool on) { App.SetFolderVerb(on); });

            c = Categories[1];
            Choice(c, "ui.theme", "Dark", "Theme preset", "Dark themes: Dark, Midnight (deep blue), OLED (true black), Midnight Teal, Violet Night. Light themes: Light, Slate Mint, Soft Mint, Warm Alabaster. Each brings its own accent colour; set Accent colour below to override it, or back to #58A6FF to use the theme's own.", Theme.Presets);
            Field(c, "ui.accent", "#58A6FF", "Accent colour", "Used for selection, focus and highlights.", "color");
            Choice(c, "ui.density", "Compact", "UI density", "Row height of file lists.", Theme.Densities);
            Field(c, "ui.rowHeight", "0", "Custom row height (px)", "0 = follow density. Any value from 18 to 48 overrides it.", "int");
            Field(c, "ui.fontSize", "13", "Font size", "10 to 20.", "int");
            Field(c, "ui.font", AppInfo.DefaultFont, "Font family", "Any installed font, e.g. Segoe UI, Inter, Cascadia Code.", "text");
            Toggle(c, "ui.quickBar", true, "Quick bar (coloured icons above the status bar)", "One-click icons for the things that otherwise need a shortcut or the right-click menu. Colours show the group: blue View, purple Panes, green Select, yellow File, red Safety, teal Tools. Hover an icon for a hint.");
            Toggle(c, "ui.quickBar.view", true, "Quick bar: View icons (blue)", "Grid, columns, flat view, hidden files, folder sizes, sidebar, inspector.");
            Toggle(c, "ui.quickBar.panes", true, "Quick bar: Panes icons (purple)", "Link panes, swap, copy and move to the other pane.");
            Toggle(c, "ui.quickBar.select", true, "Quick bar: Select icons (green)", "Select by pattern, deselect by pattern, invert selection.");
            Toggle(c, "ui.quickBar.file", true, "Quick bar: File icons (yellow)", "Quick Look, properties, star, new folder with selection, convert, bulk rename, paste as link.");
            Toggle(c, "ui.quickBar.safety", true, "Quick bar: Safety icons (red)", "Undo, delete, secure wipe.");
            Toggle(c, "ui.quickBar.tools", true, "Quick bar: Tools icons (teal)", "Duplicates, folder sync, terminal, save search, custom commands, command palette, guide.");
            Toggle(c, "ui.sidebar", true, "Show sidebar by default", "Left navigation panel (Ctrl+B).");
            Toggle(c, "ui.inspector", true, "Show inspector by default", "Right-hand preview and metadata panel (Ctrl+I).");
            Toggle(c, "ui.richProperties", true, "HyperPane Properties window (Alt+Enter)", "A wide window with preview, location, media details, attributes, tags and checksums. Off: Alt+Enter opens the classic Windows Properties dialog.");
            Toggle(c, "view.quickLook", true, "Quick Look with the Space bar", "Press Space on a selected file for a large preview. Space or Esc closes it, the arrow keys step through the folder.");
            Toggle(c, "side.dropPin", true, "Drag to pin in the sidebar", "Drag any file, app or folder onto the Favorites heading (or the space under the list) to pin it for one-click access.");
            Toggle(c, "view.sizeBars", true, "Size bars in the Size column", "A soft bar behind each size shows how big the item is compared with the largest one in the list. Turn on folder sizes (Performance) to include folders.");
            Toggle(c, "panes.linked", false, "Link panes (lock-step browsing)", "With two or four panes open, going into a subfolder or back up in the active pane does the same in the others. Ctrl+Alt+L switches it.");
            Toggle(c, "view.inlineExpand", true, "Expand folders in place", "A small arrow before each folder in the details table shows its contents right there, indented, without leaving the current folder. Right / Left arrow keys do the same.");
            Toggle(c, "view.foldersFirst", true, "Keep folders on top", "On: folders are listed before files, whatever the sort. Off: folders and files are sorted together in one list, like Finder.");
            Toggle(c, "view.showHidden", false, "Show hidden files", "Include items with the Hidden attribute (Ctrl+H).");
            Toggle(c, "view.extIcons", true, "Coloured file-type icons in the thumbnail grid", "Shows a small coloured icon for the file type in front of each name in the grid view (" + ExtIcons.Count + " file types built in).");

            c = Categories[2];
            Toggle(c, "perf.folderSizes", false, "Calculate folder sizes in the background", "Fills the Size column for folders. Costs disk activity on huge trees.");
            Toggle(c, "view.gitStatus", true, "Git status integration", "Shows Modified / Staged / Untracked / Clean markers inside repositories (needs git on PATH).");
            Field(c, "perf.flatCap", "400000", "Flat view file limit", "Safety cap for Flatten Folder. Fixed at 400,000 in this build.", "label");
            Field(c, "media.ffmpeg", "", "FFmpeg (video codecs)", "Lets the inspector show codec details and play any format, including ones Windows cannot decode (HEVC, AV1, ProRes, MKV, OGG\u2026). " + (FF.Find() != null ? "Using: " + FF.Find() : "Not found yet \u2014 browse to ffmpeg.exe, or leave empty to auto-detect."), "file");
            Choice(c, "perf.thumbCacheMB", "512", "Thumbnail cache size limit (MB)", "Disk cache for grid-view thumbnails of large images and videos. Currently " + Fmt.Size(ThumbLoader.DiskBytes()) + ". Oldest entries are removed first.", "128", "256", "512", "1024", "2048", "5120", "10240");
            Choice(c, "view.thumbPx", "128", "Thumbnail size (px)", "Cell size in the grid view. Ctrl + mouse wheel changes it too.", "64", "96", "128", "160", "192", "224", "256");
            Toggle(c, "media.alwaysFfmpeg", false, "Always play previews through FFmpeg", "Skip the Windows media engine completely. HyperPane switches to FFmpeg on its own when Windows fails, so this is only needed if previews stutter or show the wrong picture.");
            Btn(c, "Caches", "Thumbnails, icons, folder sizes and video poster frames.", "Clear caches", delegate { FF.TrimCache(true); FF.Reset(); ThumbLoader.Clear(true); Icons.Clear(); FolderSizer.Clear(); host.ForEachPane(delegate(FilePane p) { p.Refresh(); }); host.Toast("Caches cleared"); });
            Btn(c, "Data folder", "Settings, workspaces, tags, notes and the transfer queue live in one SQLite file.", "Open data folder", delegate { if (Db.DataDir != null) Shell.Open(Db.DataDir); });

            c = Categories[3];
            Toggle(c, "web.enabled", true, "Browser tabs", "A web browser inside HyperPane (Edge engine): the globe button next to + in the tab strip, or Ctrl+Shift+B. Off = the button and the \u201COpen in browser tab\u201D item disappear.");
            Toggle(c, "web.inner", true, "Tabs inside the browser", "Links that open a new window (target=_blank, pop-ups, the + button in the browser bar) become tabs inside the same browser tab, with their own tab strip. Off = each one opens as a separate HyperPane tab.");
            Toggle(c, "ws.webTabs", true, "Save browser tabs in workspaces", "A workspace (and the tabs restored at start) remembers every tab inside each browser tab, with its colour and order. Off = only the page you are on is saved.");
            Field(c, "web.home", "https://www.google.com", "Browser home page", "Opened by new browser tabs and the Home button of the browser tab.", "text");
            Choice(c, "web.search", "Google", "Search engine", "Used when you type words (not an address) in the browser tab's address bar.", "Google", "Bing", "DuckDuckGo");
            Field(c, "web.dlFolder", "", "Browser download folder", "Files downloaded in a browser tab go here. Empty = the browser's normal behaviour (it asks, then saves to Downloads). Name clashes get a number, nothing is overwritten.", "folder");
            Toggle(c, "web.dlAsk", false, "Ask where to save each download", "On = the save dialog opens in your download folder. Off = downloads save quietly into it.");
            Toggle(c, "web.dlReveal", false, "Show finished downloads in a folder window", "Opens Windows Explorer with the downloaded file selected when a download finishes.");
            Choice(c, "web.zoom", "100", "Browser page zoom (%)", "Zoom of every page when a browser tab opens. Applies to newly opened browser tabs.", "75", "90", "100", "110", "125", "150", "175", "200");
            Choice(c, "tabs.closeGoes", "Right", "After closing a tab, activate", "Which neighbour becomes active.", "Right", "Left");
            Toggle(c, "tabs.wsAutoUpdate", false, "Keep the active workspace up to date automatically", "When on, tabs you open, close or move are written back to the workspace you last loaded or saved. When off, use Workspaces \u25B8 Update (Ctrl+Alt+S).");
            Toggle(c, "tabs.autoColor", true, "Automatic colour groups", "Tabs under the same top-level folder (for example D:\\My Apps) share a colour and open next to each other. A colour you pick by hand always wins.");
            Toggle(c, "tabs.noDuplicates", false, "Duplicate tab prevention", "Opening a folder that is already open switches to that tab instead.");
            Field(c, "tabs.dragSwitchMs", "2000", "Delay before a tab opens while dragging files over it (ms)", "Hold dragged files on a tab this long and it opens so you can drop into it. 2000 = 2 seconds. 0 = open immediately.", "int");
            Field(c, "tabs.newTabPath", "", "New tab opens", "Leave empty for This PC.", "folder");

            c = Categories[4];
            Choice(c, "ops.conflict", "Ask", "Default conflict resolution", "What the transfer queue does when a file already exists.", "Ask", "Skip", "Overwrite if newer", "Auto-rename");
            Toggle(c, "ops.progressWindow", true, "Show copy / move progress in a small window", "Like Windows Explorer: a small window with a progress bar that closes by itself when the copy is finished. Turn off to use the docked transfer queue at the bottom instead (Ctrl+Q shows it either way).");
            Choice(c, "ops.copyThreads", "Auto", "Parallel copy (files at once)", "How many small files are copied or moved at the same time. More is much faster with thousands of small files on an SSD or NVMe drive. Auto uses up to 8 on internal drives, 4 on network drives and 1 on USB sticks. Choose 1 or 2 if the files are on a mechanical hard disk, where parallel copying is slower. Big files are always copied one at a time.", "Auto", "1", "2", "4", "8", "16");
            Choice(c, "ops.csvSeparator", "Auto", "CSV export separator", "The character between columns when a folder tree is exported to CSV. Auto uses the list separator of your Windows region, which is what Excel expects. Pick the other one if Excel shows everything in one column.", "Auto", "Comma ,", "Semicolon ;", "Tab");
            Choice(c, "ops.shredPasses", "3", "Secure wipe passes", "How many times Secure wipe (right-click) overwrites a file before deleting it. 1 is enough against ordinary recovery tools; more is slower.", "1", "3", "7");
            Btn(c, "Custom commands", "Your own programs and scripts in the right-click menu, with {selected_files} and {current_dir}. Hotkeys for them are set under Keyboard Shortcuts.", "Edit\u2026", delegate { host.EditUserCommands(); });
            Toggle(c, "ops.browseArchives", true, "Browse inside archives", "Opening a .zip, .7z, .rar or .tar shows it like a folder. Only the folder you look at is unpacked, into HyperPane's cache, and the view is read-only. Off: archives open in their own app.");
            Toggle(c, "ops.folderMerge", true, "Offer to merge folders", "Dropping a folder where one with the same name already exists asks whether to merge: only missing and newer files are copied. Off: the conflict rule above is used for every file.");
            Toggle(c, "ops.newFolderSel", true, "\u201CNew folder with selection\u201D in the right-click menu", "Puts the selected items into a brand-new folder next to them (Ctrl+Alt+N).");
            Toggle(c, "ops.springFolders", true, "Spring-loaded folders", "While dragging files, hold them over a folder for a moment and it opens, so you can drop several levels deep in one motion. The pane returns to where it was when the drag ends.");
            Toggle(c, "ops.confirmDragMove", true, "Ask before moving files dropped with the mouse", "A dropped move asks \u201CMove \u2026 to \u2026?\u201D first, so an accidental drag cannot relocate files. Copies never ask.");
            Btn(c, "Operations history", "Every move, overwrite and delete HyperPane performs is written to operations.log, so a missing file can be traced.", "Open history", delegate { string f = System.IO.Path.Combine(Db.DataDir, "operations.log"); if (System.IO.File.Exists(f)) Shell.Open(f); else host.Toast("Nothing recorded yet"); });
            Toggle(c, "ops.queueAutoHide", true, "Close the transfer queue when it finishes", "When every copy / move is done without errors the queue clears itself and hides, and the panes refresh. It stays open if something failed.");
            Toggle(c, "ops.confirmDelete", true, "Confirm before delete", "Ask before sending items to the Recycle Bin.");
            Toggle(c, "ops.recycle", true, "Delete to Recycle Bin", "Off = Delete removes files permanently (always asks first). Shift+Delete is always permanent.");
            Toggle(c, "ops.keepOverwritten", false, "Keep a copy of files that get overwritten", "OFF by default because it uses disk space. When on, a paste or move that replaces a file first keeps the old version (files over the size limit are skipped, copies older than the days below are removed, never more than 2 GB in total). Restore them from Tools, Recent actions and restore.");
            Choice(c, "ops.keepOverwrittenDays", "7", "Keep overwritten copies for (days)", "Older copies are deleted automatically.", "1", "3", "7", "14", "30");
            Choice(c, "ops.keepOverwrittenMaxMB", "200", "Do not keep overwritten files bigger than (MB)", "Bigger files are not copied before they are replaced.", "50", "200", "500", "1000");
            Toggle(c, "backup.enabled", false, "Automatic backup of chosen folders", "OFF by default because backups use disk space. When on, the folders below are checked on the timer and only changed files are copied to the backup folder. Replaced and deleted files go to a History folder that is cleaned up by age and by the size limit below. The very first backup is always started by hand with Back up now, after it shows how big it will be.");
            Field(c, "backup.sources", "", "Folders to back up", "Full paths separated by ; \u2014 use the button below to add one. Build, cache and .git folders are skipped.", "text");
            Btn(c, "Add a folder to back up", "Pick a folder; it is added to the list above.", "Add folder\u2026", delegate
            {
                using (System.Windows.Forms.FolderBrowserDialog fb = new System.Windows.Forms.FolderBrowserDialog())
                    if (fb.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        string cur = S.Get("backup.sources", ""); S.Set("backup.sources", cur.Trim().Length == 0 ? fb.SelectedPath : cur.TrimEnd(';') + ";" + fb.SelectedPath);
                        Render();
                    }
            });
            Field(c, "backup.dest", "", "Backup folder (another drive is best)", "A folder named HyperPane Backup is created inside it.", "folder");
            Choice(c, "backup.minutes", "30", "Check for changes every (minutes)", "Only changed files are copied, so a short interval costs little space.", "10", "15", "30", "60", "120");
            Choice(c, "backup.keepDays", "14", "Keep old versions for (days)", "History older than this is deleted automatically.", "3", "7", "14", "30", "60");
            Choice(c, "backup.maxGB", "5", "Largest size of kept old versions (GB)", "When the history gets bigger, the oldest versions are deleted first. This is the cap that protects your disk space.", "1", "2", "5", "10", "20", "50");
            Choice(c, "backup.maxFileMB", "500", "Skip single files bigger than (MB)", "Very large files (videos, builds) are left out of the backup.", "50", "100", "500", "2000");
            Btn(c, "Back up now", "Starts a backup right away. The first one shows its size and asks before copying.", "Back up now", delegate { AutoBackup.BackupNow(host); });
            Btn(c, "Backup folder", "Open the backup folder to find older versions of your files.", "Open", delegate { AutoBackup.OpenFolder(host); });

            c = Categories[5];
            Toggle(Categories[5], "ql.model3d", true, "3D preview in Quick Look (Space)", "Select an FBX, OBJ, GLB or .blend and press Space to see it as a 3D model you can rotate. Textures are found automatically. Turn off to see OBJ as text again.");
            Field(Categories[5], "blender.path", "", "Blender (for .blend 3D preview)", "Path to blender.exe. Leave empty to find it automatically in Program Files. Only .blend files need it; FBX, OBJ and GLB preview without it.", "file");
            foreach (Editors.Slot sl in Editors.Slots) Field(c, sl.Key, "", sl.Label, sl.Help + " Empty = off (no \u201CEdit in\u2026\u201D item).", "file");

            c = Categories[6];
            Field(c, "meta.author", "", "My name (author)", "Written into every cleaned file in place of whatever was there. Leave empty to write no name at all.", "text");
            Field(c, "meta.title", "", "Title", "Optional. Written into JPEG, PNG, Office, OpenDocument and video/audio files.", "text");
            Field(c, "meta.desc", "", "Description / comment", "Optional. Written as the picture description or document description.", "text");
            Field(c, "meta.keywords", "", "Keywords (comma separated)", "For example: 3d, art, stylized.", "text");
            Field(c, "meta.software", "", "Software / creator tool", "For example: Blender 4.2. Written as the creating software.", "text");
            Field(c, "meta.company", "", "Company / organization", "Written into JPEG, PNG and Office files.", "text");
            Field(c, "meta.web", "", "Website / contact", "Written into JPEG, PNG (as the contact URL) and video/audio comments.", "text");
            Field(c, "meta.copyright", "", "My copyright line", "For example: \u00A9 2026 Nadhim Al.riyami. Written into cleaned JPEG, PNG, Office and video/audio files.", "text");
            Toggle(c, "meta.stamp", true, "Stamp my metadata on cleaned files", "When off, cleaned files carry no author or copyright at all.");
            Choice(c, "meta.mode", "Copy", "Save cleaned files as", "Copy = a new file named name_clean next to the original. Replace = the original is replaced and kept as name_original.", "Copy", "Replace");
            Choice(c, "meta.dates", "Keep", "File dates (Created, Modified, Accessed)", "Keep = cleaned files keep the dates of the originals. Now = reset them to the moment of cleaning. Custom = set all three to the date below.", "Keep", "Now", "Custom");
            Field(c, "meta.customDate", "2020-01-01 12:00", "Custom date", "Used when File dates is Custom. Format: 2020-01-01 12:00.", "text");
            Toggle(c, "meta.backup", true, "When replacing originals, keep a backup", "Replace mode keeps the original as name_original. Off = the original is gone after cleaning.");
            Toggle(c, "meta.sub", true, "Include sub-folders when adding a folder", "Clean metadata on a folder also goes through the folders inside it.");
            Field(c, "meta.suffix", "_clean", "Suffix for cleaned copies", "Copy mode names the new file name + this suffix.", "text");
            Toggle(c, "meta.ads", true, "Remove download marks (Zone.Identifier)", "Windows marks files that came from the internet. Off = the mark is copied onto the cleaned file."); 
            Toggle(c, "meta.icc", true, "Keep colour profile (ICC)", "Removing it can make colours look different. Leave on unless you want every byte of extra data gone.");
            Toggle(c, "meta.unity", true, "Unity-safe mode", "Never touches Library, Temp, Logs, obj, UserSettings, .git or .meta files, and writes copies for Unity projects into _Scrubbed so GUIDs and references stay intact.");

            c = Categories[7];
            Toggle(c, "ab.menu", true, "Show \u201CBalance audio\u201D in the right-click menu", "For audio files and folders. One click writes balanced copies into a folder next to the originals using the profile below.");
            Choice(c, "ab.platform", "PC", "Target platform", "Sets the loudness of speech, the anchor everything else is placed around. PC is an estimate; Console, Handheld, Mobile, VR and Trailer follow published standards.", AudioBalance.Platforms.Select(delegate(AbPlatform p) { return p.Name; }).ToArray());
            Choice(c, "ab.style", "Action", "Game style", "Sets how loud SFX, music, ambience and foley sit relative to speech. These offsets are mixing-practice estimates.", AudioBalance.Styles.Select(delegate(AbStyle p) { return p.Name; }).ToArray());
            Toggle(c, "ab.auto", true, "Balance each file to its target loudness", "Off = the level adjustments in the Audio Balance panel are applied as plain dB gain.");
            Choice(c, "ab.format", "OGG Vorbis", "Output format", "OGG Vorbis is small and what most game engines use. WAV 24-bit keeps full quality.", "OGG Vorbis", "WAV 24-bit");
            Choice(c, "ab.rate", "48000", "Sample rate", "Keep = leave each file as it is.", "48000", "44100", "Keep");
            Field(c, "ab.sub", "balanced", "Output folder name", "Created next to each original (or inside each folder you selected).", "text");
            Choice(c, "ab.q.sfx", "5", "OGG quality: SFX", "Vorbis quality 0 to 10. 5 is about 160 kbps.", "3", "4", "5", "6", "7", "8");
            Choice(c, "ab.q.bgm", "6", "OGG quality: music", "6 is about 192 kbps.", "3", "4", "5", "6", "7", "8");
            Choice(c, "ab.q.speech", "4", "OGG quality: speech", "4 is about 128 kbps.", "3", "4", "5", "6", "7", "8");
            Choice(c, "ab.q.amb", "5", "OGG quality: ambience", "5 is about 160 kbps.", "3", "4", "5", "6", "7", "8");
            Choice(c, "ab.q.foley", "4", "OGG quality: foley", "4 is about 128 kbps.", "3", "4", "5", "6", "7", "8");
            Toggle(c, "ab.mono.speech", true, "Speech as mono", "Halves the size of voice files with no audible loss for most games.");
            Toggle(c, "ab.mono.sfx", false, "SFX as mono", "Only for engines that spatialise sounds themselves.");
            Toggle(c, "ab.mono.foley", false, "Foley as mono", "Only for engines that spatialise sounds themselves.");
            Toggle(c, "ab.strip", true, "Remove tags and metadata", "Cleaner, smaller files.");
            Toggle(c, "ab.trim", false, "Trim silence at the start and end", "Off by default. Keeps a few milliseconds so attacks and tails are not cut.");
            Choice(c, "ab.trim.db", "-60", "Silence threshold (dB)", "Quieter than this counts as silence.", "-50", "-60", "-70");
            Toggle(c, "ab.trim.loops", true, "Do not trim music, ambience or loops", "Trimming a loop would break its seam.");
            Toggle(c, "ab.fade", false, "Fade in at the start", "Off by default. A short fade removes clicks.");
            Choice(c, "ab.fade.ms", "1000", "Fade-in length (ms)", "Never more than a quarter of the file.", "250", "500", "1000", "2000");
            Toggle(c, "ab.fade.loops", true, "Do not fade loops", "A fade on a loop would dip every cycle.");
            Toggle(c, "ab.fade.sfx", true, "Do not fade SFX or foley", "Keeps percussive attacks intact.");
            Choice(c, "ab.ceiling", "-1.0", "True-peak ceiling (dBTP)", "No file may peak above this. -1.0 is the usual standard.", "-0.5", "-1.0", "-1.5", "-2.0");

            c = Categories[8];
            Toggle(c, "keys.vim", false, "Vim-style navigation", "j / k move, h goes up, l opens, g / G jump to top / bottom in file lists.");
        }

        // ------------------------------------------------------------------ rendering
        void Render()
        {
            page.Children.Clear();
            string q = search.Text.Trim();
            if (q.Length > 0)
            {
                Header("Search results");
                int n = 0;
                foreach (Def d in defs)
                    if (d.Label.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (d.Help ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) { page.Children.Add(RowFor(d, true)); n++; }
                foreach (Cmd cmd in Keymap.All)
                    if (cmd.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) { page.Children.Add(ShortcutRow(cmd)); n++; }
                if (n == 0) page.Children.Add(Ui.Label("No settings match \u201C" + q + "\u201D.", true));
                return;
            }
            string cat = cats.SelectedItem as string ?? Categories[0];
            Header(cat);
            foreach (Def d in defs) if (d.Cat == cat) page.Children.Add(RowFor(d, false));
            if (cat == Categories[3]) RenderWorkspaces();
            if (cat == Categories[8]) RenderShortcuts();
            if (cat == Categories[9]) RenderGuide();
            if (cat == Categories[10]) RenderAbout();
        }

        void Header(string text)
        {
            TextBlock t = new TextBlock(); t.Text = text; t.FontSize = 20; t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(0, 0, 0, 14);
            page.Children.Add(t);
        }
        void SubHeader(string text)
        {
            TextBlock t = new TextBlock(); t.Text = text.ToUpperInvariant(); t.FontSize = 11; t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(0, 22, 0, 8);
            t.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            page.Children.Add(t);
        }

        Border Card(UIElement left, UIElement right)
        {
            Border b = new Border(); b.CornerRadius = new CornerRadius(7); b.Padding = new Thickness(14, 10, 14, 10); b.Margin = new Thickness(0, 0, 0, 6);
            b.BorderThickness = new Thickness(1);
            b.SetResourceReference(Border.BackgroundProperty, "Panel"); b.SetResourceReference(Border.BorderBrushProperty, "Border");
            DockPanel dp = new DockPanel(); dp.LastChildFill = true;
            if (right != null) { FrameworkElement fe = right as FrameworkElement; if (fe != null) { fe.VerticalAlignment = VerticalAlignment.Center; fe.Margin = new Thickness(18, 0, 0, 0); } DockPanel.SetDock(right, Dock.Right); dp.Children.Add(right); }
            dp.Children.Add(left);
            b.Child = dp;
            return b;
        }

        static StackPanel Texts(string label, string help)
        {
            StackPanel sp = new StackPanel(); sp.VerticalAlignment = VerticalAlignment.Center;
            TextBlock l = new TextBlock(); l.Text = label; l.TextWrapping = TextWrapping.Wrap; sp.Children.Add(l);
            if (!string.IsNullOrEmpty(help)) { TextBlock hp = Ui.Label(help, true); hp.FontSize = 11.5; hp.TextWrapping = TextWrapping.Wrap; hp.Margin = new Thickness(0, 2, 0, 0); sp.Children.Add(hp); }
            return sp;
        }

        UIElement RowFor(Def d, bool showCat)
        {
            StackPanel texts = Texts(d.Label, showCat ? d.Cat + "  \u2022  " + d.Help : d.Help);
            FrameworkElement ctl = null;
            if (d.Kind == "toggle")
            {
                CheckBox cb = new CheckBox(); cb.IsChecked = S.B(d.Key, d.DefVal == "1");
                cb.Click += delegate { S.Set(d.Key, cb.IsChecked == true); if (d.Key == "ui.sidebar" || d.Key == "ui.inspector") host.ApplyPanels(); if (d.Key == "general.startMinimized" && App.GetAutoStart()) App.SetAutoStart(true); };
                ctl = cb;
            }
            else if (d.Kind == "ctoggle")
            {
                CheckBox cb = new CheckBox(); cb.IsChecked = d.GetBool();
                cb.Click += delegate { d.SetBool(cb.IsChecked == true); cb.IsChecked = d.GetBool(); };
                ctl = cb;
            }
            else if (d.Kind == "choice")
            {
                ComboBox co = new ComboBox(); co.Width = 210;
                foreach (string o in d.Options) co.Items.Add(o);
                co.SelectedItem = S.Get(d.Key, d.DefVal); if (co.SelectedIndex < 0) co.SelectedIndex = 0;
                co.SelectionChanged += delegate { S.Set(d.Key, (string)co.SelectedItem); };
                ctl = co;
            }
            else if (d.Kind == "button")
            {
                Button b = new Button(); b.Content = d.ButtonText; b.Click += delegate { d.Click(); };
                ctl = b;
            }
            else if (d.Kind == "label") ctl = Ui.Label(S.Get(d.Key, d.DefVal), true);
            else if (d.Kind == "color")
            {
                StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
                Border sw = new Border(); sw.Width = 26; sw.Height = 26; sw.CornerRadius = new CornerRadius(5); sw.Margin = new Thickness(0, 0, 10, 0);
                sw.Background = new SolidColorBrush(Theme.C(S.Get(d.Key, d.DefVal)));
                Button pick = new Button(); pick.Content = "Choose\u2026";
                pick.Click += delegate { string c = Ui.PickColor(this, S.Get(d.Key, d.DefVal)); if (c != null) { S.Set(d.Key, c); sw.Background = new SolidColorBrush(Theme.C(c)); } };
                sp.Children.Add(sw); sp.Children.Add(pick); ctl = sp;
            }
            else if (d.Kind == "hotkey")
            {
                TextBox tb = CaptureBox(S.Get(d.Key, d.DefVal), delegate(string g)
                {
                    uint m, vk;
                    if (g.Length > 0 && !Keymap.ParseHotkey(g, out m, out vk)) { host.Toast("A global hotkey needs Ctrl, Alt, Shift or Win plus a key"); return false; }
                    S.Set(d.Key, g);
                    if (!App.RegisterHotkey()) host.Toast("That shortcut is already taken by Windows or another app");
                    return true;
                });
                ctl = tb;
            }
            else
            {
                StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
                TextBox tb = new TextBox(); tb.Text = S.Get(d.Key, d.DefVal); tb.Width = d.Kind == "int" ? 80 : 250;
                Action commit = delegate
                {
                    string v = tb.Text.Trim();
                    if (d.Kind == "int") { int n; if (!int.TryParse(v, out n)) { tb.Text = S.Get(d.Key, d.DefVal); return; } if (n < 0) { v = "0"; tb.Text = v; } }
                    S.Set(d.Key, v);
                };
                tb.LostKeyboardFocus += delegate { commit(); };
                tb.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { commit(); e.Handled = true; } };
                sp.Children.Add(tb);
                if (d.Kind == "folder" || d.Kind == "file")
                {
                    Button br = Ui.ToolBtn(G.Folder, null, "Browse", delegate
                    {
                        if (d.Kind == "folder")
                        {
                            using (System.Windows.Forms.FolderBrowserDialog f = new System.Windows.Forms.FolderBrowserDialog())
                                if (f.ShowDialog() == System.Windows.Forms.DialogResult.OK) { tb.Text = f.SelectedPath; commit(); }
                        }
                        else
                        {
                            Microsoft.Win32.OpenFileDialog f = new Microsoft.Win32.OpenFileDialog(); f.Filter = "Programs (*.exe)|*.exe|All files (*.*)|*.*";
                            if (f.ShowDialog(this) == true) { tb.Text = f.FileName; commit(); }
                        }
                    });
                    br.Margin = new Thickness(4, 0, 0, 0); sp.Children.Add(br);
                }
                ctl = sp;
            }
            return Card(texts, ctl);
        }

        /// <summary>Read-only box that records the next key combination pressed.</summary>
        TextBox CaptureBox(string current, Func<string, bool> accept)
        {
            TextBox tb = new TextBox(); tb.Text = current; tb.Width = 170; tb.IsReadOnly = true; tb.Tag = "capture"; tb.TextAlignment = TextAlignment.Center;
            tb.ToolTip = "Click, then press the new shortcut. Backspace clears, Esc cancels.";
            tb.GotKeyboardFocus += delegate { tb.SetResourceReference(Control.BorderBrushProperty, "Accent"); };
            tb.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                e.Handled = true;
                Key k = Keymap.RealKey(e);
                if (Keymap.IsModifier(k)) return;
                if (k == Key.Escape) { Keyboard.ClearFocus(); return; }
                string g = k == Key.Back && Keyboard.Modifiers == ModifierKeys.None ? "" : Keymap.Compose(Keyboard.Modifiers, k);
                if (accept(g)) tb.Text = g;
            };
            return tb;
        }

        // ------------------------------------------------------------------ workspaces manager
        void RenderWorkspaces()
        {
            SubHeader("Saved workspaces");
            Button save = new Button(); save.Content = "Save current tabs as workspace\u2026"; save.HorizontalAlignment = HorizontalAlignment.Left; save.Margin = new Thickness(0, 0, 0, 10);
            save.Click += delegate
            {
                string n = Ui.Prompt(this, "Save workspace", "Workspace name", "");
                if (!string.IsNullOrWhiteSpace(n)) { host.SaveWorkspace(n.Trim()); Render(); }
            };
            StackPanel top = new StackPanel(); top.Orientation = Orientation.Horizontal;
            top.Children.Add(save);
            Button imp = new Button(); imp.Content = "Import .json\u2026"; imp.Margin = new Thickness(8, 0, 0, 10);
            imp.Click += delegate
            {
                Microsoft.Win32.OpenFileDialog f = new Microsoft.Win32.OpenFileDialog(); f.Filter = "HyperPane workspace (*.json)|*.json";
                if (f.ShowDialog(this) != true) return;
                try
                {
                    string js = File.ReadAllText(f.FileName);
                    Dictionary<string, object> d = Json.Obj(Json.Parse(js));
                    if (d == null || Json.List(d, "tabs").Count == 0) { Ui.Info(this, "Import", "That file is not a HyperPane workspace."); return; }
                    string name = Json.Str(d, "name", Path.GetFileNameWithoutExtension(f.FileName));
                    Db.Exec("INSERT OR REPLACE INTO workspaces(name, json, is_default, updated_at) VALUES(?, ?, 0, ?)", name, js, Db.Now());
                    App.RefreshTrayMenu(); Render();
                }
                catch (Exception ex) { Ui.Info(this, "Import", ex.Message); }
            };
            top.Children.Add(imp);
            page.Children.Add(top);

            List<object[]> rows = Db.Query("SELECT name, is_default, updated_at, json FROM workspaces ORDER BY name COLLATE NOCASE");
            if (rows.Count == 0) page.Children.Add(Ui.Label("No workspaces yet. Arrange your tabs and panes, then save them here or with Ctrl+Shift+S.", true));
            foreach (object[] r in rows)
            {
                string name = (string)r[0]; bool isDef = Convert.ToInt64(r[1]) != 0; string js = (string)r[3];
                int tabs = Json.List(Json.Obj(Json.Parse(js)), "tabs").Count;
                StackPanel btns = new StackPanel(); btns.Orientation = Orientation.Horizontal;
                btns.Children.Add(Ui.ToolBtn(G.OpenNew, "Load", "Replace the current tabs with this workspace", delegate { host.LoadWorkspace(name); Close(); }));
                btns.Children.Add(Ui.ToolBtn(G.Save, "Update", "Overwrite this workspace with the tabs that are open now", delegate { host.SaveWorkspace(name); Render(); }));
                btns.Children.Add(Ui.ToolBtn(G.Star, isDef ? "Default \u2713" : "Set default", "Used by \u201CLoad default workspace\u201D at startup", delegate
                {
                    Db.Exec("UPDATE workspaces SET is_default=0"); if (!isDef) Db.Exec("UPDATE workspaces SET is_default=1 WHERE name=?", name); Render();
                }));
                btns.Children.Add(Ui.ToolBtn(G.Rename, null, "Rename", delegate
                {
                    string n = Ui.Prompt(this, "Rename workspace", "New name", name);
                    if (string.IsNullOrWhiteSpace(n) || n.Trim() == name) return;
                    if (Db.Scalar("SELECT COUNT(*) FROM workspaces WHERE name=?", n.Trim()) != "0") { Ui.Info(this, "Rename", "A workspace with that name already exists."); return; }
                    Db.Exec("UPDATE workspaces SET name=? WHERE name=?", n.Trim(), name); if (S.Get("ws.current", "") == name) S.Set("ws.current", n.Trim()); App.RefreshTrayMenu(); Render();
                }));
                btns.Children.Add(Ui.ToolBtn(G.Save, null, "Export as .json", delegate
                {
                    Microsoft.Win32.SaveFileDialog f = new Microsoft.Win32.SaveFileDialog(); f.Filter = "HyperPane workspace (*.json)|*.json"; f.FileName = name + ".json";
                    if (f.ShowDialog(this) != true) return;
                    try
                    {
                        Dictionary<string, object> d = Json.Obj(Json.Parse(js)) ?? new Dictionary<string, object>();
                        d["name"] = name; File.WriteAllText(f.FileName, Json.Write(d));
                    }
                    catch (Exception ex) { Ui.Info(this, "Export", ex.Message); }
                }));
                btns.Children.Add(Ui.ToolBtn(G.Delete, null, "Delete", delegate
                {
                    if (!Ui.Confirm(this, "Delete workspace", "Delete the workspace \u201C" + name + "\u201D?", "Delete")) return;
                    Db.Exec("DELETE FROM workspaces WHERE name=?", name); App.RefreshTrayMenu(); Render();
                }));
                page.Children.Add(Card(Texts(name, tabs + (tabs == 1 ? " tab" : " tabs") + (isDef ? "  \u2022  default workspace" : "") + (name == MainWindow.ActiveWorkspace() ? "  \u2022  active" : "")), btns));
            }
        }

        // ------------------------------------------------------------------ shortcuts
        UIElement ShortcutRow(Cmd c)
        {
            TextBox box = null;
            box = CaptureBox(c.Gesture, delegate(string g)
            {
                if (g.Length > 0)
                {
                    Cmd other = Keymap.Find(g);
                    if (other != null && other != c)
                    {
                        string r = Ui.Choose(this, "Shortcut conflict", g + " is already assigned to \u201C" + other.Title + "\u201D.", "Reassign", "Cancel");
                        if (r != "Reassign") return false;
                        Keymap.Set(other.Id, "");
                        Keymap.Set(c.Id, g);
                        Dispatcher.BeginInvoke(new Action(Render));
                        return true;
                    }
                }
                Keymap.Set(c.Id, g);
                return true;
            });
            StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
            sp.Children.Add(box);
            Button reset = Ui.ToolBtn(G.Refresh, null, "Reset to " + c.Default, delegate { Cmd o = Keymap.Find(c.Default); if (o != null && o != c) Keymap.Set(o.Id, ""); Keymap.Set(c.Id, c.Default); Render(); });
            reset.Margin = new Thickness(4, 0, 0, 0); reset.IsEnabled = c.Gesture != c.Default;
            sp.Children.Add(reset);
            Border card = Card(Texts(c.Title, null), sp);
            card.Padding = new Thickness(14, 5, 14, 5); card.Margin = new Thickness(0, 0, 0, 3);
            return card;
        }

        void RenderShortcuts()
        {
            StackPanel top = new StackPanel(); top.Orientation = Orientation.Horizontal; top.Margin = new Thickness(0, 12, 0, 0);
            Button exp = new Button(); exp.Content = "Export keymap\u2026";
            exp.Click += delegate
            {
                Microsoft.Win32.SaveFileDialog f = new Microsoft.Win32.SaveFileDialog(); f.Filter = "HyperPane keymap (*.json)|*.json"; f.FileName = "hyperpane-keymap.json";
                if (f.ShowDialog(this) == true) { try { File.WriteAllText(f.FileName, Keymap.Export()); } catch (Exception ex) { Ui.Info(this, "Export", ex.Message); } }
            };
            Button imp = new Button(); imp.Content = "Import keymap\u2026"; imp.Margin = new Thickness(8, 0, 0, 0);
            imp.Click += delegate
            {
                Microsoft.Win32.OpenFileDialog f = new Microsoft.Win32.OpenFileDialog(); f.Filter = "HyperPane keymap (*.json)|*.json";
                if (f.ShowDialog(this) == true) { try { int n = Keymap.Import(File.ReadAllText(f.FileName)); host.Toast(n + " shortcuts imported"); Render(); } catch (Exception ex) { Ui.Info(this, "Import", ex.Message); } }
            };
            Button rst = new Button(); rst.Content = "Reset all to defaults"; rst.Margin = new Thickness(8, 0, 0, 0);
            rst.Click += delegate { if (Ui.Confirm(this, "Reset shortcuts", "Restore every shortcut to its default?", "Reset")) { Keymap.ResetAll(); Render(); } };
            top.Children.Add(exp); top.Children.Add(imp); top.Children.Add(rst);
            page.Children.Add(top);
            string group = null;
            foreach (Cmd c in Keymap.All)
            {
                if (c.Group != group) { group = c.Group; SubHeader(group); }
                page.Children.Add(ShortcutRow(c));
            }
        }

        // ------------------------------------------------------------------ about
        // The in-app guide: what each feature is, how to use it step by step, and what to know about it.
        void RenderGuide()
        {
            TextBlock intro = Ui.Label("Every feature, with what it is for and how to use it step by step. Almost everything here is also in the right-click menu, so no shortcut has to be memorised. Shortcuts can be changed under Keyboard Shortcuts.", true);
            intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 0, 0, 6); page.Children.Add(intro);
            SubHeader("Getting around");
            GuideCard("Tabs", "Each tab is its own folder view, like tabs in a web browser. Use them to keep several folders open at once.", new string[] { "Press Ctrl+T (or the + at the end of the tab strip) to open a new tab.", "Click a tab to switch to it. Drag a tab left or right to reorder.", "Right-click a tab to pin it, lock it to a folder, give it a colour or rename it.", "Middle-click a folder to open it in a new tab in the background." }, "Close a tab with Ctrl+W or a middle-click on it. Ctrl+Alt+T reopens the last closed tab.");
            GuideCard("Panes", "Panes split one tab into two or four folder views side by side, so you can copy between folders without switching.", new string[] { "Right-click empty space, Panes, and choose Single, Dual or Quad (or use the 1 / 2 / 4 buttons in the top bar).", "Click inside a pane to make it the active one. Its path bar is highlighted.", "F5 copies and F6 moves the selected items to the other pane." }, "Tab on the keyboard jumps between panes.");
            GuideCard("Path bar", "The row above each list shows where you are. Every folder name in it is a button.", new string[] { "Click any folder name in the path to jump straight to it.", "Click the small arrow between two names to list that folder's subfolders.", "Click the empty part of the bar to type or paste a full path, then press Enter." }, "Back and Forward are Alt+Left and Alt+Right. Alt+Up goes up one level.");
            GuideCard("Command palette", "A search box for everything: type a few letters and HyperPane finds the tab, workspace, favorite, recent folder or command you mean.", new string[] { "Right-click empty space and choose Command palette (or press Ctrl+K).", "Type part of a name, for example ren for Bulk rename, or the name of a folder you visited.", "Use Up and Down to choose a result and press Enter." }, "Use this when you cannot remember where something is in the menus or what its shortcut is.");
            GuideCard("Workspaces", "A workspace is a saved set of tabs and pane layouts, for example everything you keep open for one project.", new string[] { "Open the tabs and panes you want.", "Press Ctrl+Shift+S and give the workspace a name.", "Later, open the Workspaces menu and click its name to bring all those tabs back." }, "The small save button next to a workspace in that menu overwrites it with the tabs open now.");
            SubHeader("Views");
            GuideCard("Details table, thumbnail grid and columns", "Three ways to look at the same folder: a table with columns, a grid of pictures, or cascading columns like macOS.", new string[] { "Right-click empty space, View, and pick Thumbnail grid / details or Columns / details.", "In the grid, hold Ctrl and turn the mouse wheel to make thumbnails bigger or smaller.", "In the table, right-click a column header to choose which columns are shown, and click a header to sort by it." }, "The choice is remembered for each pane.");
            GuideCard("Flat view and search", "Flat view shows every file from all subfolders in one list. Search does the same but only keeps the files that match.", new string[] { "Type in the search box at the top to filter the current folder as you type.", "Press Enter to search inside all subfolders as well. A Folder column shows where each result lives.", "Click the funnel button to add filters by type, size, date or tag.", "Press Esc, or Clear on the blue bar, to go back to the normal view." }, "Flat view without a search: right-click empty space, View, Flat view.");
            GuideCard("Saved searches", "A saved search remembers a folder together with its search text and filters, so one click repeats it.", new string[] { "Go to the folder and set up the search or filters you want.", "In the sidebar, press + on Saved Searches and give it a name.", "Click that name any time to reopen the folder with the same search." }, "Right-click a saved search to delete it. Example: Videos over 500 MB in your renders folder.");
            GuideCard("Expand folders in place", "Look inside a folder without leaving the folder you are in. Its contents appear right under it, indented, like in macOS Finder.", new string[] { "In the details table, click the small arrow in front of a folder.", "Click the arrow again to close it. Folders inside it have their own arrows.", "With the keyboard: select the folder and press Right to open, Left to close." }, "Works in the details table only, not in the grid or flat view.");
            GuideCard("Folder sizes and size bars", "Windows never shows how big a folder is. HyperPane can work it out in the background and draw a soft bar behind each size so the biggest items stand out.", new string[] { "Right-click empty space and tick Show folder sizes.", "Wait a moment while the Size column fills in for folders.", "Look at the bars: the longest bar is the largest item in the list." }, "Sizes are worked out for up to 3,000 folders per list and are cached. Untick the same item to switch it off.");
            GuideCard("Keep folders on top", "Decides whether folders are always listed before files, or mixed in with them in one sorted list.", new string[] { "Right-click empty space, Sort by.", "Tick or untick Keep folders on top." }, "Mixed sorting is useful when sorting by date, so the newest thing is first whether it is a file or a folder.");
            GuideCard("Markers in the grid", "Small signs on thumbnails tell you what a file is without opening it.", new string[] { "A play symbol with a time means the file is a video; the time is its length.", "The small coloured icon before a name shows the file type.", "A gold star in the corner means you starred it. Coloured dots at the bottom are its tags." }, "The coloured type icons can be switched off under Appearance and Layout.");
            SubHeader("Selecting and previewing");
            GuideCard("Box selection", "Drag a rectangle with the mouse to select everything it touches.", new string[] { "Press the mouse on empty space (in the grid, the blank area around a picture also works).", "Drag: a rectangle follows the mouse and items inside it become selected.", "Hold Ctrl or Shift while dragging to add to what is already selected." }, "Pressing on a picture or a name drags the file instead of drawing a box.");
            GuideCard("Select by pattern", "Select or deselect many files at once by a name pattern instead of clicking each one.", new string[] { "Right-click, Select, Select by pattern (or press Num + on the number pad).", "Type a pattern. A star stands for anything: *.png is every PNG, *_backup* is every name containing _backup.", "Press Enter. Use Deselect by pattern (Num -) to remove matches from the selection." }, "Several patterns at once: separate them with a semicolon, for example *.png;*.jpg. Invert selection is in the same menu.");
            GuideCard("Quick Look", "A large preview of the selected file without opening its app. Works for images, video, music, text, PDF and Office documents.", new string[] { "Select a file.", "Press Space, or right-click it and choose Quick Look.", "Use the arrow keys to move to the next or previous file while the preview stays open.", "Press Space or Esc to close. Enter opens the file in its own app." }, "Video and music start playing straight away and loop; click the picture to pause. PDF and Office previews depend on what is installed on the PC.");
            GuideCard("Inspector", "The panel on the right. It shows a preview and facts about whatever is selected, plus notes for the current folder.", new string[] { "File and folder sizes are coloured so big ones stand out: green under 1 MB, yellow up to 50 MB, orange up to 500 MB, red above. For a folder click Calculate total size first.", "Right-click empty space, View, Inspector, to show or hide it.", "Select a file to see its preview, size, dates and media details.", "Use the Tags row to tag it, and the Convert button to change its format.", "Write notes or a checklist for the current folder at the bottom; they are saved automatically." }, "Notes are kept in HyperPane's own database, not inside your folders.");
            GuideCard("Properties", "One wide window with everything about a file: where it is, how big, when it changed, video and audio details, attributes, tags and checksums.", new string[] { "Select a file or folder.", "Right-click it and choose Properties (or press Alt+Enter).", "Click any folder in the path to go there. Tick boxes change attributes at once." }, "The Windows properties button at the bottom opens the classic dialog, for example for permissions.");
            SubHeader("Organising");
            GuideCard("Star", "A quick mark for files you want to find again. It is separate from tags.", new string[] { "Right-click a file or folder and choose Mark with star.", "A gold star appears on its thumbnail and after its name.", "Right-click again and choose Remove star to clear it." }, "The star follows the file when you rename or move it inside HyperPane, but not when you move it in Windows Explorer.");
            GuideCard("Tags", "Coloured labels such as Urgent or Review. A file can have several, and each tag has its own list of everything carrying it.", new string[] { "Right-click one or more items, Tags, and tick a tag. New tag creates your own.", "Tagged items show a coloured dot.", "In the sidebar, click a tag under Tag Smart Folders to see every item with that tag, wherever it is stored." }, "Deleting inside a tag folder only removes the tag, never the file.");
            GuideCard("New folder with selection", "Puts the items you selected into a brand-new folder in one step.", new string[] { "Select the loose files.", "Right-click them and choose New folder with selection.", "Type a name for the folder and press Enter. The files move into it." }, "Undo (Ctrl+Z) puts them back.");
            GuideCard("Bulk rename", "Rename many files at once by rules instead of one at a time.", new string[] { "Select the files, right-click, Bulk rename.", "Add rules, for example Find and Replace, Add counter or Casing. The preview shows the new names as you go.", "Press Rename when the preview looks right." }, "The rename window has its own Undo, and Ctrl+Z in the main window also takes a rename back.");
            GuideCard("Favorites", "Your own shortcuts at the top of the sidebar, for folders, files and apps you use all the time.", new string[] { "Drag any file, app or folder onto the Favorites heading in the sidebar.", "Click a pinned folder to open it in the active pane; click a pinned file or app to open it.", "Right-click a favorite to rename or unpin it." }, "Dropping onto an existing favorite folder moves or copies the files into that folder instead of pinning.");
            GuideCard("Custom commands", "Your own programs and scripts in the right-click menu, working on the selected files or the open folder.", new string[] { "Right-click, Commands, Edit commands.", "Write one line per command: a name, a bar |, then the program and what to give it. Example:   Open in Blender | \"C:\\Program Files\\Blender Foundation\\Blender 4.2\\blender.exe\" {selected_file}", "Save. The command now appears under right-click, Commands." }, "{selected_files} means all selected items, {selected_file} the first one, {current_dir} the open folder. Do not put quotes around them.");
            SubHeader("Copying, moving and deleting");
            GuideCard("Drag and drop", "Move or copy by dragging. HyperPane decides which from where you drop, and asks before moving.", new string[] { "Press on a file's name or picture and drag it to a pane, a folder, a tab or the sidebar.", "Same drive moves, a different drive copies. Hold Shift to force a move or Ctrl to force a copy.", "Confirm the move when asked." }, "Hold Alt while dropping to create a link instead (see Links).");
            GuideCard("Spring-loaded folders", "Lets you drop a file several folders deep in one motion.", new string[] { "Start dragging a file.", "Hold it over a folder without letting go. After a moment the folder opens.", "Repeat for the next level, then drop." }, "When the drag ends the pane returns to the folder it started in.");
            GuideCard("Folder merge", "When you drop a folder where one with the same name already exists, HyperPane asks how to combine them instead of overwriting blindly.", new string[] { "Drop the folder.", "Choose Merge to copy only the files that are missing there or newer than the existing ones.", "Or choose Overwrite all, or Ask for each file." }, "Nothing else in the existing folder is touched by a merge.");
            GuideCard("Linked panes", "For when two panes show two copies of the same folder tree, such as a project and its backup, or a work folder and the copy on your Desktop. With Link on, opening a subfolder in one pane opens the subfolder with the same name in the other, so both stay at the same place in their own tree.", new string[] { "Use two (or four) panes. Put each one at the matching starting folder. Example: left pane in Desktop, right pane in your project's ui folder, and both contain a folder called Game_UI.", "Click Link in the top bar. The button lights up and a yellow LINKED PANES ON line appears in the status bar.", "Open Game_UI in one pane (double-click it). The other pane goes into its own Game_UI by itself.", "Keep going: open a subfolder and the other side follows if it has a folder with that name. Go up, and the other side goes up too.", "Now compare the two sides, or drag the missing files across, without navigating twice.", "Click Link again to switch it off." }, "Link reacts when you go into a folder or up, not when you only select one. If the other side has no folder with that name, it stays where it is and a message tells you. If the two panes show unrelated folders, Link has nothing to match and does nothing.");
            GuideCard("Undo", "Takes back the last thing you did to files.", new string[] { "Press Ctrl+Z, or right-click and choose Undo last rename / move / delete.", "A message in the status bar says what was put back." }, "Works for renames, moves and deletes to the Recycle Bin done in HyperPane since it was started. Copies and permanent deletes cannot be undone.");
            GuideCard("Delete, permanent delete and secure wipe", "Three levels of delete, offered together when you press Delete.", new string[] { "Select the items and press Delete.", "Move to Recycle Bin keeps them restorable.", "Delete permanently removes them at once.", "Secure wipe overwrites them first so recovery tools cannot bring them back." }, "How many times Secure wipe overwrites is set under File Operations and Safety. On an SSD a wipe is not a full guarantee.");
            GuideCard("Links (junctions and symbolic links)", "A link makes a folder or file appear in a second place while it really lives in the first. Useful for moving a heavy folder to another drive without breaking paths.", new string[] { "Copy the folder (Ctrl+C), go to where the link should be, right-click empty space, Paste as link.", "Or drag the folder and hold Alt while dropping.", "Choose Junction for folders. Choose Symbolic link for files." }, "Symbolic links need Windows Developer Mode or administrator rights. Junctions do not.");
            GuideCard("Transfer queue", "Copies and moves run in the background so you can keep working.", new string[] { "Start a copy or move as usual. A small progress window appears.", "Use its buttons to pause or cancel.", "Right-click empty space, View, Transfer queue, to see everything that is running." }, "Unfinished transfers come back paused after a restart.");
            SubHeader("Tools");
            GuideCard("Browse inside archives", "Open a .zip, .7z, .rar or .tar as if it were a folder.", new string[] { "Double-click the archive.", "Browse, preview with Quick Look, or drag files out to copy them.", "Press Up at the top level to return to the folder the archive is in." }, "Read-only: files you add or change there are not saved back into the archive. Only the folder you look at is unpacked.");
            GuideCard("Vault (locked files)", "A vault is one file (name.vhdx) that holds a private, encrypted drive. Windows itself protects it with BitLocker (AES 256), so it also opens from normal Windows Explorer and does not depend on HyperPane. While it is locked the file is unreadable; while it is unlocked it appears as an extra drive in This PC.", new string[] { "Create: right-click empty space in the folder where the vault file should live and choose Create a vault here. Give it a name and a largest size. The file starts small and grows as you add files.", "A window opens and asks for administrator permission, then for the password twice (nothing is shown while you type). The vault then opens as a new drive.", "Use: move or copy the files you want to protect into that drive, and work with them there like any other drive.", "Lock: right-click the vault file and choose Lock vault (amber). Close files and windows that are open from the vault first. The drive disappears from This PC.", "Unlock: right-click the vault file and choose Unlock vault (green). Type the password in the window that opens; the vault drive then opens.", "The menu shows only the one that applies: Unlock vault when it is locked, Lock vault when it is open.", "Without HyperPane: double-click the vault file in Windows Explorer, then click the new drive in This PC and type the password. To lock it there, right-click the drive and choose Eject.", "Delete: lock the vault first, then delete the vault file like any other file. Everything inside goes with it." }, "Creating a vault needs Windows 11 Pro, Enterprise or Education. Creating, locking and unlocking each ask for administrator permission. If the password is forgotten, nobody can recover the files. Moving files in deletes the originals in the normal way; use Secure wipe on the originals if that matters. If Windows shows \u201CCouldn\u2019t mount file \u2026 locked by BitLocker\u201D after a double-click, the vault is attached and only waiting for its password: click its drive in This PC, or use Unlock vault.");
            GuideCard("Browser tab", "A web browser that lives in a normal HyperPane tab, using the same engine as Microsoft Edge. Sign-ins and cookies are kept between sessions.", new string[] { "Open one: click the globe button next to + in the tab strip, press Ctrl+Shift+B, or right-click an .html, .svg or .pdf file and choose Open in browser tab.", "Type an address or a few words in the bar at the top and press Enter. Words are searched with the engine you choose in Settings.", "Links that want a new window (target blank, pop-ups) open as a tab inside the same browser tab, with its own tab strip. The + button in the bar adds one. Drag tabs to reorder them, middle-click or click the x to close, right-click a tab to colour it, move it or reload it. Colours are picked automatically per website until you choose one.", "Copy, paste, select all and find work inside the page when a web page has the focus.", "Downloads: set a download folder, choose whether to be asked each time, and a page zoom, in Settings, Tabs & Workspaces. A notice tells you where each file went.", "The arrow button at the right of the bar opens the same page in your normal browser.", "Browser tabs are restored with the rest of your tabs, and can be pinned, coloured and renamed like any tab." }, "Needs the three WebView2 DLL files next to HyperPane.exe (shipped with it) and the Edge WebView2 Runtime, which Windows 11 includes. Turn the feature off under Settings, Tabs & Workspaces.");
            GuideCard("Web page beside a folder (and the other way round)", "Look at a website and your files at the same time, in one tab.", new string[] { "In a folder tab, click Web in the command bar, next to Link. A browser appears on the right half; drag the divider to resize. Click Web again to hide it; the page is kept.", "In a browser tab, the same spot shows Folder instead. Click it to get a folder pane on the left of the page, click again to go back to the full page.", "It works with the 1, 2 and 4 pane layouts: the folders stay on the left and the web page on the right.", "Copy and paste go to whichever half has the focus: files in the folder, text in the page.", "The side page and the folder switch are saved with the tab, so they come back after a restart." }, "Needs the browser feature (Settings, Tabs & Workspaces, Browser tabs).");
            GuideCard("Rescue tools", "Tools that protect your work and your disk. Find them by right-click, Tools, or in the command palette.", new string[] { "Recent actions and restore: undo the newest rename, move or delete again and again, open the Recycle Bin, and (if switched on in Settings) restore a file that a paste had replaced.", "When you paste and some names already exist, you see how many are newer or older first, then choose: ask each time, keep both, replace only if newer, skip, or replace all.", "Find big and old files: lists the largest files or folders, or big files untouched for two years, so you can free space. Nothing is deleted until you select it and confirm.", "Check asset folder for problems: for Unity projects finds missing or orphan .meta files, spaces and odd characters in names, very long paths and huge textures. It only reports.", "Folder snapshots: remember a folder's names, sizes and dates, and later see exactly what was added, removed or changed. Snapshots hold no file contents.", "Compare two files: select two files, right-click, Tools, Compare. Pictures: side by side, red differences or fade. Text: lines only in one file are coloured.", "Image tools: select images, right-click, Tools, Image tools to resize, trim transparent edges or slice into a grid. New files are written next to the originals.", "Optimize (make smaller): select images or videos, right-click, Optimize. Pick Light, Balanced or Strong and an optional size limit. PNG shrinks with no quality loss; JPEG and video are re-compressed. Videos need FFmpeg. The originals stay; remove them yourself from the result list when satisfied.", "Share this folder with a phone: starts a read-only page on your local network. Type the address shown into the phone's browser and enter the password. It switches off by itself.", "Automatic backup (Settings, File Operations & Safety) is OFF by default. Pick folders and a backup folder, press Back up now once, and after that only changed files are copied. Old versions are removed by age and by a size cap." }, "Backup and overwrite copies use disk space, which is why both are off until you turn them on and both have size limits. The share page is plain HTTP: use it only on your own Wi-Fi, keep the password on, and stop it when finished.");
            GuideCard("Edit in your own app", "Opens a file in the editor you prefer for that kind of file, instead of the Windows default.", new string[] { "Settings, Editors & Open with: pick an app for each kind (audio, video, images, code, scripts, 3D, config and more).", "Right-click a file and choose Edit in followed by the app name; it appears only when an app is set for that type.", "Leave a slot empty to skip it. The last slot is used for any code file not covered above." }, "Nothing is installed or changed; HyperPane only remembers the path to each app.");
            GuideCard("Miller columns", "A view where each folder opens in a new column to its right, so the whole path stays visible.", new string[] { "Switch with the view icons in the quick bar or the View menu.", "Click a folder to open it in the next column. The last column you clicked is the active one: select all, sort, filter and bulk rename act on it.", "Drag a rectangle on empty space to box-select. Switching to the grid or details view opens the active column\u2019s folder and keeps your selection." }, "");
            GuideCard("Clean metadata (privacy)", "Photos, documents and audio/video secretly carry data: GPS position, camera and software, author names, edit history, and for AI pictures the full prompt and settings. This finds it and removes it without re-encoding anything.", new string[] { "Select files or a folder, then click Clean metadata in the Inspector, or right-click, Tools, Clean metadata. Many files at once work the same way.", "The window lists every file with a red, orange or green dot. Click a file to see exactly what it hides, grouped by category. Click a category button at the top to show only files that have it.", "Choose Save as: a new copy (name_clean) or Replace with a backup (name_original), then press Clean. Each result is re-read and checked before it is kept; pixel data and audio/video streams stay identical.", "Settings, Metadata: set your own author and copyright (stamped on cleaned files), the default save mode, file dates and Unity-safe mode.", "Supported: JPEG, PNG, WebP, GIF, Word, Excel, PowerPoint, OpenDocument, MP3, and with FFmpeg MP4, MOV, MKV, WebM, M4A, FLAC, OGG, WAV." }, "Not supported yet: PDF, and comments or tracked changes inside Office files (they are listed but kept). Watermarks inside the pixels are not metadata and are not touched.");
            GuideCard("Join and reverse videos", "Two quick video edits straight from the right-click menu. Originals are never touched.", new string[] { "Select 2, 3 or 4 videos and right-click: the orange \u201CJoin videos into one\u201D item opens a small window where you set the order with the arrows, then press Join.", "Select one video and right-click: the blue \u201CReverse video\u201D item plays it backwards and saves name_reversed next to it. If your Video Utilities app is in the same Apps folder it does the work, which keeps the exact quality and handles long videos.", "Both need FFmpeg (Settings, Performance and Indexing)." }, "Joined clips are matched to the first one\u2019s size and frame rate and saved as name_joined.mp4.");
            GuideCard("3D preview", "See a 3D model without opening any app.", new string[] { "Select an .fbx, .obj, .glb, .gltf or .blend file and press Space.", "Drag with the left mouse button to rotate, right-drag to move, wheel to zoom, F to frame the model.", "Textures in the same folder or a Textures folder next to it are applied automatically.", "Arrow keys move to the next or previous file, Space or Esc closes." }, "Everything is built into HyperPane (the web3d folder next to it); no other app is needed. Only .blend files use Blender, which converts them once. Turn off in Settings, Editors & Open with.");
            GuideCard("Balance audio", "Makes a set of game sounds equally loud for your target platform, without changing the originals.", new string[] { "Select audio files or a folder and right-click: the purple \u201CBalance audio\u201D item (it shows your current profile) opens the Audio Balance window.", "The window lists every file with its type (SFX, BGM, Speech, Ambience or Foley, guessed from the names; hover to see why), its loudness and the gain it will get. Pick platform, game style, per-type adjustments and OGG or WAV on the right, then press Balance & Export: balanced copies go into a \u201Cbalanced\u201D folder next to the originals.", "For no questions at all, right-click, Tools, Balance audio now: it uses the saved profile straight away.", "Settings, Audio Balance holds the profile: platform, style, OGG or WAV, quality, mono, trim and fade.", "Loudness is measured to the EBU R128 standard with FFmpeg, and no file peaks above the true-peak ceiling." }, "Needs FFmpeg (Settings, Performance and Indexing). Types are guessed from names: vo or dialogue = Speech, music or bgm = BGM, amb or wind = Ambience, foley or step = Foley, everything else = SFX.");
            GuideCard("Convert", "Change the format of images, videos and audio files. The originals are never changed; copies are written next to them.", new string[] { "Select the files, right-click, Convert.", "Pick the target format and quality. For video you can also pick a smaller size.", "Press Convert and wait for the progress bar." }, "Video can become MP4, WebM, MOV, MKV, GIF or audio only. Audio can become MP3, OGG, WAV, FLAC or M4A. Video and audio need FFmpeg.");
            GuideCard("Checksums", "A checksum is a fingerprint of a file. Two files with the same checksum are identical.", new string[] { "Select files and press Ctrl+Shift+H, or open Properties to see them for one file.", "Paste an expected value into the box to check a download against it." }, "Useful to confirm that a copy or a download is not damaged.");
            GuideCard("Find duplicates and folder sync", "Find duplicates lists identical files so you can remove the extras. Folder sync compares two folders and copies what is missing or newer.", new string[] { "Right-click empty space, Tools, and choose Find duplicates or Folder sync / diff.", "For sync, open the two folders in two panes first.", "Tick what should be copied or removed, then confirm." }, "Nothing is changed until you confirm.");
            GuideCard("Terminal", "A command line that starts in the folder you are looking at.", new string[] { "Right-click empty space, Tools, Open terminal here, for a full terminal window.", "Or View, Mini terminal, for a small one docked at the bottom." }, "The mini terminal runs one command at a time.");
            SubHeader("The quick bar");
            GuideCard("Quick bar", "The strip of small coloured icons just above the status bar. Each icon does one thing with a single click, so nothing has to be remembered.", new string[] { "Hover the mouse over an icon to read what it does and its shortcut.", "Click the icon. Icons that work on files need something selected first.", "The small word before each group tells you what the colour means." }, "Blue is View, purple is Panes, green is Select, yellow is File, red is Safety (undo, delete, wipe), teal is Tools. Switch the bar off under General and Startup if you do not want it.");
            GuideCard("Three ways to reach anything", "Every feature can be reached without knowing a shortcut.", new string[] { "Right-click a file, or empty space, and look through the menu.", "Click an icon in the quick bar at the bottom.", "Open the Command palette and type what you want in plain words." }, "F1 opens this guide at any time.");
            SubHeader("First steps");
            GuideCard("Your first five minutes", "A short tour that covers the things used most.", new string[] { "Open a folder with pictures or videos and click the first blue icon in the quick bar to see thumbnails.", "Select a file and press Space to preview it; use the arrow keys to walk through the folder; press Space again to close.", "Right-click empty space, Panes, Dual pane. Drag a file from one side to the other.", "Right-click a file and choose Mark with star, then Properties, to see what those do.", "Press Ctrl+Z to undo the move you just made." }, "Nothing in this tour can damage files: moves ask first and can be undone.");
            GuideCard("Where HyperPane keeps its own data", "Settings, tags, stars, notes, saved searches and workspaces live in one database file, separate from your folders.", new string[] { "Open Settings, About and Credits, to see the exact location.", "Back up that folder to keep your tags and workspaces.", "Delete that folder to reset HyperPane completely." }, "Thumbnails and unpacked archive folders are caches in the same place and are safe to clear (Settings, Performance, Clear caches).");
            SubHeader("Questions and answers");
            GuideCard("Why does a video show a thumbnail but not play?", "Windows cannot decode some formats by itself. HyperPane then plays them through FFmpeg.", new string[] { "Open Settings, Performance and Indexing.", "Set FFmpeg to the path of ffmpeg.exe, or leave it empty if FFmpeg sits in a folder next to HyperPane.", "Try the preview again." }, "The same setting is needed to convert video and audio.");
            GuideCard("Why did my tags or stars disappear from a file?", "Tags and stars are stored by HyperPane against the file's location.", new string[] { "If you rename or move the file inside HyperPane, they follow it.", "If you rename or move it in Windows Explorer or another app, HyperPane cannot know, and they are left behind." }, "Move tagged files with HyperPane to keep them.");
            GuideCard("I moved or deleted something by mistake", "Most actions can be taken back.", new string[] { "Press Ctrl+Z, or click the red Undo icon in the quick bar.", "For something deleted earlier, open the Windows Recycle Bin and restore it from there.", "To see exactly what happened, open Settings, File Operations and Safety, Operations history." }, "Secure wipe and permanent delete cannot be undone by anything.");
            GuideCard("The Size column is empty for folders", "Folder sizes are only worked out when you ask, because it means reading every file inside.", new string[] { "Click the Folder sizes icon in the blue group of the quick bar, or right-click empty space and tick Show folder sizes.", "Wait while the numbers fill in." }, "On a very large drive the first pass can take a while; results are cached afterwards.");
            GuideCard("Can I change a shortcut?", "Yes, every shortcut can be changed, including ones for your own custom commands.", new string[] { "Open Settings, Keyboard Shortcuts.", "Find the command, click its shortcut and press the new keys.", "HyperPane warns you if those keys are already used." }, "The full list of current shortcuts is at the end of this guide.");
            // every shortcut as it is set right now, grouped
            SubHeader("All shortcuts (as they are set now)");
            foreach (string grp in Keymap.All.Select(delegate(Cmd k) { return k.Group; }).Distinct().ToList())
            {
                StackPanel gsp = new StackPanel();
                TextBlock gt = new TextBlock(); gt.Text = grp; gt.FontSize = 14.5; gt.FontWeight = FontWeights.SemiBold; gt.Margin = new Thickness(0, 0, 0, 6); gsp.Children.Add(gt);
                foreach (Cmd k in Keymap.All)
                {
                    if (k.Group != grp || string.IsNullOrEmpty(k.Gesture)) continue;
                    DockPanel row = new DockPanel(); row.Margin = new Thickness(0, 1, 0, 1);
                    TextBlock key = new TextBlock(); key.Text = k.Gesture; key.Width = 190; key.FontWeight = FontWeights.SemiBold; key.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                    DockPanel.SetDock(key, Dock.Left); row.Children.Add(key);
                    TextBlock what = new TextBlock(); what.Text = k.Title; what.TextWrapping = TextWrapping.Wrap; row.Children.Add(what);
                    gsp.Children.Add(row);
                }
                if (gsp.Children.Count > 1) page.Children.Add(Card(gsp, null));
            }
        }

        /// <summary>One guide entry: title, what it is, numbered steps, and a note.</summary>
        void GuideCard(string title, string what, string[] steps, string note)
        {
            StackPanel sp = new StackPanel();
            TextBlock t = new TextBlock(); t.Text = title; t.FontSize = 14.5; t.FontWeight = FontWeights.SemiBold; t.TextWrapping = TextWrapping.Wrap; sp.Children.Add(t);
            TextBlock w = new TextBlock(); w.Text = what; w.TextWrapping = TextWrapping.Wrap; w.Margin = new Thickness(0, 4, 0, 8); sp.Children.Add(w);
            TextBlock h = Ui.Label("HOW TO USE IT", true); h.FontSize = 10.5; h.FontWeight = FontWeights.SemiBold; h.Margin = new Thickness(0, 0, 0, 3); sp.Children.Add(h);
            for (int i = 0; i < steps.Length; i++)
            {
                DockPanel row = new DockPanel(); row.Margin = new Thickness(0, 1, 0, 1);
                TextBlock n = new TextBlock(); n.Text = (i + 1) + "."; n.Width = 20; n.FontWeight = FontWeights.SemiBold; n.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                DockPanel.SetDock(n, Dock.Left); row.Children.Add(n);
                TextBlock st = new TextBlock(); st.Text = steps[i]; st.TextWrapping = TextWrapping.Wrap; row.Children.Add(st);
                sp.Children.Add(row);
            }
            if (!string.IsNullOrEmpty(note))
            {
                TextBlock nt = Ui.Label("Good to know:  " + note, true); nt.FontSize = 11.5; nt.TextWrapping = TextWrapping.Wrap; nt.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(nt);
            }
            Border card = Card(sp, null); card.Margin = new Thickness(0, 0, 0, 10);
            page.Children.Add(card);
        }

        void RenderAbout()
        {
            StackPanel sp = new StackPanel(); sp.HorizontalAlignment = HorizontalAlignment.Left;
            try
            {
                using (Stream st = typeof(SettingsWindow).Assembly.GetManifestResourceStream("logo.png"))
                {
                    BitmapImage bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = st; bi.EndInit(); bi.Freeze();
                    Image img = new Image(); img.Source = bi; img.Width = 200; img.Height = 200; img.HorizontalAlignment = HorizontalAlignment.Left; img.Margin = new Thickness(0, 0, 0, 14);
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    sp.Children.Add(img);
                }
            }
            catch { }
            TextBlock name = new TextBlock(); name.Text = "HyperPane"; name.FontSize = 30; name.FontWeight = FontWeights.Light; sp.Children.Add(name);
            TextBlock credit = new TextBlock(); credit.Text = "Designed & Architected by Nadhim Al.riyami"; credit.FontSize = 17; credit.FontWeight = FontWeights.SemiBold; credit.Margin = new Thickness(0, 6, 0, 0);
            credit.SetResourceReference(TextBlock.ForegroundProperty, "Accent"); sp.Children.Add(credit);
            TextBlock tag = Ui.Label("High-speed dark-mode file explorer for Windows 11", true); tag.Margin = new Thickness(0, 6, 0, 0); sp.Children.Add(tag);
            page.Children.Add(sp);

            SubHeader("Build");
            string built = "";
            try { built = File.GetLastWriteTime(AppInfo.ExePath).ToString("yyyy-MM-dd HH:mm"); } catch { }
            page.Children.Add(Card(Texts("Version " + AppInfo.Version, "Build " + built + "  \u2022  " + (Environment.Is64BitProcess ? "x64" : "x86") + "  \u2022  .NET " + Environment.Version + "  \u2022  WPF"), null));
            page.Children.Add(Card(Texts("Storage", Db.Ok ? "SQLite (winsqlite3, built into Windows) \u2014 " + Path.Combine(Db.DataDir ?? "", "hyperpane.db") : "Database unavailable: " + Db.LastError + " \u2014 settings will not persist."), null));

            SubHeader("Open-source & platform attributions");
            page.Children.Add(Card(Texts("Microsoft .NET Framework / Windows Presentation Foundation", "Runtime and UI framework, part of Windows. \u00A9 Microsoft Corporation."), null));
            page.Children.Add(Card(Texts("SQLite", "Embedded database engine, public domain. Loaded from the Windows system copy (winsqlite3.dll)."), null));
            page.Children.Add(Card(Texts("Segoe Fluent Icons", "Icon font included with Windows 11. \u00A9 Microsoft Corporation."), null));
            page.Children.Add(Card(Texts("Git", "Optional. Status markers call your installed git executable; nothing is bundled."), null));
        }
    }
}
