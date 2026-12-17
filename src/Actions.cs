// HyperPane - Designed by Nadhim Al.riyami
// Commands, keyboard dispatch, context menus and file operations for the main window.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace HyperPane
{
    sealed partial class MainWindow
    {
        void RegisterCommands()
        {
            if (Keymap.All.Count > 0) return;
            Keymap.Register("tab.new", "Tabs", "New tab", "Ctrl+T", delegate { OpenTab(null, false); });
            Keymap.Register("tab.web", "Tabs", "New browser tab", "Ctrl+Shift+B", delegate { OpenWeb(null, false); });
            Keymap.Register("tab.close", "Tabs", "Close tab", "Ctrl+W", delegate { CloseTab(Current, false); });
            Keymap.Register("tab.next", "Tabs", "Next tab", "Ctrl+Tab", delegate { CycleTab(1); });
            Keymap.Register("tab.prev", "Tabs", "Previous tab", "Ctrl+Shift+Tab", delegate { CycleTab(-1); });
            Keymap.Register("tab.moveLeft", "Tabs", "Move tab left", "Ctrl+Shift+PageUp", delegate { ShiftTab(-1); });
            Keymap.Register("tab.moveRight", "Tabs", "Move tab right", "Ctrl+Shift+PageDown", delegate { ShiftTab(1); });
            Keymap.Register("tab.reopen", "Tabs", "Reopen closed tab", "Ctrl+Alt+T", ReopenTab);
            Keymap.Register("workspace.update", "Tabs", "Update active workspace with current tabs", "Ctrl+Alt+S", UpdateWorkspace);
            Keymap.Register("workspace.save", "Tabs", "Save workspace", "Ctrl+Shift+S", SaveWorkspacePrompt);

            Keymap.Register("nav.back", "Navigation", "Back", "Alt+Left", delegate { ActivePane.GoBack(); });
            Keymap.Register("nav.forward", "Navigation", "Forward", "Alt+Right", delegate { ActivePane.GoForward(); });
            Keymap.Register("nav.up", "Navigation", "Up one level", "Alt+Up", delegate { ActivePane.GoUp(); });
            Keymap.Register("nav.refresh", "Navigation", "Refresh", "Ctrl+R", delegate { ActivePane.Refresh(); sidebar.Rebuild(); });
            Keymap.Register("nav.home", "Navigation", "Go to This PC", "Alt+Home", delegate { ActivePane.Navigate(PathUtil.ThisPC, true); });
            Keymap.Register("nav.path", "Navigation", "Edit path", "Ctrl+L", delegate { ActivePane.BeginEdit(); });
            Keymap.Register("nav.filter", "Navigation", "Focus filter / search", "Ctrl+F", delegate { filterBox.Focus(); filterBox.SelectAll(); });

            Keymap.Register("view.sidebar", "View", "Toggle sidebar", "Ctrl+B", delegate { S.Set("ui.sidebar", !S.B("ui.sidebar", true)); ApplyPanels(); });
            Keymap.Register("view.inspector", "View", "Toggle inspector", "Ctrl+I", delegate { S.Set("ui.inspector", !S.B("ui.inspector", true)); ApplyPanels(); });
            Keymap.Register("view.terminal", "View", "Toggle mini terminal", "Ctrl+`", delegate { ShowTerminal(!TerminalVisible); });
            Keymap.Register("view.queue", "View", "Toggle transfer queue", "Ctrl+Q", delegate { ShowQueue(!QueueVisible); });
            Keymap.Register("view.flat", "View", "Flatten folder", "Ctrl+Shift+F", delegate { FilePane p = ActivePane; p.Flat = !p.Flat; if (p.Miller) p.SetMiller(false); else p.Navigate(p.Path, false); SyncCommandBar(); });
            Keymap.Register("view.miller", "View", "Miller columns / details", "Ctrl+M", delegate { FilePane p = ActivePane; if (!p.Miller) p.Flat = false; p.SetMiller(!p.Miller); SyncCommandBar(); });
            Keymap.Register("view.grid", "View", "Thumbnail grid / details", "Ctrl+G", delegate { FilePane p = ActivePane; p.SetGrid(!p.Thumbs); SyncCommandBar(); });
            Keymap.Register("view.single", "View", "Single pane", "Ctrl+1", delegate { SetLayout(1); });
            Keymap.Register("view.dual", "View", "Dual pane", "Ctrl+2", delegate { SetLayout(2); });
            Keymap.Register("view.quad", "View", "Quad pane", "Ctrl+4", delegate { SetLayout(4); });
            Keymap.Register("view.hidden", "View", "Show hidden files", "Ctrl+H", delegate { S.Set("view.showHidden", !S.ShowHidden); Toast(S.ShowHidden ? "Hidden files shown" : "Hidden files hidden"); });

            Keymap.Register("pane.switch", "Panes", "Switch pane", "Tab", SwitchPane);
            Keymap.Register("pane.swap", "Panes", "Swap panes", "Ctrl+U", SwapPanes);
            Keymap.Register("pane.copyOther", "Panes", "Copy to other pane", "F5", delegate { ToOtherPane(false); });
            Keymap.Register("pane.moveOther", "Panes", "Move to other pane", "F6", delegate { ToOtherPane(true); });

            Keymap.Register("file.copy", "Files", "Copy", "Ctrl+C", delegate { ClipboardSet(false); });
            Keymap.Register("file.cut", "Files", "Cut", "Ctrl+X", delegate { ClipboardSet(true); });
            Keymap.Register("file.paste", "Files", "Paste", "Ctrl+V", Paste);
            Keymap.Register("file.rename", "Files", "Rename", "F2", RenameSelection);
            Keymap.Register("file.delete", "Files", "Delete", "Delete", delegate { DeleteSelection(false); });
            Keymap.Register("file.deletePermanent", "Files", "Delete permanently", "Shift+Delete", delegate { DeleteSelection(true); });
            Keymap.Register("file.newFolder", "Files", "New folder", "Ctrl+Shift+N", NewFolder);
            Keymap.Register("file.selectPattern", "Files", "Select by pattern (Num +)", "", delegate { ActivePane.SelectPattern(true); });
            Keymap.Register("file.deselectPattern", "Files", "Deselect by pattern (Num -)", "", delegate { ActivePane.SelectPattern(false); });
            Keymap.Register("search.save", "Files", "Save the current search to the sidebar", "", SaveCurrentSearch);
            Keymap.Register("edit.undo", "Files", "Undo the last rename, move or delete to Recycle Bin", "Ctrl+Z", delegate
            {
                Toast(Undo.Run());
                ForEachPane(delegate(FilePane up) { up.Refresh(); });
            });
            Keymap.Register("file.shred", "Files", "Secure wipe (overwrite and destroy)", "", SecureWipe);
            Keymap.Register("file.pasteLink", "Files", "Paste as symbolic link / junction", "", delegate { PasteAsLink(ActivePane.CurrentDir); });
            Keymap.Register("app.userCommands", "Custom", "Edit custom commands", "", EditUserCommands);
            RegisterUserCommands(false);
            Keymap.Register("file.quickLook", "Files", "Quick Look (large preview)", "", delegate { QuickLookWindow.Toggle(this, ActivePane); });
            Keymap.Register("file.star", "Files", "Mark with star / remove star", "", delegate { List<string> sp = ActivePane.SelectedPaths; if (sp.Count == 0) Toast("Select something to star first"); else Tags.ToggleStar(sp); });
            Keymap.Register("app.guide", "App", "Guide: what everything does", "F1", delegate { OpenSettings("Guide"); });
            Keymap.Register("app.perf", "Tools", "Performance report (measures for 3 seconds, saves perf.log)", "", delegate { PerfReport(false); });
            Keymap.Register("vault.create", "Tools", "Create a vault (encrypted drive file)", "", CreateVault);
            Keymap.Register("app.palette", "View", "Command palette", "Ctrl+K", delegate { Palette.Show(this); });
            Keymap.Register("app.palette2", "View", "Command palette (second shortcut)", "Ctrl+P", delegate { Palette.Show(this); });
            Keymap.Register("pane.link", "Panes", "Link panes (lock-step browsing) on / off", "Ctrl+Alt+L", delegate
            {
                bool on = !S.B("panes.linked", false); S.Set("panes.linked", on);
                Toast(on ? "Linked panes ON: opening a subfolder in one pane opens the same-named one in the other" : "Linked panes off");
            });
            Keymap.Register("view.folderSizes", "View", "Show folder sizes on / off", "", delegate { S.Set("perf.folderSizes", !S.B("perf.folderSizes", false)); });
            Keymap.Register("file.newFolderSel", "Files", "New folder with selection", "Ctrl+Alt+N", NewFolderWithSelection);
            Keymap.Register("file.copyPath", "Files", "Copy path", "Ctrl+Shift+C", CopyPath);
            Keymap.Register("file.copyName", "Files", "Copy name", "Ctrl+Alt+C", delegate
            {
                List<FileItem> sel = ActivePane.SelectedItems; if (sel.Count == 0) return;
                try { Clipboard.SetText(string.Join(Environment.NewLine, sel.Select(delegate(FileItem f) { return f.Name; }).ToArray())); Toast(sel.Count == 1 ? "Name copied" : sel.Count + " names copied"); } catch { }
            });
            Keymap.Register("file.invert", "Files", "Invert selection", "Ctrl+Shift+I", delegate { ActivePane.InvertSelection(); });
            Keymap.Register("file.copyTo", "Files", "Copy to folder\u2026", "Ctrl+Shift+F5", delegate { SendToChosen(false); });
            Keymap.Register("file.moveTo", "Files", "Move to folder\u2026", "Ctrl+Shift+F6", delegate { SendToChosen(true); });
            Keymap.Register("file.properties", "Files", "Properties", "Alt+Enter", Properties);

            Keymap.Register("tool.rename", "Tools", "Bulk rename", "Ctrl+Shift+R", delegate { List<FileItem> sel = ActivePane.SelectedItems; if (sel.Count == 0) sel = ActivePane.VisibleItems.Where(delegate(FileItem f) { return !f.IsDrive; }).Take(5000).ToList(); if (sel.Count == 0) { Toast("Nothing to rename here"); return; } Tools.BulkRename(this, sel); });
            Keymap.Register("tool.sync", "Tools", "Folder sync / diff", "Ctrl+Shift+Y", delegate { string a = ActivePane.CurrentDir, b = Current.Layout > 1 ? OtherPane().CurrentDir : ""; Tools.SyncDiff(this, PathUtil.IsVirtual(a) ? "" : a, PathUtil.IsVirtual(b) ? "" : b); });
            Keymap.Register("tool.duplicates", "Tools", "Find duplicates", "Ctrl+Shift+U", delegate { string d = ActivePane.CurrentDir; if (PathUtil.IsVirtual(d)) { Toast("Open a real folder first"); return; } Tools.Duplicates(this, d); });
            Keymap.Register("tool.convert", "Tools", "Convert images, video or audio", "Ctrl+Shift+K", delegate { Tools.ConvertFiles(this, ActivePane.SelectedItems.Where(delegate(FileItem f) { return !f.IsDir; }).ToList()); });
            Keymap.Register("tool.checksum", "Tools", "Checksums (MD5 / SHA-256)", "Ctrl+Shift+H", delegate { Tools.Checksums(this, ActivePane.SelectedItems.Where(delegate(FileItem f) { return !f.IsDir; }).ToList()); });
            Keymap.Register("life.recent", "Tools", "Recent actions and restore (undo, overwritten files)", "", delegate { Lifesavers.RecentActions(this); });
            Keymap.Register("life.bigold", "Tools", "Find big and old files", "", delegate { string d = RealDir(); if (d != null) Lifesavers.BigOld(this, d); });
            Keymap.Register("life.assets", "Tools", "Check this folder for asset problems (Unity .meta, names, huge textures)", "", delegate { string d = RealDir(); if (d != null) Lifesavers.AssetCheck(this, d); });
            Keymap.Register("life.snapshots", "Tools", "Folder snapshots (save and compare)", "", delegate { string d = RealDir(); if (d != null) Lifesavers.Snapshots(this, d); });
            Keymap.Register("life.compare", "Tools", "Compare two files", "", delegate { CompareSelected(); });
            Keymap.Register("life.imageTools", "Tools", "Image tools: resize, trim, slice", "", delegate { Lifesavers.ImageTools(this, ActivePane.SelectedItems.Where(delegate(FileItem f) { return !f.IsDir; }).Select(delegate(FileItem f) { return f.FullPath; }).ToList()); });
            Keymap.Register("life.scrub", "Tools", "Clean metadata (privacy): remove GPS, AI prompts, author and more", "", delegate { ScrubUi.Show(this, ActivePane.SelectedItems.Where(delegate(FileItem f) { return f.IsDir || Scrub.KindOf(f.FullPath) != null; }).Select(delegate(FileItem f) { return f.FullPath; }).ToList()); });
            Keymap.Register("audio.balance", "Tools", "Balance audio now with the saved profile, no window", "", delegate { List<string> v = ActivePane.SelectedItems.Where(delegate(FileItem f) { return AudioBalanceUi.Wanted(f); }).Select(delegate(FileItem f) { return f.FullPath; }).ToList(); if (v.Count == 0) Toast("Select audio files or a folder first"); else AudioBalanceUi.Quick(this, v); });
            Keymap.Register("audio.setup", "Tools", "Audio Balance window: see types and loudness, choose the profile, export", "", delegate { List<string> v = ActivePane.SelectedItems.Where(delegate(FileItem f) { return AudioBalanceUi.Wanted(f); }).Select(delegate(FileItem f) { return f.FullPath; }).ToList(); if (v.Count == 0) Toast("Select audio files or a folder first"); else AudioBalanceUi.Open(this, v); });
            Keymap.Register("video.join", "Tools", "Join 2-4 selected videos into one", "", delegate { List<string> v = ActivePane.SelectedItems.Where(delegate(FileItem f) { return VideoTools.IsVideo(f); }).Select(delegate(FileItem f) { return f.FullPath; }).ToList(); if (v.Count < 2) Toast("Select 2 to 4 videos first"); else VideoTools.Join(this, v); });
            Keymap.Register("video.reverse", "Tools", "Reverse the selected video", "", delegate { List<string> v = ActivePane.SelectedItems.Where(delegate(FileItem f) { return VideoTools.IsVideo(f); }).Select(delegate(FileItem f) { return f.FullPath; }).ToList(); if (v.Count != 1) Toast("Select one video first"); else VideoTools.Reverse(this, v[0]); });
            Keymap.Register("life.optimize", "Tools", "Optimize: make images and videos smaller", "", delegate { Lifesavers.Optimize(this, ActivePane.SelectedItems.Where(delegate(FileItem f) { return Lifesavers.CanOptimize(f); }).Select(delegate(FileItem f) { return f.FullPath; }).ToList()); });
            Keymap.Register("life.share", "Tools", "Share this folder with a phone (same Wi-Fi)", "", delegate { string d = RealDir(); if (d != null) ShareServer.ShowDialog(this, d); });
            Keymap.Register("life.backup", "Tools", "Back up now (set up in Settings)", "", delegate { AutoBackup.BackupNow(this); });
            Keymap.Register("tool.terminalHere", "Tools", "Open terminal here", "Ctrl+Shift+T", delegate { Shell.TerminalHere(ActivePane.CurrentDir); });

            Keymap.Register("app.settings", "App", "Settings", "Ctrl+,", delegate { OpenSettings(null); });
            Keymap.Register("app.exit", "App", "Exit completely", "Ctrl+Shift+Q", delegate { App.ExitCompletely(); });
        }

        public void Do(string id)
        {
            Cmd c = Keymap.Get(id);
            if (c == null || ActivePane == null) return;
            try { c.Run(); }
            catch (Exception ex) { Log.Error("cmd " + id, ex); Toast(ex.Message); }
        }

        void OnPreviewKey(object sender, KeyEventArgs e)
        {
            string g = Keymap.GestureOf(e);
            if (g.Length == 0) return;
            Cmd c = Keymap.Find(g);
            if (c == null || ActivePane == null) return;
            IInputElement fe = Keyboard.FocusedElement;
            bool inText = fe is TextBoxBase;
            ModifierKeys m = Keyboard.Modifiers;
            if (inText)
            {
                // leave normal editing keys to the text box
                if ((m & (ModifierKeys.Control | ModifierKeys.Alt)) == 0) return;
                Key k = Keymap.RealKey(e);
                if ((m & ModifierKeys.Alt) == 0 && (k == Key.C || k == Key.X || k == Key.V || k == Key.A || k == Key.Z || k == Key.Y || k == Key.Left || k == Key.Right
                    || k == Key.Back || k == Key.Delete || k == Key.Home || k == Key.End)) return;
            }
            if (fe is MenuItem) return;
            if (Current != null && !inText && ((Current.Web != null && (!Current.FolderOn || !(fe is DependencyObject) || Current.Web.Root.IsAncestorOf((DependencyObject)fe))) || (Current.SideOn && Current.Side != null && fe is DependencyObject && Current.Side.Root.IsAncestorOf((DependencyObject)fe))))
            {
                // a web page has the focus: copy, paste, select all, find and friends belong to the page, not to the file panes
                Key wk = Keymap.RealKey(e);
                if ((m & ModifierKeys.Alt) == 0 && (wk == Key.C || wk == Key.X || wk == Key.V || wk == Key.A || wk == Key.Z || wk == Key.Y || wk == Key.F || wk == Key.P
                    || wk == Key.R || wk == Key.S || wk == Key.Left || wk == Key.Right || wk == Key.Up || wk == Key.Down || wk == Key.Back || wk == Key.Delete
                    || wk == Key.Home || wk == Key.End || wk == Key.F5 || wk == Key.Enter || wk == Key.Space || wk == Key.F2 || wk == Key.PageUp || wk == Key.PageDown)) return;
            }
            if (c.Id == "pane.switch" && (Current.Layout < 2 || (m != ModifierKeys.None))) return;
            e.Handled = true;
            Do(c.Id);
        }

        public void OpenSettings(string category)
        {
            SettingsWindow w = new SettingsWindow(this, category);
            if (IsVisible) w.Owner = this;
            w.ShowDialog();
            RenderTabs();
        }

        void CycleTab(int d)
        {
            if (Tabs.Count < 2) return;
            int i = (Tabs.IndexOf(Current) + d + Tabs.Count) % Tabs.Count;
            SelectTab(Tabs[i]);
        }

        void SaveWorkspacePrompt()
        {
            string n = Ui.Prompt(this, "Save workspace", "Workspace name (e.g. Game Dev, Media Archive, Downloads Cleanup)", "");
            if (string.IsNullOrWhiteSpace(n)) return;
            SaveWorkspace(n.Trim());
        }

        // ---------------------------------------------------------------- panes
        FilePane OtherPane()
        {
            if (Current.Layout < 2) return null;
            return Current.Panes[(Current.ActiveIndex + 1) % Current.Layout];
        }
        void SwitchPane()
        {
            FilePane o = OtherPane(); if (o == null) return;
            Current.ActiveIndex = Current.Panes.IndexOf(o);
            activeMarked = null; MarkActive(); o.FocusList();
        }
        void SwapPanes()
        {
            FilePane o = OtherPane(); if (o == null) { Toast("Swap needs dual or quad layout (Ctrl+2)"); return; }
            FilePane a = ActivePane; string pa = a.Path, po = o.Path;
            a.Navigate(po, true); o.Navigate(pa, true);
        }
        void ToOtherPane(bool move)
        {
            FilePane o = OtherPane();
            if (o == null) { Toast((move ? "F6 move" : "F5 copy") + " needs dual or quad layout (Ctrl+2)"); return; }
            List<string> sel = ActivePane.SelectedPaths; string dest = o.CurrentDir;
            if (sel.Count == 0) { Toast("Select something first"); return; }
            if (PathUtil.IsVirtual(dest)) { Toast("The other pane is not a real folder"); return; }
            Transfers.Copy(sel, dest, move);
            ShowTransferUi();
        }

        // ---------------------------------------------------------------- clipboard / file ops
        void ClipboardSet(bool cut)
        {
            List<string> sel = ActivePane.SelectedPaths;
            if (sel.Count == 0) return;
            Shell.SetClipboardFiles(sel, cut);
            Toast(sel.Count + (sel.Count == 1 ? " item " : " items ") + (cut ? "cut" : "copied") + " \u2014 now Paste where it should go");
            UpdateQuickBar();
        }

        void Paste() { PasteInto(ActivePane.CurrentDir); }
        void PasteInto(string dest)
        {
            if (PathUtil.IsVirtual(dest)) { Toast("Cannot paste here"); return; }
            bool cut; List<string> files = Shell.GetClipboardFiles(out cut);
            if (files.Count == 0) { if (!PasteContentAsFile(dest)) Toast("Clipboard has nothing to paste"); return; }
            string rule = null;
            if (S.Conflict == "Ask")
            {
                // tell what is about to collide before anything is copied
                int clash = 0, newerHere = 0, newerThere = 0, same = 0, merges = 0;
                foreach (string f in files)
                {
                    string src = f.TrimEnd('\\'), target = System.IO.Path.Combine(dest, System.IO.Path.GetFileName(src));
                    if (string.Equals(System.IO.Path.GetDirectoryName(src), dest.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                    if (Directory.Exists(src) && Directory.Exists(target)) { clash++; merges++; }
                    else if (File.Exists(src) && File.Exists(target))
                    {
                        clash++; DateTime a = File.GetLastWriteTimeUtc(src), b = File.GetLastWriteTimeUtc(target);
                        if (a > b) newerHere++; else if (a < b) newerThere++; else same++;
                    }
                }
                if (clash > 0)
                {
                    string detail = (newerHere > 0 ? "\n\u2022 " + newerHere + " you are pasting are newer" : "") + (newerThere > 0 ? "\n\u2022 " + newerThere + " already here are newer" : "") + (same > 0 ? "\n\u2022 " + same + " have the same date" : "") + (merges > 0 ? "\n\u2022 " + merges + " folder(s) with the same name will be merged" : "");
                    string r = Ui.Choose(this, "Items already exist", clash + " of " + files.Count + " item(s) already exist in this folder:" + detail + "\n\nWhat should happen to the ones that exist?", "Ask me for each", "Keep both", "Replace only if newer", "Skip existing", "Replace all", "Cancel");
                    if (r == null || r == "Cancel") return;
                    rule = r == "Keep both" ? "Auto-rename" : r == "Replace only if newer" ? "Overwrite if newer" : r == "Skip existing" ? "Skip" : r == "Replace all" ? "Overwrite" : null;
                }
            }
            if (rule != null) Transfers.Copy(files, dest, cut, rule); else Transfers.Copy(files, dest, cut);
            if (cut) { try { Clipboard.Clear(); } catch { } }
            UpdateQuickBar();
            ShowTransferUi();
        }

        /// <summary>
        /// Clipboard holds a picture (e.g. "Copy image" in a browser) or plain text instead of files:
        /// save it into the folder as a new .png / .txt file.
        /// </summary>
        bool PasteContentAsFile(string dest)
        {
            try
            {
                IDataObject data = Clipboard.GetDataObject();
                if (data == null) return false;
                byte[] png = null;
                if (data.GetDataPresent("PNG"))                                   // browsers put the original PNG here (keeps transparency)
                {
                    MemoryStream ms = data.GetData("PNG") as MemoryStream;
                    if (ms != null && ms.Length > 0) png = ms.ToArray();
                }
                bool hasImage = png != null || Clipboard.ContainsImage();
                string text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
                bool hasText = text.Trim().Length > 0;
                if (!hasImage && !hasText) return false;
                if (hasImage && hasText)
                {
                    string pick = Ui.Choose(this, "Paste", "The clipboard holds both a picture and text. Paste which one as a file?", "Picture (.png)", "Text (.txt)", "Cancel");
                    if (pick == null || pick == "Cancel") return true;
                    if (pick.StartsWith("Text")) hasImage = false; else hasText = false;
                }
                string stamp = DateTime.Now.ToString("yyyy-MM-dd HHmmss");
                string path;
                if (hasImage)
                {
                    if (png == null)
                    {
                        System.Windows.Media.Imaging.BitmapSource bs = Clipboard.GetImage();
                        if (bs == null) return false;
                        System.Windows.Media.Imaging.PngBitmapEncoder enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bs));
                        using (MemoryStream ms = new MemoryStream()) { enc.Save(ms); png = ms.ToArray(); }
                    }
                    path = PathUtil.Unique(PathUtil.Combine(dest, "Pasted image " + stamp + ".png"));
                    File.WriteAllBytes(path, png);
                }
                else
                {
                    path = PathUtil.Unique(PathUtil.Combine(dest, "Pasted text " + stamp + ".txt"));
                    File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), new System.Text.UTF8Encoding(true));
                }
                ActivePane.SelectNames(new string[] { System.IO.Path.GetFileName(path) });
                ActivePane.Refresh();
                Toast("Pasted as " + System.IO.Path.GetFileName(path));
                return true;
            }
            catch (Exception ex) { Log.Error("paste", ex); Toast("Could not paste: " + ex.Message); return true; }
        }

        void RenameSelection()
        {
            List<FileItem> sel = ActivePane.SelectedItems.Where(delegate(FileItem f) { return !f.IsDrive; }).ToList();
            if (sel.Count == 0) return;
            if (sel.Count > 1) { Tools.BulkRename(this, sel); return; }
            FileItem it = sel[0];
            string n = Ui.Prompt(this, "Rename", "New name", it.Name);
            if (n == null || n.Trim().Length == 0 || n == it.Name) return;
            n = n.Trim();
            if (n.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) { Toast("That name contains characters Windows does not allow"); return; }
            try
            {
                string target = PathUtil.Combine(System.IO.Path.GetDirectoryName(it.FullPath), n);
                if (it.IsDir) Directory.Move(it.FullPath, target); else File.Move(it.FullPath, target);
                Tags.Moved(it.FullPath, target);
                ActivePane.SelectNames(new string[] { n });
                ActivePane.Refresh();
            }
            catch (Exception ex) { Toast("Rename failed: " + ex.Message); }
        }

        void DeleteSelection(bool permanent)
        {
            FilePane pane = ActivePane;
            List<FileItem> sel = pane.SelectedItems.Where(delegate(FileItem f) { return !f.IsDrive; }).ToList();
            if (sel.Count == 0) return;
            if (pane.Path.StartsWith(PathUtil.TagPrefix))
            {
                // inside a smart folder "delete" only removes the tag
                Tags.Toggle(sel.Select(delegate(FileItem f) { return f.FullPath; }), pane.Path.Substring(PathUtil.TagPrefix.Length));
                pane.Refresh(); return;
            }
            bool recycle = !permanent && S.B("ops.recycle", true);
            string what = sel.Count == 1 ? "“" + sel[0].Name + "”" : sel.Count.ToString("N0") + " items";
            if (recycle && S.B("ops.confirmDelete", true))
            {
                // one question with every way to delete, so nothing has to be remembered
                string pick = Ui.Choose(this, "Delete", "What should happen to " + what + "?\n\n\u2022 Recycle Bin: can be restored (Ctrl+Z, or from the Bin).\n\u2022 Delete permanently: gone, though recovery tools might still find it.\n\u2022 Secure wipe: overwritten first, so it cannot be recovered.", "Move to Recycle Bin", "Secure wipe", "Delete permanently", "Cancel");
                if (pick == null || pick == "Cancel") return;
                if (pick == "Secure wipe") { SecureWipe(); return; }
                if (pick == "Delete permanently") recycle = false;
            }
            else if (!recycle)
            {
                if (!Ui.Confirm(this, "Delete permanently", "Permanently delete " + what + "?\n\nThis cannot be undone.", "Delete permanently")) return;
            }
            string[] paths = sel.Select(delegate(FileItem f) { return f.FullPath; }).ToArray();
            Task.Factory.StartNew(delegate
            {
                int errors = 0;
                foreach (string lp in paths) Log.Op(recycle ? "RECYCLE" : "DELETE", lp, null);
                if (recycle) { if (!Native.Recycle(paths)) errors++; }
                else
                {
                    foreach (string p in paths)
                    {
                        try { if (Directory.Exists(p)) Directory.Delete(p, true); else { File.SetAttributes(p, FileAttributes.Normal); File.Delete(p); } }
                        catch { errors++; }
                    }
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (errors > 0) Toast(recycle ? "Some items could not be recycled" : errors + " item(s) could not be deleted");
                    pane.Refresh();
                }));
            });
        }

        void NewFolder()
        {
            string dir = ActivePane.CurrentDir;
            if (PathUtil.IsVirtual(dir)) { Toast("Cannot create a folder here"); return; }
            string n = Ui.Prompt(this, "New folder", "Folder name", "New folder");
            if (string.IsNullOrWhiteSpace(n)) return;
            try
            {
                Directory.CreateDirectory(PathUtil.Combine(dir, n.Trim()));
                ActivePane.SelectNames(new string[] { n.Trim() }); ActivePane.Refresh();
            }
            catch (Exception ex) { Toast("Could not create folder: " + ex.Message); }
        }

        /// <summary>Like Finder: puts the selected items into a brand-new folder next to them.</summary>
        void NewFolderWithSelection()
        {
            FilePane pane = ActivePane; if (pane == null) return;
            List<FileItem> sel = pane.SelectedItems.Where(delegate(FileItem f) { return !f.IsDrive; }).ToList();
            if (sel.Count == 0) { Toast("Select the files to put into a new folder first"); return; }
            string dir = null;
            try { dir = System.IO.Path.GetDirectoryName(sel[0].FullPath.TrimEnd('\\')); } catch { }
            if (string.IsNullOrEmpty(dir)) { Toast("Cannot create a folder here"); return; }
            foreach (FileItem f in sel)
            {
                string d = null;
                try { d = System.IO.Path.GetDirectoryName(f.FullPath.TrimEnd('\\')); } catch { }
                if (!string.Equals(d, dir, StringComparison.OrdinalIgnoreCase)) { Toast("The selected items are in different folders. Select items from one folder."); return; }
            }
            string n = Ui.Prompt(this, "New folder with selection  (" + sel.Count.ToString("N0") + (sel.Count == 1 ? " item)" : " items)"), "Folder name", "New folder with items");
            if (string.IsNullOrWhiteSpace(n)) return;
            string target = PathUtil.Unique(PathUtil.Combine(dir, n.Trim()));
            try { Directory.CreateDirectory(target); }
            catch (Exception ex) { Toast("Could not create folder: " + ex.Message); return; }
            int ok = 0, fail = 0;
            foreach (FileItem f in sel)
            {
                string to = PathUtil.Combine(target, f.Name);
                try
                {
                    if (f.IsDir) Directory.Move(f.FullPath, to); else File.Move(f.FullPath, to);
                    Tags.Moved(f.FullPath, to);
                    Log.Op("MOVE", f.FullPath, to);
                    ok++;
                }
                catch (Exception ex) { fail++; Log.Error("newFolderSel", ex); }
            }
            string name = System.IO.Path.GetFileName(target);
            pane.SelectNames(new string[] { name }); pane.Refresh();
            Toast(ok.ToString("N0") + (ok == 1 ? " item" : " items") + " moved into \u201C" + name + "\u201D" + (fail > 0 ? ", " + fail + " could not be moved" : ""));
        }

        // ------------------------------------------------------------------ linked panes (lock-step browsing)
        readonly Dictionary<FilePane, string> linkLast = new Dictionary<FilePane, string>();
        bool linking;
        ToggleButton linkBtn;   // "Link" switch in the command bar
        /// <summary>When panes are linked, going into a subfolder (or back up) in the active pane does the same in the other panes.</summary>
        void LinkedNav(FilePane x)
        {
            string old; linkLast.TryGetValue(x, out old);
            string now = x.Path; linkLast[x] = now;
            if (linking || old == null || now == null || !S.B("panes.linked", false) || Current == null || Current.Layout < 2 || x != ActivePane || x.Tab != Current) return;
            if (PathUtil.IsVirtual(old) || PathUtil.IsVirtual(now)) return;
            string o = old.TrimEnd('\\'), n = now.TrimEnd('\\');
            linking = true;
            try
            {
                foreach (FilePane p in Current.Panes.Take(Current.Layout).ToList())
                {
                    if (p == x || p.Path == null || PathUtil.IsVirtual(p.Path)) continue;
                    string target = null;
                    if (n.StartsWith(o + "\\", StringComparison.OrdinalIgnoreCase)) target = PathUtil.Combine(p.Path, n.Substring(o.Length + 1));   // went down
                    else if (o.StartsWith(n + "\\", StringComparison.OrdinalIgnoreCase))                                                          // went up
                    {
                        int levels = o.Substring(n.Length + 1).Split('\\').Length;
                        string t = p.Path;
                        for (int i = 0; i < levels && t != null; i++) t = PathUtil.Parent(t);
                        target = t;
                    }
                    if (target == null || PathUtil.IsVirtual(target)) continue;
                    if (Directory.Exists(target)) p.Navigate(target, true);
                    else Toast("Linked panes: there is no \u201C" + PathUtil.NameOf(target) + "\u201D folder on the other side");
                }
            }
            catch (Exception ex) { Log.Error("linked-nav", ex); }
            finally { linking = false; }
        }

        // ------------------------------------------------------------------ saved searches (sidebar)
        // one line per search in the "searches" setting: name, folder, deep (1 = include subfolders), regex, text, chips
        public List<string[]> SavedSearches()
        {
            List<string[]> res = new List<string[]>();
            foreach (string line in S.Get("searches", "").Split('\n'))
            {
                string[] a = line.Split('\t');
                if (a.Length >= 6 && a[0].Length > 0) res.Add(a);
            }
            return res;
        }
        void WriteSearches(List<string[]> list)
        {
            S.Set("searches", string.Join("\n", list.Select(delegate(string[] a) { return string.Join("\t", a); }).ToArray()));
            sidebar.Rebuild();
        }
        public void SaveCurrentSearch()
        {
            FilePane p = ActivePane;
            if (p == null || PathUtil.IsVirtual(p.Path)) { Toast("Open a folder first, then search or filter, then save it"); return; }
            if (p.Filter.Text.Trim().Length == 0 && p.Filter.Chips.Count == 0) { Toast("Type a search or add a filter first, then save it"); return; }
            string def = (p.Filter.Text + " " + string.Join(" ", p.Filter.Chips.ToArray())).Trim();
            string n = Ui.Prompt(this, "Save search", "Name for this search", def);
            if (string.IsNullOrWhiteSpace(n)) return;
            n = n.Trim().Replace("\t", " ").Replace("\n", " ");
            List<string[]> list = SavedSearches();
            list.RemoveAll(delegate(string[] a) { return string.Equals(a[0], n, StringComparison.OrdinalIgnoreCase); });
            list.Add(new string[] { n, p.Path, p.SearchMode ? "1" : "0", p.Filter.UseRegex ? "1" : "0", p.Filter.Text.Replace("\t", " ").Replace("\n", " "), string.Join("\u001F", p.Filter.Chips.ToArray()) });
            WriteSearches(list);
            Toast("Saved search \u201C" + n + "\u201D is in the sidebar");
        }
        public void RunSavedSearch(string[] a)
        {
            FilePane p = ActivePane; if (p == null || a == null || a.Length < 6) return;
            if (!Directory.Exists(a[1])) { Toast("Folder is not available: " + a[1]); return; }
            if (p.Miller) p.SetMiller(false);
            if (!string.Equals(p.Path.TrimEnd('\\'), a[1].TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) p.Navigate(a[1], true);
            FilterSpec f = new FilterSpec(); f.Text = a[4]; f.UseRegex = a[3] == "1";
            foreach (string chip in a[5].Split('\u001F')) if (chip.Length > 0) f.Chips.Add(chip);
            bool deep = a[2] == "1";
            p.Filter = f; p.SearchMode = deep; p.Flat = deep;
            p.Navigate(p.Path, false);
            SyncCommandBar();
        }
        public void DeleteSavedSearch(string name)
        {
            List<string[]> list = SavedSearches();
            list.RemoveAll(delegate(string[] a) { return a[0] == name; });
            WriteSearches(list);
        }

        // ------------------------------------------------------------------ secure wipe
        void SecureWipe()
        {
            FilePane pane = ActivePane; if (pane == null) return;
            List<string> paths = pane.SelectedItems.Where(delegate(FileItem f) { return !f.IsDrive; }).Select(delegate(FileItem f) { return f.FullPath; }).ToList();
            if (paths.Count == 0) { Toast("Select the files to wipe first"); return; }
            int passes = Math.Max(1, S.I("ops.shredPasses", 3));
            string what = paths.Count == 1 ? "\u201C" + PathUtil.NameOf(paths[0]) + "\u201D" : paths.Count.ToString("N0") + " items";
            if (!Ui.Confirm(this, "Secure wipe", "Overwrite " + what + " " + passes + (passes == 1 ? " time" : " times") + " and destroy " + (paths.Count == 1 ? "it" : "them") + "?\n\nThis skips the Recycle Bin and cannot be undone. Folders are wiped with everything inside them.\n\nOn an SSD the drive itself can keep old copies of data, so a wipe is not a full guarantee there.", "Wipe")) return;
            try { inspector.ReleaseMedia(); } catch { }
            Toast("Wiping\u2026");
            Shredder.Run(this, paths, passes);
        }

        // ------------------------------------------------------------------ symbolic links and junctions
        public void OfferLinks(IEnumerable<string> files, string target)
        {
            List<string> list = files.ToList();
            if (list.Count == 0 || PathUtil.IsVirtual(target)) return;
            string pick = Ui.Choose(this, "Create link", "Create a link to " + (list.Count == 1 ? "\u201C" + PathUtil.NameOf(list[0]) + "\u201D" : list.Count + " items") + " in\n" + target + " ?\n\nThe original stays where it is; the link makes it appear here as well.\n\u2022 Junction: folders only, works without special rights. Best for moving heavy folders to another drive.\n\u2022 Symbolic link: files and folders, needs Windows Developer Mode or administrator.", "Junction", "Symbolic link", "Cancel");
            if (pick == null || pick == "Cancel") return;
            Toast(Links.Create(list, target, pick == "Junction" ? "junction" : "symlink"));
            ForEachPane(delegate(FilePane lp) { lp.Refresh(); });
        }
        void PasteAsLink(string dir)
        {
            if (PathUtil.IsVirtual(dir)) { Toast("Open a real folder first"); return; }
            bool cut; List<string> files = Shell.GetClipboardFiles(out cut);
            if (files == null || files.Count == 0) { Toast("Copy the file or folder first (Ctrl+C), then use Paste as link"); return; }
            OfferLinks(files, dir);
        }

        // ------------------------------------------------------------------ custom user commands
        // one per line in the "usercmds" setting:   Name | program and arguments
        // placeholders: {selected_files} {selected_file} {current_dir}   (HyperPane adds the quotes)
        public List<string[]> UserCommands()
        {
            List<string[]> res = new List<string[]>();
            foreach (string line0 in S.Get("usercmds", "").Split('\n'))
            {
                string line = line0.Trim(); int bar = line.IndexOf('|');
                if (line.StartsWith("#") || bar <= 0) continue;
                string name = line.Substring(0, bar).Trim(), cmd = line.Substring(bar + 1).Trim();
                if (name.Length > 0 && cmd.Length > 0) res.Add(new string[] { name, cmd });
            }
            return res;
        }
        void RegisterUserCommands(bool reload)
        {
            Keymap.All.RemoveAll(delegate(Cmd c) { return c.Id.StartsWith("user."); });
            foreach (string[] uc0 in UserCommands())
            {
                string[] uc = uc0;
                Keymap.Register("user." + uc[0], "Custom", uc[0], "", delegate { RunUserCommand(uc); });
            }
            if (reload) Keymap.Load();   // puts back the hotkeys assigned to them
        }
        void RunUserCommand(string[] uc)
        {
            FilePane p = ActivePane; if (p == null) return;
            List<string> sel = p.SelectedPaths; string dir = p.CurrentDir;
            string cmd = uc[1];
            if ((cmd.Contains("{selected_files}") || cmd.Contains("{selected_file}")) && sel.Count == 0) { Toast("Select a file first for \u201C" + uc[0] + "\u201D"); return; }
            string all = string.Join(" ", sel.Select(delegate(string q) { return "\"" + q + "\""; }).ToArray());
            cmd = cmd.Replace("{selected_files}", all).Replace("{selected_file}", sel.Count > 0 ? "\"" + sel[0] + "\"" : "").Replace("{current_dir}", "\"" + dir.TrimEnd('\\') + "\"").Trim();
            string exe, args;
            if (cmd.StartsWith("\""))
            {
                int end = cmd.IndexOf('"', 1);
                if (end < 0) { Toast("Custom command \u201C" + uc[0] + "\u201D has an unclosed quote"); return; }
                exe = cmd.Substring(1, end - 1); args = cmd.Substring(end + 1).Trim();
            }
            else { int sp = cmd.IndexOf(' '); exe = sp < 0 ? cmd : cmd.Substring(0, sp); args = sp < 0 ? "" : cmd.Substring(sp + 1).Trim(); }
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(exe, args);
                psi.UseShellExecute = true;
                if (!PathUtil.IsVirtual(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
                System.Diagnostics.Process.Start(psi);
                Toast("Started: " + uc[0]);
            }
            catch (Exception ex) { Toast("Could not start \u201C" + uc[0] + "\u201D: " + ex.Message); }
        }
        /// <summary>A menu item that runs a registered command and shows its current shortcut next to it.</summary>
        MenuItem MenuCmd(string title, string glyph, string id)
        {
            return Ui.MI(title, glyph, Keymap.GestureFor(id), delegate { Do(id); });
        }
        // ------------------------------------------------------------------ quick bar (coloured icons above the status bar)
        Border quickBar;
        /// <summary>A strip of small icons for the things that otherwise hide behind shortcuts and right-click. One colour per group; hover for a hint.</summary>
        Border BuildQuickBar()
        {
            WrapPanel wp = new WrapPanel(); wp.Margin = new Thickness(8, 1, 8, 1);
            QuickGroup(wp, "VIEW", "#58A6FF", new string[][] {
                new string[] { "\uF0E2", "view.grid", "Thumbnail grid / details", "Switch this pane between pictures and the details table." },
                new string[] { G.Columns, "view.miller", "Columns view", "Cascading columns, one per folder level." },
                new string[] { G.List, "view.flat", "Flat view", "Show every file from all subfolders in one list." },
                new string[] { "\uE7B3", "view.hidden", "Hidden files", "Show or hide files marked Hidden." },
                new string[] { "\uE8EF", "view.folderSizes", "Folder sizes", "Work out how big each folder is and fill the Size column." },
                new string[] { G.DockLeft, "view.sidebar", "Sidebar", "Show or hide the left panel (favorites, drives, tags)." },
                new string[] { G.DockRight, "view.inspector", "Inspector", "Show or hide the right panel (preview, details, notes)." } });
            QuickGroup(wp, "PANES", "#A371F7", new string[][] {
                new string[] { G.Link, "pane.link", "Link panes", "Opening a subfolder in one pane opens the same-named one in the others." },
                new string[] { "\uE8AB", "pane.swap", "Swap panes", "Exchange the folders of the two panes." },
                new string[] { G.Copy, "pane.copyOther", "Copy to other pane", "Copy the selected items into the folder of the other pane." },
                new string[] { G.Cut, "pane.moveOther", "Move to other pane", "Move the selected items into the folder of the other pane." } });
            QuickGroup(wp, "SELECT", "#3FB950", new string[][] {
                new string[] { "\uE8B3", "file.selectPattern", "Select by pattern", "Select every name matching a pattern such as *.png" },
                new string[] { "\uE8E6", "file.deselectPattern", "Deselect by pattern", "Remove matching names from the selection." },
                new string[] { "\uE762", "file.invert", "Invert selection", "Select what is not selected, and the other way round." } });
            QuickGroup(wp, "FILE", "#E3B341", new string[][] {
                new string[] { G.Cut, "file.cut", "Cut", "Cut the selected items. Paste lights up to show the next step." },
                new string[] { G.Copy, "file.copy", "Copy", "Copy the selected items. Paste lights up to show the next step." },
                new string[] { G.Paste, "file.paste", "Paste", "Put what you cut or copied into this folder. Lit when there is something to paste." },
                new string[] { "\uE8FF", "file.quickLook", "Quick Look", "Large preview of the selected file. Same as pressing Space." },
                new string[] { G.Info, "file.properties", "Properties", "Everything about the selected item in one wide window." },
                new string[] { G.Star, "file.star", "Star", "Mark the selected items with a star, or remove it." },
                new string[] { G.NewFolder, "file.newFolderSel", "New folder with selection", "Put the selected items into a brand-new folder." },
                new string[] { G.Convert, "tool.convert", "Convert", "Change the format of the selected images, videos or audio." },
                new string[] { G.Rename, "tool.rename", "Bulk rename", "Rename many files at once by rules." },
                new string[] { G.Link, "file.pasteLink", "Paste as link", "Create a junction or symbolic link to what you copied." } });
            QuickGroup(wp, "SAFETY", "#F85149", new string[][] {
                new string[] { "\uE7A7", "edit.undo", "Undo", "Take back the last rename, move or delete to the Recycle Bin." },
                new string[] { G.Delete, "file.delete", "Delete", "Asks: Recycle Bin, secure wipe or permanent delete." },
                new string[] { "\uE75C", "file.shred", "Secure wipe", "Overwrite and destroy the selected files so they cannot be recovered." } });
            QuickGroup(wp, "TOOLS", "#39C5CF", new string[][] {
                new string[] { G.Duplicate, "tool.duplicates", "Find duplicates", "List identical files in this folder." },
                new string[] { G.Sync, "tool.sync", "Folder sync / diff", "Compare two folders and copy the differences." },
                new string[] { G.Terminal, "tool.terminalHere", "Terminal here", "Open a terminal in this folder." },
                new string[] { G.Save, "search.save", "Save this search", "Keep the current search and filters in the sidebar." },
                new string[] { "\uE943", "app.userCommands", "Custom commands", "Add your own programs and scripts to the right-click menu." },
                new string[] { G.Search, "app.palette", "Command palette", "Type to find any tab, folder or command." },
                new string[] { "\uE897", "app.guide", "Guide", "What every feature is and how to use it." } });
            Border bar = new Border(); bar.BorderThickness = new Thickness(0, 1, 0, 0); bar.Child = wp;
            bar.SetResourceReference(Border.BackgroundProperty, "Panel"); bar.SetResourceReference(Border.BorderBrushProperty, "Border");
            bar.Visibility = S.B("ui.quickBar", true) ? Visibility.Visible : Visibility.Collapsed;
            quickBar = bar;
            UpdateQuickBar();
            return bar;
        }
        // quick bar bookkeeping: the holder behind each icon (lit when its switch is on) and one panel per group
        readonly List<KeyValuePair<string, Border>> quickHolders = new List<KeyValuePair<string, Border>>();
        readonly Dictionary<string, System.Windows.Media.Brush> quickLit = new Dictionary<string, System.Windows.Media.Brush>();
        readonly Dictionary<string, StackPanel> quickGroups = new Dictionary<string, StackPanel>();

        void QuickGroup(WrapPanel wp, string caption, string colorHex, string[][] items)
        {
            System.Windows.Media.Color col = Theme.C(colorHex);
            System.Windows.Media.SolidColorBrush brush = new System.Windows.Media.SolidColorBrush(col); brush.Freeze();
            System.Windows.Media.SolidColorBrush lit = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(95, col.R, col.G, col.B)); lit.Freeze();
            StackPanel grp = new StackPanel(); grp.Orientation = Orientation.Horizontal; grp.Margin = new Thickness(0, 0, 8, 0);
            // a thin vertical line between groups instead of a word
            // every group starts with a short bar in its own colour
            {
                Border line = new Border(); line.Width = 2; line.CornerRadius = new CornerRadius(1); line.Height = 16; line.VerticalAlignment = VerticalAlignment.Center; line.Margin = new Thickness(0, 0, 9, 0);
                line.Background = brush; line.ToolTip = caption.Substring(0, 1) + caption.Substring(1).ToLowerInvariant() + " group";
                grp.Children.Add(line);
            }
            foreach (string[] it0 in items)
            {
                string[] it = it0; string id = it[1];
                string key = Keymap.GestureFor(id);
                Button b = Ui.ToolBtn(it[0], null, it[2] + "\n" + it[3] + (string.IsNullOrEmpty(key) ? "" : "\nShortcut: " + key), delegate
                {
                    Do(id);
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(UpdateQuickBar));   // show the new on / off state
                });
                b.Padding = new Thickness(6, 3, 6, 3);
                TextBlock g = b.Content as TextBlock; if (g != null) g.SetResourceReference(TextBlock.ForegroundProperty, "Text");   // plain until its switch is on
                Border holder = new Border(); holder.CornerRadius = new CornerRadius(4); holder.Margin = new Thickness(1, 0, 1, 0); holder.BorderThickness = new Thickness(0, 0, 0, 2);
                holder.BorderBrush = System.Windows.Media.Brushes.Transparent; holder.Child = b; holder.Tag = brush;
                quickHolders.Add(new KeyValuePair<string, Border>(id, holder)); quickLit[id] = lit;
                if (id == "edit.undo")
                {
                    b.ToolTip = b.ToolTip + "\nRight-click for the history of recent actions.";
                    holder.PreviewMouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { ShowUndoMenu(holder); e.Handled = true; };
                }
                grp.Children.Add(holder);
            }
            quickGroups[caption] = grp;
            grp.Visibility = S.B("ui.quickBar." + caption.ToLowerInvariant(), true) ? Visibility.Visible : Visibility.Collapsed;
            wp.Children.Add(grp);
        }

        /// <summary>True / false for icons that are switches, null for icons that just do something.</summary>
        bool clipHas;   // files are waiting on the clipboard: Paste is the expected next step
        static bool ClipHasFiles() { try { return Clipboard.ContainsFileDropList(); } catch { return false; } }
        bool? QuickState(string id)
        {
            FilePane p = ActivePane;
            switch (id)
            {
                case "file.paste": case "file.pasteLink": return clipHas;
                case "view.grid": return p != null && p.Thumbs;
                case "view.miller": return p != null && p.Miller;
                case "view.flat": return p != null && p.Flat;
                case "view.hidden": return S.B("view.showHidden", false);
                case "view.folderSizes": return S.B("perf.folderSizes", false);
                case "view.sidebar": return S.B("ui.sidebar", true);
                case "view.inspector": return S.B("ui.inspector", true);
                case "pane.link": return S.B("panes.linked", false);
            }
            return null;
        }

        /// <summary>Lights up the icons whose switch is on: coloured background and an underline in the group colour.</summary>
        public void UpdateQuickBar()
        {
            try
            {
                clipHas = ClipHasFiles();
                foreach (KeyValuePair<string, Border> kv in quickHolders)
                {
                    bool on = QuickState(kv.Key) == true;
                    kv.Value.Background = on ? quickLit[kv.Key] : System.Windows.Media.Brushes.Transparent;
                    kv.Value.BorderBrush = on ? (System.Windows.Media.Brush)kv.Value.Tag : System.Windows.Media.Brushes.Transparent;
                    Button qb = kv.Value.Child as Button; TextBlock qg = qb == null ? null : qb.Content as TextBlock;
                    if (qg != null) { if (on) qg.Foreground = (System.Windows.Media.Brush)kv.Value.Tag; else qg.SetResourceReference(TextBlock.ForegroundProperty, "Text"); }
                }
                foreach (KeyValuePair<string, StackPanel> kv in quickGroups)
                    kv.Value.Visibility = S.B("ui.quickBar." + kv.Key.ToLowerInvariant(), true) ? Visibility.Visible : Visibility.Collapsed;
                if (quickBar != null) quickBar.Visibility = S.B("ui.quickBar", true) ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (Exception ex) { Log.Error("quickbar", ex); }
        }

        // ------------------------------------------------------------------ size control in the status bar:  -  0  +
        // The number is how many steps away from the normal size you are. It drives the thumbnail size in the grid
        // and the text size (and with it the row height) in the lists.
        TextBlock zoomText;
        int ZoomOffset() { return Math.Max(-2, Math.Min(4, S.I("ui.zoom", 0))); }
        void ApplyZoom(int n)
        {
            n = Math.Max(-2, Math.Min(4, n));
            S.Set("view.thumbPx", 128 + n * 32);                      // pictures in the grid
            S.Set("ui.fontSize", Math.Max(10, Math.Min(20, 13 + n)));  // text
            S.Set("ui.zoom", n);                                       // icons and row height in the lists
            UpdateZoomText();
        }
        void UpdateZoomText()
        {
            if (zoomText == null) return;
            int n = ZoomOffset();
            zoomText.Text = n > 0 ? "+" + n : n == 0 ? "0" : "\u2212" + (-n);
        }
        FrameworkElement BuildZoom()
        {
            StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal; sp.VerticalAlignment = VerticalAlignment.Center; sp.Margin = new Thickness(0, 0, 8, 0);
            Button minus = Ui.ToolBtn(null, "\u2212", "Smaller folders, files and text", delegate { ApplyZoom(ZoomOffset() - 1); });
            Button plus = Ui.ToolBtn(null, "+", "Bigger folders, files and text", delegate { ApplyZoom(ZoomOffset() + 1); });
            minus.Padding = new Thickness(7, 1, 7, 1); plus.Padding = new Thickness(7, 1, 7, 1); minus.FontSize = 14; plus.FontSize = 14;
            zoomText = new TextBlock(); zoomText.MinWidth = 22; zoomText.TextAlignment = TextAlignment.Center; zoomText.VerticalAlignment = VerticalAlignment.Center;
            zoomText.Cursor = Cursors.Hand; zoomText.ToolTip = "Size steps away from normal. Click to go back to 0 (normal size).";
            zoomText.Background = System.Windows.Media.Brushes.Transparent;
            zoomText.MouseLeftButtonUp += delegate { ApplyZoom(0); };
            sp.Children.Add(minus); sp.Children.Add(zoomText); sp.Children.Add(plus);
            UpdateZoomText();
            return sp;
        }

        MenuItem SelectMenu()
        {
            MenuItem sm = Ui.MI("Select", null, null);
            MenuItem a = MenuCmd("Select by pattern\u2026", null, "file.selectPattern"); if (a.InputGestureText.Length == 0) a.InputGestureText = "Num +"; sm.Items.Add(a);
            MenuItem b = MenuCmd("Deselect by pattern\u2026", null, "file.deselectPattern"); if (b.InputGestureText.Length == 0) b.InputGestureText = "Num -"; sm.Items.Add(b);
            sm.Items.Add(MenuCmd("Invert selection", null, "file.invert"));
            return sm;
        }
        void AddUserCommandMenu(ContextMenu m)
        {
            MenuItem cm = Ui.MI("Commands", G.Terminal, null);
            foreach (string[] uc0 in UserCommands())
            {
                string[] uc = uc0;
                cm.Items.Add(Ui.MI(uc[0], null, Keymap.GestureFor("user." + uc[0]), delegate { RunUserCommand(uc); }));
            }
            if (cm.Items.Count > 0) cm.Items.Add(new Separator());
            cm.Items.Add(Ui.MI("Edit commands\u2026", G.Edit, EditUserCommands));
            m.Items.Add(cm);
        }
        public void EditUserCommands()
        {
            Window d = Ui.Dialog(this, "Custom commands", 900, 480);
            DockPanel root = new DockPanel(); root.Margin = new Thickness(18);
            TextBlock help = Ui.Label("One command per line:   Name | program and arguments\nPlaceholders:  {selected_files}  all selected items     {selected_file}  the first one     {current_dir}  the open folder.   HyperPane adds the quotes, do not put quotes around a placeholder.\nExample:   Open in Blender | \"C:\\Program Files\\Blender Foundation\\Blender 4.2\\blender.exe\" {selected_file}\nExample:   Run Python script | python {selected_file}\nEach command appears under right-click \u25B8 Commands and in the command palette. Give it a hotkey in Settings \u25B8 Keyboard Shortcuts (group Custom).", true);
            help.TextWrapping = TextWrapping.Wrap; help.Margin = new Thickness(0, 0, 0, 10);
            DockPanel.SetDock(help, Dock.Top); root.Children.Add(help);
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.HorizontalAlignment = HorizontalAlignment.Right; bp.Margin = new Thickness(0, 12, 0, 0);
            TextBox tb = new TextBox(); tb.AcceptsReturn = true; tb.TextWrapping = TextWrapping.NoWrap; tb.FontFamily = Ui.Mono;
            tb.VerticalContentAlignment = VerticalAlignment.Top; tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; tb.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            tb.Text = S.Get("usercmds", "").Replace("\n", "\r\n");
            Button save = new Button(); save.Content = "Save"; save.MinWidth = 90; save.Style = Ui.St("AccentBtn");
            save.Click += delegate
            {
                S.Set("usercmds", tb.Text.Replace("\r", ""));
                RegisterUserCommands(true);
                d.Close();
                Toast(UserCommands().Count + " custom commands saved");
            };
            Button cancel = new Button(); cancel.Content = "Cancel"; cancel.MinWidth = 90; cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.Click += delegate { d.Close(); };
            bp.Children.Add(save); bp.Children.Add(cancel);
            DockPanel.SetDock(bp, Dock.Bottom); root.Children.Add(bp);
            root.Children.Add(tb);
            d.Content = root;
            d.ShowDialog();
        }

        // ------------------------------------------------------------------ undo history menu
        public void ShowUndoMenu(UIElement anchor)
        {
            ContextMenu m = new ContextMenu();
            List<string> hist = Undo.History(10);
            if (hist.Count == 0) { MenuItem none = Ui.MI("Nothing to undo yet", null, null); none.IsEnabled = false; m.Items.Add(none); }
            else
            {
                MenuItem head = Ui.MI("Undo back to\u2026   (newest first)", null, null); head.IsEnabled = false; m.Items.Add(head);
                for (int i = 0; i < hist.Count; i++)
                {
                    int upTo = i + 1;
                    m.Items.Add(Ui.MI(upTo + ".   " + hist[i], null, delegate
                    {
                        string last = "";
                        for (int k = 0; k < upTo; k++) last = Undo.Run();
                        Toast(upTo == 1 ? last : "Undid the last " + upTo + " actions");
                        ForEachPane(delegate(FilePane up) { up.Refresh(); });
                    }));
                }
            }
            Ui.OpenMenu(m, anchor, false);
        }

        // ------------------------------------------------------------------ extract archives from the right-click menu
        static readonly HashSet<string> ArchiveExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "zip", "7z", "rar", "tar", "tgz", "gz", "bz2", "tbz2", "xz", "txz" };
        /// <summary>The zip icon in a pane's path bar: archives selected = extract them here, anything else selected = compress it to a .zip here.</summary>
        public void ZipOrUnzipSelection()
        {
            FilePane pane = ActivePane; if (pane == null) return;
            if (PathUtil.IsVirtual(pane.CurrentDir)) { Toast("Open a real folder first"); return; }
            List<FileItem> sel = pane.SelectedItems.Where(delegate(FileItem f) { return !f.IsDrive; }).ToList();
            if (sel.Count == 0) { Toast("Select what to compress, or an archive to extract"); return; }
            if (sel.All(delegate(FileItem f) { return !f.IsDir && ArchiveExts.Contains(f.Ext); }))
                ExtractArchives(sel.Select(delegate(FileItem f) { return f.FullPath; }).ToList(), pane.CurrentDir, false);
            else CompressSelection();
        }
        void ExtractArchives(List<string> arcs, string dir, bool ownFolder)
        {
            if (PathUtil.IsVirtual(dir)) return;
            List<KeyValuePair<string, string>> viaTar = new List<KeyValuePair<string, string>>();
            foreach (string a in arcs)
            {
                string dest = dir;
                try
                {
                    if (ownFolder) { dest = PathUtil.Unique(PathUtil.Combine(dir, System.IO.Path.GetFileNameWithoutExtension(a))); Directory.CreateDirectory(dest); }
                }
                catch (Exception ex) { Toast("Could not create the folder: " + ex.Message); continue; }
                if (a.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) Transfers.Extract(new string[] { a }, dest);   // zip goes through the transfer queue
                else viaTar.Add(new KeyValuePair<string, string>(a, dest));
            }
            if (viaTar.Count < arcs.Count) ShowQueue(true);
            if (viaTar.Count == 0) return;
            Toast("Extracting\u2026");
            Task.Factory.StartNew(delegate
            {
                int ok = 0, fail = 0;
                foreach (KeyValuePair<string, string> kv in viaTar)
                {
                    try
                    {
                        System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "tar.exe"), "-xf \"" + kv.Key + "\" -C \"" + kv.Value.TrimEnd('\\') + "\"");
                        psi.UseShellExecute = false; psi.CreateNoWindow = true;
                        using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi)) { p.WaitForExit(); if (p.ExitCode == 0) ok++; else fail++; }
                    }
                    catch (Exception ex) { Log.Error("extract", ex); fail++; }
                }
                int o = ok, f = fail;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Toast(o.ToString("N0") + (o == 1 ? " archive extracted" : " archives extracted") + (f > 0 ? ", " + f + " failed" : ""));
                    ForEachPane(delegate(FilePane xp) { xp.Refresh(); });
                }));
            });
        }

        // ------------------------------------------------------------------ organize a messy folder
        static string TypeFolder(string ext)
        {
            string e = "," + ext.ToLowerInvariant() + ",";
            if (",png,jpg,jpeg,jfif,gif,bmp,tif,tiff,webp,psd,tga,exr,hdr,svg,ico,heic,raw,dds,kra,".Contains(e)) return "Images";
            if (",mp4,mov,mkv,avi,webm,wmv,m4v,mpg,mpeg,flv,".Contains(e)) return "Video";
            if (",mp3,wav,ogg,flac,m4a,aac,wma,opus,aiff,aif,mid,midi,".Contains(e)) return "Audio";
            if (",pdf,doc,docx,txt,rtf,md,xls,xlsx,csv,ppt,pptx,odt,epub,".Contains(e)) return "Documents";
            if (",zip,7z,rar,tar,gz,tgz,bz2,xz,iso,".Contains(e)) return "Archives";
            if (",blend,fbx,obj,gltf,glb,stl,dae,3ds,max,ma,mb,ztl,usd,usdz,spp,sbs,sbsar,".Contains(e)) return "3D Models";
            if (",cs,py,js,ts,json,xml,html,css,cpp,c,h,shader,hlsl,lua,bat,ps1,sh,yaml,yml,".Contains(e)) return "Code";
            if (",exe,msi,lnk,".Contains(e)) return "Apps";
            return "Other";
        }
        /// <summary>Moves the loose files of the open folder into subfolders named after their type or their month. Folders are left alone.</summary>
        void OrganizeFolder(bool byMonth)
        {
            FilePane pane = ActivePane; if (pane == null) return;
            string dir = pane.CurrentDir;
            if (PathUtil.IsVirtual(dir) || ArchiveFs.IsInside(dir)) { Toast("Open a normal folder first"); return; }
            List<KeyValuePair<FileItem, string>> plan = new List<KeyValuePair<FileItem, string>>();
            Dictionary<string, int> counts = new Dictionary<string, int>();
            foreach (FileItem f in pane.VisibleItems)
            {
                if (f.IsDir || f.IsDrive) continue;
                string parent = null;
                try { parent = System.IO.Path.GetDirectoryName(f.FullPath); } catch { }
                if (!string.Equals(parent, dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;   // only files directly in this folder
                string into = byMonth ? f.Modified.ToString("yyyy-MM") : TypeFolder(f.Ext);
                plan.Add(new KeyValuePair<FileItem, string>(f, into));
                int n; counts.TryGetValue(into, out n); counts[into] = n + 1;
            }
            if (plan.Count == 0) { Toast("There are no loose files to organize in this folder"); return; }
            string summary = string.Join(",  ", counts.OrderBy(delegate(KeyValuePair<string, int> kv) { return kv.Key; }).Select(delegate(KeyValuePair<string, int> kv) { return kv.Key + " (" + kv.Value + ")"; }).ToArray());
            if (!Ui.Confirm(this, "Organize this folder", "Move " + plan.Count.ToString("N0") + " loose files in \u201C" + PathUtil.NameOf(dir) + "\u201D into these folders?\n\n" + summary + "\n\nFolders already here are not touched. Ctrl+Z puts everything back.", "Organize")) return;
            int ok = 0, fail = 0;
            foreach (KeyValuePair<FileItem, string> kv in plan)
            {
                try
                {
                    string sub = PathUtil.Combine(dir, kv.Value);
                    Directory.CreateDirectory(sub);
                    string to = PathUtil.Unique(PathUtil.Combine(sub, kv.Key.Name));
                    File.Move(kv.Key.FullPath, to);
                    Tags.Moved(kv.Key.FullPath, to);
                    Log.Op("MOVE", kv.Key.FullPath, to);
                    ok++;
                }
                catch (Exception ex) { Log.Error("organize", ex); fail++; }
            }
            pane.Refresh();
            Toast(ok.ToString("N0") + " files organized" + (fail > 0 ? ", " + fail + " could not be moved" : "") + ".  Ctrl+Z to undo.");
        }

        /// <summary>Creates a folder inside the given folder (right-click a folder, "New folder inside ...").</summary>
        void NewFolderInside(string dir)
        {
            if (PathUtil.IsVirtual(dir) || !Directory.Exists(dir)) { Toast("Cannot create a folder there"); return; }
            string n = Ui.Prompt(this, "New folder inside " + PathUtil.NameOf(dir), "Folder name", "New folder");
            if (string.IsNullOrWhiteSpace(n)) return;
            try
            {
                Directory.CreateDirectory(PathUtil.Combine(dir, n.Trim()));
                ActivePane.Refresh();
                Toast("Created \u201C" + n.Trim() + "\u201D inside " + PathUtil.NameOf(dir));
            }
            catch (Exception ex) { Toast("Could not create folder: " + ex.Message); }
        }

        // ------------------------------------------------------------------ vault (BitLocker-protected virtual drive)
        // A vault is one .vhdx file. Windows itself encrypts it (BitLocker, XTS-AES 256) and opens it as a drive after the
        // password, so it works from normal Explorer too and does not depend on HyperPane. Windows needs administrator
        // rights to create, mount and eject virtual drives, so those steps run in an elevated PowerShell window.
        const string VaultCreateScript = @"$ErrorActionPreference = 'Stop'
$vhd = '{VHD}'
$sizeMB = {SIZE}
try { Start-Transcript -Path ($vhd + '.log') -Force | Out-Null } catch { }
try {
  Write-Host 'HyperPane vault' -ForegroundColor Cyan
  $letter = $null
  foreach ($c in 'Z','Y','X','W','V','U','T','S','R','Q','P') { if (-not (Test-Path ($c + ':\'))) { $letter = $c; break } }
  if (-not $letter) { throw 'There is no free drive letter.' }
  $tmp = [IO.Path]::GetTempFileName()
  Set-Content -Path $tmp -Value ('create vdisk file=""' + $vhd + '"" maximum=' + $sizeMB + ' type=expandable') -Encoding Default
  Write-Host 'Creating the vault file...'
  diskpart /s $tmp | Out-Host
  Remove-Item $tmp -ErrorAction SilentlyContinue
  if (-not (Test-Path $vhd)) { throw 'Windows could not create the vault file.' }
  $num = (Mount-DiskImage -ImagePath $vhd -PassThru | Get-DiskImage).Number
  Initialize-Disk -Number $num -PartitionStyle MBR
  New-Partition -DiskNumber $num -UseMaximumSize -DriveLetter $letter | Format-Volume -FileSystem NTFS -NewFileSystemLabel 'Vault' -Confirm:$false | Out-Null
  Start-Sleep -Seconds 2
  if (-not (Test-Path ($letter + ':\'))) { throw 'Windows could not prepare the vault drive.' }
  Write-Host ''
  Write-Host 'Choose the password for this vault. Type it twice; nothing is shown while you type.' -ForegroundColor Yellow
  Write-Host 'There is NO way to get the files back if you forget it.' -ForegroundColor Yellow
  manage-bde -on ($letter + ':') -Password -UsedSpaceOnly -EncryptionMethod xts_aes256
  if ($LASTEXITCODE -ne 0) {
    Dismount-DiskImage -ImagePath $vhd -ErrorAction SilentlyContinue | Out-Null
    Remove-Item $vhd -ErrorAction SilentlyContinue
    throw 'BitLocker could not protect the vault. Creating a vault needs Windows 11 Pro, Enterprise or Education.'
  }
  Write-Host ''
  Write-Host ('Vault ready and open as drive ' + $letter + ':') -ForegroundColor Green
  Write-Host 'Put your files in it, then use Lock vault in HyperPane (or Eject in Explorer).'
  Start-Process explorer.exe ($letter + ':\')
} catch {
  Write-Host ''
  Dismount-DiskImage -ImagePath $vhd -ErrorAction SilentlyContinue | Out-Null
  Remove-Item $vhd -ErrorAction SilentlyContinue
  Write-Host ('Could not create the vault: ' + $_.Exception.Message) -ForegroundColor Red
}
Write-Host ''
Read-Host 'Press Enter to close this window'
";
        const string VaultLockScript = @"$ErrorActionPreference = 'Stop'
try {
  Dismount-DiskImage -ImagePath '{VHD}' | Out-Null
  Write-Host 'Vault locked.' -ForegroundColor Green
  Start-Sleep -Seconds 1
} catch {
  Write-Host ('Could not lock the vault: ' + $_.Exception.Message) -ForegroundColor Red
  Write-Host 'Close any file or window that is open from the vault drive and try again.'
  Read-Host 'Press Enter to close this window'
}
";

        const string VaultUnlockScript = @"$ErrorActionPreference = 'Stop'
$vhd = '{VHD}'
try {
  Write-Host 'HyperPane vault' -ForegroundColor Cyan
  $img = Get-DiskImage -ImagePath $vhd
  if (-not $img.Attached) {
    Mount-DiskImage -ImagePath $vhd -ErrorAction SilentlyContinue | Out-Null
    Start-Sleep -Seconds 2
    $img = Get-DiskImage -ImagePath $vhd
  }
  if (-not $img.Attached) { throw 'Windows could not open the vault file.' }
  $part = Get-Partition -DiskNumber $img.Number | Where-Object { $_.DriveLetter } | Select-Object -First 1
  if (-not $part) { throw 'The vault drive did not get a drive letter.' }
  $drive = ""$($part.DriveLetter):""
  Write-Host ''
  Write-Host 'Type the vault password (nothing is shown while you type), then press Enter.' -ForegroundColor Yellow
  manage-bde -unlock $drive -Password
  if ($LASTEXITCODE -ne 0) { throw 'Wrong password, or the vault could not be unlocked.' }
  Start-Process explorer.exe ($drive + '\')
} catch {
  Write-Host ''
  Write-Host ('Could not unlock the vault: ' + $_.Exception.Message) -ForegroundColor Red
  Read-Host 'Press Enter to close this window'
}
";
        void UnlockVault(string vhd)
        {
            RunElevatedScript(VaultUnlockScript.Replace("{VHD}", vhd.Replace("'", "''")));
            Toast("A window opens: type the vault password there");
        }
        // open = the vault file is mounted (Windows holds it) and no drive is waiting for a BitLocker password
        static bool VaultIsOpen(string vhd)
        {
            bool attached = false;
            try { using (FileStream fs = new FileStream(vhd, FileMode.Open, FileAccess.Read, FileShare.None)) { } }
            catch (IOException) { attached = true; }
            catch { }
            if (!attached) return false;
            try { foreach (DriveInfo di in DriveInfo.GetDrives()) if (di.DriveType == DriveType.Fixed && !di.IsReady) return false; } catch { }
            return true;
        }
        // ------------------------------------------------------------------ performance report (appended to perf.log beside the exe)
        public static double StartupMs;
        void PerfReport(bool silent)
        {
            System.Diagnostics.Process p0 = System.Diagnostics.Process.GetCurrentProcess();
            TimeSpan cpu0 = p0.TotalProcessorTime; DateTime t0 = DateTime.UtcNow;
            double worst = 0; long lastT = System.Diagnostics.Stopwatch.GetTimestamp(); int ticks = 0;
            System.Windows.Threading.DispatcherTimer pt = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background);
            pt.Interval = TimeSpan.FromMilliseconds(50);
            pt.Tick += delegate
            {
                long nowT = System.Diagnostics.Stopwatch.GetTimestamp();
                double gap = (nowT - lastT) * 1000.0 / System.Diagnostics.Stopwatch.Frequency - 50; lastT = nowT;
                if (gap > worst) worst = gap;
                if (++ticks < 60) return;
                pt.Stop();
                try
                {
                    System.Diagnostics.Process p1 = System.Diagnostics.Process.GetCurrentProcess();
                    double secs = Math.Max(0.1, (DateTime.UtcNow - t0).TotalSeconds);
                    double cpuPct = (p1.TotalProcessorTime - cpu0).TotalMilliseconds / (secs * 10.0 * Environment.ProcessorCount);
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    sb.AppendLine("=== HyperPane performance  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + (silent ? "  (automatic, 8 s after start)" : "  (on request)"));
                    sb.AppendLine("Start to first window : " + StartupMs.ToString("N0") + " ms");
                    sb.AppendLine("RAM in use (working)  : " + (p1.WorkingSet64 / 1048576.0).ToString("N1") + " MB");
                    sb.AppendLine("RAM private           : " + (p1.PrivateMemorySize64 / 1048576.0).ToString("N1") + " MB");
                    sb.AppendLine("RAM managed (.NET)    : " + (GC.GetTotalMemory(false) / 1048576.0).ToString("N1") + " MB");
                    sb.AppendLine("Threads / handles     : " + p1.Threads.Count + " / " + p1.HandleCount);
                    sb.AppendLine("CPU over " + secs.ToString("N1") + " s       : " + cpuPct.ToString("N2") + " % of the whole processor");
                    sb.AppendLine("Worst interface stall : " + Math.Max(0, worst).ToString("N0") + " ms");
                    sb.AppendLine("Garbage collections   : gen0 " + GC.CollectionCount(0) + ", gen2 " + GC.CollectionCount(2));
                    sb.AppendLine();
                    File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "perf.log"), sb.ToString());
                    if (!silent) Toast("Performance report added to perf.log in the HyperPane folder");
                }
                catch (Exception ex) { if (!silent) Toast("Performance report failed: " + ex.Message); }
            };
            pt.Start();
        }

        void RunElevatedScript(string script)
        {
            try
            {
                string f = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hyperpane-vault-" + Guid.NewGuid().ToString("N") + ".ps1");
                File.WriteAllText(f, script, new System.Text.UTF8Encoding(true));
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + f + "\"");
                psi.UseShellExecute = true; psi.Verb = "runas";
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception ex) { Toast("Not started (administrator permission is needed): " + ex.Message); }
        }
        static bool IsVaultFile(FileItem f) { return f != null && !f.IsDir && (f.Ext == "vhdx" || f.Ext == "vhd"); }
        void LockVault(string vhd)
        {
            RunElevatedScript(VaultLockScript.Replace("{VHD}", vhd.Replace("'", "''")));
            Toast("Locking the vault\u2026 it disappears from This PC when done");
        }
        void CreateVault()
        {
            FilePane pane = ActivePane; if (pane == null) return;
            string dir = pane.CurrentDir;
            if (PathUtil.IsVirtual(dir) || ArchiveFs.IsInside(dir)) { Toast("Open the folder where the vault file should be kept first"); return; }
            Window d = Ui.Dialog(this, "Create a vault", 600, 10);
            d.SizeToContent = SizeToContent.Height; d.ResizeMode = ResizeMode.NoResize;
            StackPanel root = new StackPanel(); root.Margin = new Thickness(20);
            TextBlock what = new TextBlock(); what.TextWrapping = TextWrapping.Wrap; what.Margin = new Thickness(0, 0, 0, 14);
            what.Text = "A vault is one file that holds a private, encrypted drive. Windows protects it with BitLocker (AES 256). Open it by double-clicking the file, here or in Windows Explorer, and typing the password; it then appears as a drive. Lock it again and it is just an unreadable file.\n\nNeeds Windows 11 Pro, Enterprise or Education to create, and administrator permission. If you forget the password, the files cannot be recovered by anyone.";
            root.Children.Add(what);
            WrapPanel wp = new WrapPanel();
            StackPanel a = new StackPanel(); a.Margin = new Thickness(0, 0, 14, 0);
            a.Children.Add(Ui.Label("Vault name", true));
            TextBox name = new TextBox(); name.Width = 260; name.Text = "Vault"; a.Children.Add(name);
            StackPanel b = new StackPanel();
            b.Children.Add(Ui.Label("Largest size (GB)", true));
            TextBox size = new TextBox(); size.Width = 90; size.Text = "5"; size.ToolTip = "The file starts small and grows as you add files, up to this size."; b.Children.Add(size);
            wp.Children.Add(a); wp.Children.Add(b); root.Children.Add(wp);
            TextBlock where = Ui.Label("The vault file is created in:  " + dir, true); where.TextWrapping = TextWrapping.Wrap; where.Margin = new Thickness(0, 12, 0, 16);
            root.Children.Add(where);
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.HorizontalAlignment = HorizontalAlignment.Right;
            Button go = new Button(); go.Content = "Create vault"; go.Style = Ui.St("AccentBtn"); go.MinWidth = 110;
            go.Click += delegate
            {
                string n = name.Text.Trim(); int gb;
                if (n.Length == 0 || n.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) { Toast("Type a valid name for the vault"); return; }
                if (!int.TryParse(size.Text.Trim(), out gb) || gb < 1 || gb > 2000) { Toast("Size must be a whole number of GB between 1 and 2000"); return; }
                string file = PathUtil.Combine(dir, n + ".vhdx");
                if (File.Exists(file)) { Toast("A vault with that name already exists here"); return; }
                d.Close();
                RunElevatedScript(VaultCreateScript.Replace("{VHD}", file.Replace("'", "''")).Replace("{SIZE}", (gb * 1024).ToString()));
                Toast("A window opens to create the vault: choose its password there");
            };
            Button cancel = new Button(); cancel.Content = "Cancel"; cancel.MinWidth = 90; cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.Click += delegate { d.Close(); };
            bp.Children.Add(go); bp.Children.Add(cancel); root.Children.Add(bp);
            d.Content = root;
            d.ShowDialog();
        }

        void NewFile()
        {
            string dir = ActivePane.CurrentDir;
            if (PathUtil.IsVirtual(dir)) { Toast("Cannot create a file here"); return; }
            string n = Ui.Prompt(this, "New file", "File name", "New file.txt");
            if (string.IsNullOrWhiteSpace(n)) return;
            try
            {
                string p = PathUtil.Combine(dir, n.Trim());
                if (File.Exists(p)) { Toast("A file with that name already exists"); return; }
                File.WriteAllBytes(p, new byte[0]);
                ActivePane.SelectNames(new string[] { n.Trim() }); ActivePane.Refresh();
            }
            catch (Exception ex) { Toast("Could not create file: " + ex.Message); }
        }

        void CopyPath()
        {
            List<string> sel = ActivePane.SelectedPaths;
            string text = sel.Count == 0 ? ActivePane.CurrentDir : string.Join(Environment.NewLine, sel.ToArray());
            try { Clipboard.SetText(text); Toast("Path copied"); } catch { }
        }

        void Properties()
        {
            List<string> sel = ActivePane.SelectedPaths;
            string p = sel.Count > 0 ? sel[0] : ActivePane.CurrentDir;
            if (PathUtil.IsVirtual(p)) return;
            if (!S.B("ui.richProperties", true)) { Native.ShellVerb(p, "properties"); return; }   // classic Windows dialog
            Action rename = null;
            if (sel.Count > 0) rename = delegate { Do("file.rename"); };
            PropertiesWindow.Show(this, p, rename);
        }

        void CompressSelection()
        {
            FilePane pane = ActivePane;
            List<FileItem> sel = pane.SelectedItems;
            string dir = pane.CurrentDir;
            if (sel.Count == 0 || PathUtil.IsVirtual(dir)) return;
            string zip = PathUtil.Unique(PathUtil.Combine(dir, (sel.Count == 1 ? System.IO.Path.GetFileNameWithoutExtension(sel[0].Name) : PathUtil.NameOf(dir)) + ".zip"));
            Toast("Compressing to " + System.IO.Path.GetFileName(zip) + "…");
            List<FileItem> items = new List<FileItem>(sel);
            Task.Factory.StartNew(delegate
            {
                string err = null;
                try
                {
                    using (ZipArchive za = ZipFile.Open(zip, ZipArchiveMode.Create))
                    {
                        foreach (FileItem f in items)
                        {
                            if (!f.IsDir) { za.CreateEntryFromFile(f.FullPath, f.Name, CompressionLevel.Optimal); continue; }
                            string root = f.FullPath.TrimEnd('\\');
                            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                                za.CreateEntryFromFile(file, f.Name + "/" + file.Substring(root.Length + 1).Replace('\\', '/'), CompressionLevel.Optimal);
                        }
                    }
                }
                catch (Exception ex) { err = ex.Message; try { File.Delete(zip); } catch { } }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Toast(err == null ? "Created " + System.IO.Path.GetFileName(zip) : "Compression failed: " + err);
                    pane.SelectNames(new string[] { System.IO.Path.GetFileName(zip) }); pane.Refresh();
                }));
            });
        }

        // ---------------------------------------------------------------- copy to / move to
        void SendTo(string dest, bool move)
        {
            List<string> sel = ActivePane.SelectedPaths;
            if (sel.Count == 0 || PathUtil.IsVirtual(dest)) return;
            Transfers.Copy(sel, dest, move);
            Toast((move ? "Moving " : "Copying ") + sel.Count + (sel.Count == 1 ? " item to " : " items to ") + PathUtil.NameOf(dest));
            ShowTransferUi();
        }
        void SendToChosen(bool move)
        {
            if (ActivePane.SelectedPaths.Count == 0) { Toast("Select something first"); return; }
            try
            {
                using (System.Windows.Forms.FolderBrowserDialog f = new System.Windows.Forms.FolderBrowserDialog())
                {
                    f.Description = move ? "Move the selected items to\u2026" : "Copy the selected items to\u2026";
                    string last = S.Get("ops.lastSendTo", ""); if (last.Length > 0 && Directory.Exists(last)) f.SelectedPath = last;
                    if (f.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                    S.Set("ops.lastSendTo", f.SelectedPath);
                    SendTo(f.SelectedPath, move);
                }
            }
            catch (Exception ex) { Toast(ex.Message); }
        }
        /// <summary>Destinations offered in "Copy to / Move to": other panes, other tabs, favorites, last used.</summary>
        List<string> SendTargets()
        {
            List<string> res = new List<string>(); string here = ActivePane.CurrentDir;
            Action<string> add = delegate(string p)
            {
                if (string.IsNullOrEmpty(p) || PathUtil.IsVirtual(p) || string.Equals(p, here, StringComparison.OrdinalIgnoreCase)) return;
                if (!res.Any(delegate(string x) { return string.Equals(x, p, StringComparison.OrdinalIgnoreCase); })) res.Add(p);
            };
            foreach (FilePane p in Current.Panes.Take(Current.Layout)) add(p.CurrentDir);
            foreach (TabView t in Tabs) add(t.Active.CurrentDir);
            add(S.Get("ops.lastSendTo", ""));
            foreach (object[] r in Db.Query("SELECT path FROM favorites ORDER BY sort")) add((string)r[0]);
            return res.Take(18).ToList();
        }
        /// <summary>"Junction to": like Copy to / Move to, but the item stays where it is and a link to it appears in the target folder.</summary>
        MenuItem LinkMenu()
        {
            MenuItem m = Ui.MI("Junction to", G.Link, null);
            m.ToolTip = "The original stays where it is and also appears in the folder you pick. Folders become junctions; files become symbolic links (those need Windows Developer Mode or administrator).";
            foreach (string t0 in SendTargets())
            {
                string t = t0;
                MenuItem mi = Ui.MI(PathUtil.NameOf(t).Replace("_", "__"), G.Folder, delegate { LinkTo(t); });
                mi.ToolTip = t; m.Items.Add(mi);
            }
            if (m.Items.Count > 0) m.Items.Add(new Separator());
            m.Items.Add(Ui.MI("Choose folder\u2026", G.OpenNew, delegate
            {
                try
                {
                    using (System.Windows.Forms.FolderBrowserDialog fb = new System.Windows.Forms.FolderBrowserDialog())
                    {
                        fb.Description = "Create a junction to the selected items in\u2026";
                        string last = S.Get("ops.lastSendTo", ""); if (last.Length > 0 && Directory.Exists(last)) fb.SelectedPath = last;
                        if (fb.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                        S.Set("ops.lastSendTo", fb.SelectedPath);
                        LinkTo(fb.SelectedPath);
                    }
                }
                catch (Exception ex) { Toast("Could not open the folder picker: " + ex.Message); }
            }));
            return m;
        }
        void LinkTo(string target)
        {
            FilePane pane = ActivePane; if (pane == null) return;
            if (PathUtil.IsVirtual(target) || !Directory.Exists(target)) { Toast("That folder is not available"); return; }
            List<FileItem> sel = pane.SelectedItems.Where(delegate(FileItem f) { return !f.IsDrive; }).ToList();
            if (sel.Count == 0) { Toast("Select something first"); return; }
            List<string> dirs = sel.Where(delegate(FileItem f) { return f.IsDir; }).Select(delegate(FileItem f) { return f.FullPath; }).ToList();
            List<string> files = sel.Where(delegate(FileItem f) { return !f.IsDir; }).Select(delegate(FileItem f) { return f.FullPath; }).ToList();
            string msg = "";
            if (dirs.Count > 0) msg = Links.Create(dirs, target, "junction");
            if (files.Count > 0) msg += (msg.Length > 0 ? "   \u2022   " : "") + Links.Create(files, target, "symlink");
            Toast(msg + "   in " + PathUtil.NameOf(target));
            ForEachPane(delegate(FilePane lp) { lp.Refresh(); });
        }

        MenuItem SendMenu(bool move)
        {
            MenuItem m = Ui.MI(move ? "Move to" : "Copy to", move ? G.Cut : G.Copy, null);
            foreach (string t0 in SendTargets())
            {
                string t = t0;
                MenuItem mi = Ui.MI(PathUtil.NameOf(t).Replace("_", "__"), G.Folder, delegate { SendTo(t, move); });
                mi.ToolTip = t; m.Items.Add(mi);
            }
            if (m.Items.Count > 0) m.Items.Add(new Separator());
            m.Items.Add(Ui.MI("Choose folder\u2026", G.OpenNew, Keymap.GestureFor(move ? "file.moveTo" : "file.copyTo"), delegate { SendToChosen(move); }));
            return m;
        }

        // ---------------------------------------------------------------- context menu
        static readonly HashSet<string> WebExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "html", "htm", "xhtml", "svg", "pdf", "mht", "mhtml" };
        static readonly HashSet<string> ImageExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "png", "jpg", "jpeg", "bmp", "gif", "tif", "tiff", "ico", "webp", "tga", "psd" };

        public void ShowContextMenu(FilePane pane, UIElement target)
        {
            List<FileItem> sel = pane.SelectedItems;
            ContextMenu m = new ContextMenu();
            List<MenuItem> hot = new List<MenuItem>();   // the expected next action(s): shown first and coloured
            bool realDir = !PathUtil.IsVirtual(pane.CurrentDir);
            if (sel.Count > 0)
            {
                FileItem one = sel.Count == 1 ? sel[0] : null;
                if (one != null && one.IsDir && ClipHasFiles()) { string pasteInto = one.FullPath; hot.Add(Ui.MI("Paste into \u201C" + one.Name.Replace("_", "__") + "\u201D", G.Paste, delegate { PasteInto(pasteInto); })); }
                m.Items.Add(Ui.MI("Open", G.OpenNew, "Enter", delegate { if (one != null) pane.OpenItem(one); else foreach (FileItem f in sel.Take(15)) if (!f.IsDir) Shell.Open(f.FullPath); }));
                if (realDir)
                {
                    // Windows offers no "new folder" at all on a selected item, so both meanings are spelled out here
                    bool oneDir = one != null && one.IsDir && !one.IsDrive;
                    m.Items.Add(Ui.MI(oneDir ? "New folder here (next to this one)" : "New folder", G.NewFolder, Keymap.GestureFor("file.newFolder"), delegate { Do("file.newFolder"); }));
                    if (oneDir) { string inside = one.FullPath; m.Items.Add(Ui.MI("New folder inside \u201C" + one.Name.Replace("_", "__") + "\u201D", G.NewFolder, delegate { NewFolderInside(inside); })); }
                }
                if (one != null && one.IsDir)
                {
                    m.Items.Add(Ui.MI("Open in new tab", G.Add, "Middle-click", delegate { OpenTab(one.FullPath, true); }));
                    if (OtherPane() != null) m.Items.Add(Ui.MI("Open in other pane", G.Columns, delegate { OtherPane().Navigate(one.FullPath, true); }));
                    m.Items.Add(Ui.MI("Open terminal here", G.Terminal, delegate { Shell.TerminalHere(one.FullPath); }));
                }
                if (one != null && !one.IsDir)
                {
                    m.Items.Add(Ui.MI("Open with…", null, delegate { Native.ShellVerb(one.FullPath, "openas"); }));
                    if (S.B("web.enabled", true) && WebExts.Contains(one.Ext))
                        m.Items.Add(Ui.MI("Open in browser tab", G.Network, delegate { OpenWeb(new Uri(one.FullPath).AbsoluteUri, false); }));
                    string ed = Editors.For(one.Ext);
                    if (ed != null)
                        m.Items.Add(Ui.MI("Edit in " + System.IO.Path.GetFileNameWithoutExtension(ed), G.Edit, delegate { Shell.Run(ed, "\"" + one.FullPath + "\"", System.IO.Path.GetDirectoryName(one.FullPath)); }));
                    if (pane.Flat || pane.Path.StartsWith(PathUtil.TagPrefix))
                        hot.Add(Ui.MI("Open containing folder", G.Folder, delegate { pane.Flat = false; pane.Navigate(one.FullPath, true); SyncCommandBar(); }));
                }
                m.Items.Add(new Separator());
                m.Items.Add(Ui.MI("Cut", G.Cut, Keymap.GestureFor("file.cut"), delegate { Do("file.cut"); }));
                m.Items.Add(Ui.MI("Copy", G.Copy, Keymap.GestureFor("file.copy"), delegate { Do("file.copy"); }));
                m.Items.Add(Ui.MI("Copy path", G.Link, Keymap.GestureFor("file.copyPath"), delegate { Do("file.copyPath"); }));
                m.Items.Add(Ui.MI("Copy name", null, Keymap.GestureFor("file.copyName"), delegate { Do("file.copyName"); }));
                m.Items.Add(SendMenu(false));
                m.Items.Add(SendMenu(true));
                m.Items.Add(LinkMenu());
                if (OtherPane() != null)
                {
                    m.Items.Add(Ui.MI("Copy to other pane", null, Keymap.GestureFor("pane.copyOther"), delegate { Do("pane.copyOther"); }));
                    m.Items.Add(Ui.MI("Move to other pane", null, Keymap.GestureFor("pane.moveOther"), delegate { Do("pane.moveOther"); }));
                }
                m.Items.Add(new Separator());
                m.Items.Add(Ui.MI(sel.Count > 1 ? "Bulk rename…" : "Rename", G.Rename, Keymap.GestureFor("file.rename"), delegate { Do("file.rename"); }));
                m.Items.Add(Ui.MI("Delete", G.Delete, Keymap.GestureFor("file.delete"), delegate { Do("file.delete"); }));
                m.Items.Add(Ui.MI("Secure wipe\u2026", null, Keymap.GestureFor("file.shred"), delegate { Do("file.shred"); }));
                m.Items.Add(new Separator());

                MenuItem tags = Ui.MI("Tags", G.Tag, null);
                List<string> paths = sel.Select(delegate(FileItem f) { return f.FullPath; }).ToList();
                if (!pane.Flat && !PathUtil.IsVirtual(pane.CurrentDir) && S.B("ops.newFolderSel", true))
                    (sel.Count > 1 ? (System.Collections.IList)hot : m.Items).Add(Ui.MI("New folder with selection (" + sel.Count.ToString("N0") + (sel.Count == 1 ? " item)" : " items)"), G.NewFolder, Keymap.GestureFor("file.newFolderSel"), delegate { Do("file.newFolderSel"); }));
                if (sel.Any(delegate(FileItem f) { return Tools.CanConvert(f); }))
                    (sel.All(delegate(FileItem cf) { return Tools.CanConvert(cf); }) ? (System.Collections.IList)hot : m.Items).Add(Ui.MI("Convert…", G.Convert, Keymap.GestureFor("tool.convert"), delegate { Do("tool.convert"); }));
                    if (sel.All(delegate(FileItem rf) { return !rf.IsDir && ImageExts.Contains(rf.Ext); }))
                        hot.Add(Ui.MI("Resize / trim / slice\u2026", G.Picture, delegate { Do("life.imageTools"); }));
                    if (S.B("ab.menu", true) && sel.All(delegate(FileItem af) { return AudioBalanceUi.Wanted(af); }) && sel.Any(delegate(FileItem af) { return !af.IsDir; }))
                    {
                        MenuItem aMi = Ui.MI("Balance audio\u2026  \u00B7  " + AudioBalance.Describe(AbSettings.Load()), G.Play, delegate { Do("audio.setup"); });
                        aMi.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xB3, 0x88, 0xFF));
                        hot.Add(aMi);
                    }
                    if (sel.Count >= 2 && sel.Count <= 4 && sel.All(delegate(FileItem vf) { return VideoTools.IsVideo(vf); }))
                    {
                        MenuItem jMi = Ui.MI("Join " + sel.Count + " videos into one\u2026", G.Link, delegate { Do("video.join"); });
                        jMi.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0x8C, 0x42));
                        hot.Add(jMi);
                    }
                    if (sel.Count == 1 && VideoTools.IsVideo(sel[0]))
                    {
                        MenuItem rMi = Ui.MI("Reverse video\u2026", G.Swap, delegate { Do("video.reverse"); });
                        rMi.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x39, 0xC5, 0xCF));
                        hot.Add(rMi);
                    }
                    if (sel.All(delegate(FileItem of) { return Lifesavers.CanOptimize(of); }))
                        hot.Add(Ui.MI("Optimize (make smaller)\u2026", G.Zip, delegate { Do("life.optimize"); }));
                    if (sel.All(delegate(FileItem sf) { return !sf.IsDrive; }) && !PathUtil.IsVirtual(pane.CurrentDir) && !pane.Flat)
                    {
                        List<FileItem> shareSel = sel.ToList(); string shareBase = pane.CurrentDir;
                        MenuItem shMi = Ui.MI("Share with phone\u2026", G.Network, delegate
                        {
                            if (shareSel.Count == 1 && shareSel[0].IsDir) ShareServer.ShowDialog(this, shareSel[0].FullPath, null);
                            else ShareServer.ShowDialog(this, shareBase, shareSel.Select(delegate(FileItem x) { return x.Name; }).ToList());
                        });
                        shMi.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE3, 0xB3, 0x41));
                        hot.Add(shMi);
                    }
                bool starred = paths.All(delegate(string p) { return Tags.Has(p, Tags.Star); });
                m.Items.Add(Ui.MI(starred ? "Remove star" : "Mark with star", G.Star, delegate { Tags.ToggleStar(paths); }));
                if (IsVaultFile(one))
                {
                    string vaultFile = one.FullPath;
                    bool vaultOpen = VaultIsOpen(vaultFile);
                    MenuItem lockMi = vaultOpen ? Ui.MI("Lock vault", G.Lock, delegate { LockVault(vaultFile); }) : Ui.MI("Unlock vault", G.Lock, delegate { UnlockVault(vaultFile); });
                    lockMi.Foreground = new System.Windows.Media.SolidColorBrush(vaultOpen ? System.Windows.Media.Color.FromRgb(0xF5, 0xB8, 0x3D) : System.Windows.Media.Color.FromRgb(0x3F, 0xB9, 0x50)); lockMi.FontWeight = FontWeights.SemiBold;
                    hot.Insert(0, lockMi);
                }
                MenuItem colm = Ui.MI("Colour", null, null);
                foreach (string[] cc0 in new string[][] { new string[] { "Red", "#F85149" }, new string[] { "Orange", "#FF8C42" }, new string[] { "Yellow", "#E3B341" }, new string[] { "Green", "#3FB950" }, new string[] { "Teal", "#39C5CF" }, new string[] { "Blue", "#58A6FF" }, new string[] { "Purple", "#A371F7" }, new string[] { "Pink", "#F778BA" }, new string[] { "Grey", "#8B949E" } })
                {
                    string[] cc = cc0;
                    MenuItem ci = Ui.MI(cc[0], null, delegate { Tags.SetColor(paths, cc[1]); if (pane.Miller) pane.Refresh(); });
                    Border sw = new Border(); sw.Width = 12; sw.Height = 12; sw.CornerRadius = new CornerRadius(3); sw.Background = new System.Windows.Media.SolidColorBrush(Theme.C(cc[1]));
                    ci.Icon = sw; colm.Items.Add(ci);
                }
                colm.Items.Add(new Separator());
                colm.Items.Add(Ui.MI("No colour", G.Close, delegate { Tags.SetColor(paths, null); if (pane.Miller) pane.Refresh(); }));
                m.Items.Add(colm);
                List<string> arcs = sel.Where(delegate(FileItem f) { return !f.IsDir && ArchiveExts.Contains(f.Ext); }).Select(delegate(FileItem f) { return f.FullPath; }).ToList();
                if (arcs.Count > 0 && realDir)
                {
                    (arcs.Count == sel.Count ? (System.Collections.IList)hot : m.Items).Add(Ui.MI(arcs.Count > 1 ? "Extract " + arcs.Count + " archives here" : "Extract here", G.Zip, delegate { ExtractArchives(arcs, pane.CurrentDir, false); }));
                    (arcs.Count == sel.Count ? (System.Collections.IList)hot : m.Items).Add(Ui.MI(arcs.Count > 1 ? "Extract each to its own folder" : "Extract to \u201C" + System.IO.Path.GetFileNameWithoutExtension(arcs[0]) + "\\\u201D", G.Zip, delegate { ExtractArchives(arcs, pane.CurrentDir, true); }));
                }
                foreach (string tag0 in Tags.Colors.Keys.ToList())
                {
                    string tag = tag0;
                    MenuItem ti = Ui.MI(tag, null, delegate
                    {
                        bool had = paths.All(delegate(string p) { return Tags.Has(p, tag); });
                        Tags.Toggle(paths, tag);
                        Toast((had ? "Removed tag: " : "Tagged: ") + tag + (paths.Count > 1 ? "  (" + paths.Count + " items)" : ""));
                    });
                    ti.IsChecked = paths.All(delegate(string p) { return Tags.Has(p, tag); });
                    tags.Items.Add(ti);
                }
                tags.Items.Add(new Separator());
                tags.Items.Add(Ui.MI("New tag…", G.Add, delegate { string t = NewTagPrompt(); if (t != null) Tags.Toggle(paths, t); }));
                m.Items.Add(tags);
                AddUserCommandMenu(m);
                // things that otherwise need a shortcut
                MenuItem ql = Ui.MI("Quick Look", G.Play, "Space", delegate { QuickLookWindow.Toggle(this, pane); }); m.Items.Add(ql);
                m.Items.Add(SelectMenu());
                m.Items.Add(MenuCmd("Undo last rename / move / delete", null, "edit.undo"));

                MenuItem tools = Ui.MI("Tools", G.More, null);
                bool anyFile = sel.Any(delegate(FileItem f) { return !f.IsDir; });
                if (anyFile) tools.Items.Add(Ui.MI("Checksums (MD5 / SHA-256)…", G.Hash, Keymap.GestureFor("tool.checksum"), delegate { Do("tool.checksum"); }));
                List<string> zips = sel.Where(delegate(FileItem f) { return f.Ext == "zip"; }).Select(delegate(FileItem f) { return f.FullPath; }).ToList();
                if (zips.Count > 0 && realDir) tools.Items.Add(Ui.MI(zips.Count > 1 ? "Extract " + zips.Count + " archives here" : "Extract here", G.Zip, delegate { Transfers.Extract(zips, pane.CurrentDir); ShowQueue(true); }));
                if (realDir) tools.Items.Add(Ui.MI("Compress to .zip", G.Zip, CompressSelection));
                if (S.B("ab.menu", true) && sel.Any(delegate(FileItem f) { return !f.IsDir && AudioBalance.IsAudio(f.FullPath); })) tools.Items.Add(Ui.MI("Balance audio now, no questions (saved profile)", G.Play, delegate { Do("audio.balance"); }));
                if (sel.Any(delegate(FileItem f) { return f.IsDir ? !f.IsDrive : Scrub.KindOf(f.FullPath) != null; })) tools.Items.Add(Ui.MI("Clean metadata (privacy)\u2026", G.Lock, delegate { Do("life.scrub"); }));
                if (sel.Count == 2 && sel.All(delegate(FileItem f) { return !f.IsDir; })) tools.Items.Add(Ui.MI("Compare these two files\u2026", G.Swap, delegate { Do("life.compare"); }));
                if (sel.Any(delegate(FileItem f) { return !f.IsDir && ImageExts.Contains(f.Ext); })) tools.Items.Add(Ui.MI("Image tools (resize, trim, slice)\u2026", G.Picture, delegate { Do("life.imageTools"); }));
                if (one != null && one.IsDir && !one.IsDrive)
                {
                    string shareDir = one.FullPath;
                    tools.Items.Add(Ui.MI("Share this folder with a phone\u2026", G.Network, delegate { ShareServer.ShowDialog(this, shareDir); }));
                    tools.Items.Add(Ui.MI("Find big and old files here\u2026", G.Search, delegate { Lifesavers.BigOld(this, shareDir); }));
                    tools.Items.Add(Ui.MI("Folder snapshots\u2026", G.History, delegate { Lifesavers.Snapshots(this, shareDir); }));
                }
                if (tools.Items.Count > 0) m.Items.Add(tools);
                if (one != null && one.IsDir) m.Items.Add(Ui.MI("Pin to favorites", G.Star, delegate { sidebar.AddFavorite(one.FullPath); }));
                m.Items.Add(Ui.MI("Properties", G.Info, Keymap.GestureFor("file.properties"), delegate { Do("file.properties"); }));
            }
            else
            {
                bool cut; bool canPaste = realDir && Shell.GetClipboardFiles(out cut).Count > 0;
                try { if (realDir && !canPaste) canPaste = Clipboard.ContainsImage() || Clipboard.ContainsText(); } catch { }
                MenuItem paste = Ui.MI("Paste", G.Paste, Keymap.GestureFor("file.paste"), delegate { Do("file.paste"); });
                paste.IsEnabled = canPaste;
                if (canPaste && ClipHasFiles()) { paste.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3F, 0xB9, 0x50)); paste.FontWeight = FontWeights.SemiBold; hot.Add(paste); }   // waiting to be pasted: first thing in the menu
                else m.Items.Add(paste);
                MenuItem nf = Ui.MI("New folder", G.NewFolder, Keymap.GestureFor("file.newFolder"), delegate { Do("file.newFolder"); }); nf.IsEnabled = realDir; m.Items.Add(nf);
                MenuItem nfile = Ui.MI("New file", G.File, NewFile); nfile.IsEnabled = realDir; m.Items.Add(nfile);
                m.Items.Add(new Separator());
                m.Items.Add(Ui.MI("Refresh", G.Refresh, Keymap.GestureFor("nav.refresh"), delegate { Do("nav.refresh"); }));
                if (realDir) m.Items.Add(Ui.MI("Paste as link\u2026", G.Link, delegate { PasteAsLink(pane.CurrentDir); }));
                AddUserCommandMenu(m);
                // everything that otherwise needs a shortcut, grouped so nothing has to be memorised
                MenuItem vw = Ui.MI("View", G.List, null);
                vw.Items.Add(MenuCmd("Thumbnail grid / details", null, "view.grid"));
                vw.Items.Add(MenuCmd("Columns / details", null, "view.miller"));
                vw.Items.Add(MenuCmd("Flat view (all subfolders in one list)", null, "view.flat"));
                vw.Items.Add(MenuCmd("Show hidden files", null, "view.hidden"));
                vw.Items.Add(new Separator());
                vw.Items.Add(MenuCmd("Sidebar", null, "view.sidebar"));
                vw.Items.Add(MenuCmd("Inspector", null, "view.inspector"));
                vw.Items.Add(MenuCmd("Mini terminal", null, "view.terminal"));
                vw.Items.Add(MenuCmd("Transfer queue", null, "view.queue"));
                m.Items.Add(vw);
                MenuItem pn = Ui.MI("Panes", null, null);
                pn.Items.Add(MenuCmd("Single pane", null, "view.single"));
                pn.Items.Add(MenuCmd("Dual pane", null, "view.dual"));
                pn.Items.Add(MenuCmd("Quad pane", null, "view.quad"));
                pn.Items.Add(MenuCmd("Swap panes", null, "pane.swap"));
                m.Items.Add(pn);
                MenuItem tl = Ui.MI("Tools", G.More, null);
                tl.Items.Add(MenuCmd("Bulk rename", null, "tool.rename"));
                tl.Items.Add(MenuCmd("Find duplicates", null, "tool.duplicates"));
                tl.Items.Add(MenuCmd("Folder sync / diff", null, "tool.sync"));
                tl.Items.Add(MenuCmd("Open terminal here", null, "tool.terminalHere"));
                tl.Items.Add(new Separator());
                tl.Items.Add(MenuCmd("Find big and old files\u2026", null, "life.bigold"));
                tl.Items.Add(MenuCmd("Check asset folder for problems\u2026", null, "life.assets"));
                tl.Items.Add(MenuCmd("Folder snapshots\u2026", null, "life.snapshots"));
                tl.Items.Add(MenuCmd("Share this folder with a phone\u2026", null, "life.share"));
                tl.Items.Add(MenuCmd("Recent actions and restore\u2026", null, "life.recent"));
                tl.Items.Add(MenuCmd("Back up now", null, "life.backup"));
                m.Items.Add(tl);
                m.Items.Add(SelectMenu());
                m.Items.Add(MenuCmd("Undo last rename / move / delete", null, "edit.undo"));
                m.Items.Add(MenuCmd("Save this search to the sidebar", G.Search, "search.save"));
                m.Items.Add(new Separator());
                m.Items.Add(MenuCmd("Command palette\u2026", G.Search, "app.palette"));
                m.Items.Add(Ui.MI("Guide: what everything does", G.Info, delegate { OpenSettings("Guide"); }));
                m.Items.Add(MenuCmd("Settings", G.Settings, "app.settings"));
                m.Items.Add(new Separator());
                if (realDir) m.Items.Add(Ui.MI("Create a vault here\u2026", G.Lock, delegate { CreateVault(); }));
                if (realDir)
                {
                    MenuItem org = Ui.MI("Organize this folder", G.Folder, null);
                    org.Items.Add(Ui.MI("Sort loose files into folders by type", null, delegate { OrganizeFolder(false); }));
                    org.Items.Add(Ui.MI("Sort loose files into folders by month", null, delegate { OrganizeFolder(true); }));
                    m.Items.Add(org);
                }
                MenuItem fsz = Ui.MI("Show folder sizes", null, delegate { Do("view.folderSizes"); }); fsz.IsChecked = S.B("perf.folderSizes", false); m.Items.Add(fsz);
                if (Current != null && Current.Layout > 1) { MenuItem lnk = Ui.MI("Link panes (lock-step)", null, Keymap.GestureFor("pane.link"), delegate { Do("pane.link"); }); lnk.IsChecked = S.B("panes.linked", false); m.Items.Add(lnk); }
                {
                    MenuItem sort = Ui.MI("Sort by", null, null);
                    foreach (string[] c0 in new string[][] { new string[] { "Name", "Name" }, new string[] { "Size", "Size" }, new string[] { "Age", "Date modified" }, new string[] { "Ext", "Extension" }, new string[] { "Dimensions", "Dimensions" }, new string[] { "Duration", "Duration" } })
                    {
                        string[] c = c0;
                        MenuItem si = Ui.MI(c[1], null, delegate { pane.SetSort(c[0], pane.SortCol == c[0] ? pane.SortDesc : c[0] != "Name" && c[0] != "Ext"); });
                        si.IsChecked = pane.SortCol == c[0]; sort.Items.Add(si);
                    }
                    sort.Items.Add(new Separator());
                    MenuItem desc = Ui.MI("Descending", null, delegate { pane.SetSort(pane.SortCol, !pane.SortDesc); }); desc.IsChecked = pane.SortDesc; sort.Items.Add(desc);
                    MenuItem ftop = Ui.MI("Keep folders on top", null, delegate { S.Set("view.foldersFirst", !S.B("view.foldersFirst", true)); }); ftop.IsChecked = S.B("view.foldersFirst", true); sort.Items.Add(ftop);
                    m.Items.Add(sort);
                    MenuItem gv = Ui.MI("Thumbnail grid", G.Picture, Keymap.GestureFor("view.grid"), delegate { Do("view.grid"); }); gv.IsChecked = pane.Thumbs; if (!pane.Miller) m.Items.Add(gv);
                }
                m.Items.Add(Ui.MI("Invert selection", null, Keymap.GestureFor("file.invert"), delegate { Do("file.invert"); }));
                m.Items.Add(Ui.MI("Reopen closed tab", null, Keymap.GestureFor("tab.reopen"), delegate { Do("tab.reopen"); }));
                MenuItem sc = Ui.MI("Single-click to open", null, delegate { S.Set("general.singleClick", !S.SingleClick); Toast(S.SingleClick ? "Single-click opens files and folders" : "Double-click opens files and folders"); });
                sc.IsChecked = S.SingleClick; m.Items.Add(sc);
                MenuItem hid = Ui.MI("Show hidden files", null, Keymap.GestureFor("view.hidden"), delegate { Do("view.hidden"); }); hid.IsChecked = S.ShowHidden; m.Items.Add(hid);
                if (realDir)
                {
                    m.Items.Add(new Separator());
                    m.Items.Add(Ui.MI("Open terminal here", G.Terminal, Keymap.GestureFor("tool.terminalHere"), delegate { Do("tool.terminalHere"); }));
                    m.Items.Add(Ui.MI("Show in Windows Explorer", G.Folder, delegate { if (!Native.RevealInExplorer(pane.CurrentDir)) Shell.Run("explorer.exe", "/select,\"" + pane.CurrentDir + "\"", null); }));
                    m.Items.Add(Ui.MI("Find duplicates in this folder…", G.Duplicate, delegate { Do("tool.duplicates"); }));
                    m.Items.Add(Ui.MI("Pin this folder to favorites", G.Star, delegate { sidebar.AddFavorite(pane.CurrentDir); }));
                    m.Items.Add(Ui.MI("Copy folder path", G.Link, delegate { Do("file.copyPath"); }));
                    m.Items.Add(Ui.MI("Properties", G.Info, delegate { Do("file.properties"); }));
                }
            }
            // expected next action first, in colour
            if (Undo.LastAt > DateTime.UtcNow.AddSeconds(-90))
            {
                List<string> uh = Undo.History(1);
                hot.Add(MenuCmd("Undo: " + (uh.Count > 0 ? uh[0].Replace("_", "__") : "last action"), null, "edit.undo"));
            }
            if (hot.Count > 0)
            {
                System.Windows.Media.SolidColorBrush hb = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3F, 0xB9, 0x50));
                m.Items.Insert(0, new Separator());
                for (int hi = hot.Count - 1; hi >= 0; hi--)
                {
                    MenuItem hm = hot[hi];
                    if (hm.ReadLocalValue(Control.ForegroundProperty) == DependencyProperty.UnsetValue) hm.Foreground = hb;
                    hm.FontWeight = FontWeights.SemiBold;
                    m.Items.Insert(0, hm);
                }
            }
            Ui.OpenMenu(m, target, true);
        }

        public string NewTagPrompt()
        {
            string n = Ui.Prompt(this, "New tag", "Tag name", "");
            if (string.IsNullOrWhiteSpace(n)) return null;
            n = n.Trim();
            string c = Ui.PickColor(this, Tags.Palette[Tags.Colors.Count % Tags.Palette.Length]);
            if (c == null) return null;
            Tags.AddTag(n, c);
            return n;
        }

        public void NavigateActive(string path)
        {
            FilePane p = ActivePane; if (p == null) return;
            if (p.Miller && PathUtil.IsVirtual(path) && path != PathUtil.ThisPC) p.SetMiller(false);
            p.Navigate(path, true);
            SyncCommandBar();
            p.FocusList();
        }
    }
}
