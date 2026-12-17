// HyperPane - Designed by Nadhim Al.riyami
// Small UI toolkit: icon glyphs, themed buttons, menus and dark dialogs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HyperPane
{
    /// <summary>Segoe Fluent Icons / MDL2 code points.</summary>
    static class G
    {
        public const string Menu = "", Back = "", Forward = "", Up = "", Refresh = "", Home = "";
        public const string Search = "", Add = "", Close = "", Settings = "", More = "";
        public const string Folder = "", File = "", Delete = "", Copy = "", Cut = "", Paste = "", Rename = "";
        public const string Terminal = "", Sync = "", Convert = "", Filter = "", List = "", Pin = "", Lock = "";
        public const string Tag = "", Star = "", History = "", Drive = "", Cloud = "", Network = "", PC = "";
        public const string Info = "", Play = "", Pause = "", Stop = "", Download = "", NewFolder = "", Check = "";
        public const string DockLeft = "", DockRight = "", DockBottom = "", ChevronDown = "", ChevronRight = "";
        public const string OpenNew = "", Edit = "", Save = "", Library = "", Picture = "", Hash = "", Zip = "";
        public const string Duplicate = "", Columns = "", Link = "", Warning = "", Swap = "", Flat = "", Power = "";
    }

    static class Ui
    {
        public static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static readonly FontFamily Mono = new FontFamily(AppInfo.MonoFonts);

        public static T Res<T>(T el, DependencyProperty dp, string key) where T : FrameworkElement
        {
            el.SetResourceReference(dp, key); return el;
        }
        public static Style St(string key) { return Application.Current.TryFindResource(key) as Style; }

        public static TextBlock Glyph(string g, double size)
        {
            TextBlock t = new TextBlock();
            t.Text = g; t.FontFamily = IconFont; t.FontSize = size;
            t.VerticalAlignment = VerticalAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center;
            return t;
        }

        public static TextBlock Label(string s, bool dim)
        {
            TextBlock t = new TextBlock();
            t.Text = s; t.VerticalAlignment = VerticalAlignment.Center;
            if (dim) t.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            return t;
        }

        public static Button ToolBtn(string glyph, string label, string tip, Action click)
        {
            Button b = new Button();
            b.Style = St("ToolBtn");
            if (label == null) b.Content = Glyph(glyph, 14);
            else
            {
                StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
                if (glyph != null) { TextBlock g = Glyph(glyph, 14); g.Margin = new Thickness(0, 0, 6, 0); sp.Children.Add(g); }
                sp.Children.Add(Label(label, false));
                b.Content = sp;
            }
            if (tip != null) b.ToolTip = tip;
            if (click != null) b.Click += delegate { click(); };
            return b;
        }

        public static ToggleButton Toggle(string glyph, string label, string tip, Action<bool> changed)
        {
            ToggleButton b = new ToggleButton();
            b.Style = St("ToolToggle");
            if (label == null) b.Content = Glyph(glyph, 14);
            else if (glyph == null) b.Content = Label(label, false);
            else
            {
                StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
                TextBlock g = Glyph(glyph, 14); g.Margin = new Thickness(0, 0, 6, 0); sp.Children.Add(g);
                sp.Children.Add(Label(label, false));
                b.Content = sp;
            }
            if (tip != null) b.ToolTip = tip;
            if (changed != null) b.Click += delegate { changed(b.IsChecked == true); };
            return b;
        }

        public static MenuItem MI(string header, string glyph, Action click)
        {
            MenuItem m = new MenuItem();
            m.Header = header;
            if (glyph != null) m.Icon = Glyph(glyph, 13);
            if (click != null) m.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; click(); };
            return m;
        }
        public static MenuItem MI(string header, string glyph, string gesture, Action click)
        {
            MenuItem m = MI(header, glyph, click); m.InputGestureText = gesture ?? ""; return m;
        }

        public static void OpenMenu(ContextMenu m, UIElement target, bool atMouse)
        {
            m.PlacementTarget = target;
            m.Placement = atMouse ? PlacementMode.MousePoint : PlacementMode.Bottom;
            m.IsOpen = true;
        }

        public static Border Pill(string text, string colorHex, bool filled)
        {
            Color c = Theme.C(colorHex);
            Border b = new Border();
            b.CornerRadius = new CornerRadius(9); b.Padding = new Thickness(8, 2, 9, 2); b.Margin = new Thickness(0, 0, 5, 5);
            b.Background = new SolidColorBrush(Color.FromArgb((byte)(filled ? 110 : 40), c.R, c.G, c.B));
            b.BorderBrush = new SolidColorBrush(Color.FromArgb(160, c.R, c.G, c.B)); b.BorderThickness = new Thickness(1);
            StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
            System.Windows.Shapes.Ellipse dot = new System.Windows.Shapes.Ellipse();
            dot.Width = 8; dot.Height = 8; dot.Fill = new SolidColorBrush(c); dot.Margin = new Thickness(0, 0, 6, 0); dot.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(dot); sp.Children.Add(Label(text, false));
            b.Child = sp; b.Cursor = Cursors.Hand;
            return b;
        }

        public static T FindChild<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) return null;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                DependencyObject c = VisualTreeHelper.GetChild(root, i);
                T t = c as T; if (t != null) return t;
                t = FindChild<T>(c); if (t != null) return t;
            }
            return null;
        }
        public static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null)
            {
                T t = d as T; if (t != null) return t;
                d = (d is Visual || d is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        // ---------- dialogs ----------
        public static Window Dialog(Window owner, string title, double w, double h)
        {
            Window d = new Window();
            d.Title = title; d.Width = w; d.Height = h;
            if (owner != null && owner.IsVisible) { d.Owner = owner; d.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            else d.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            d.ShowInTaskbar = false;
            d.SetResourceReference(Window.BackgroundProperty, "Bg");
            d.SetResourceReference(Window.ForegroundProperty, "Text");
            d.SetResourceReference(Window.FontSizeProperty, "FontSz");
            d.SetResourceReference(Window.FontFamilyProperty, "FontFam");
            d.UseLayoutRounding = true;
            d.BorderThickness = new Thickness(1); d.SetResourceReference(Window.BorderBrushProperty, "Edge");
            d.SourceInitialized += delegate { Native.DarkTitleBar(d, Theme.Bg); };
            d.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { d.Close(); e.Handled = true; } };
            return d;
        }

        /// <summary>Message box with custom buttons; returns the clicked label or null.</summary>
        public static string Choose(Window owner, string title, string message, params string[] buttons)
        {
            Window d = Dialog(owner, title, 470, 10);
            d.SizeToContent = SizeToContent.Height; d.ResizeMode = ResizeMode.NoResize;
            string result = null;
            StackPanel root = new StackPanel(); root.Margin = new Thickness(20);
            TextBlock t = new TextBlock(); t.Text = message; t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 18);
            root.Children.Add(t);
            WrapPanel bp = new WrapPanel(); bp.HorizontalAlignment = HorizontalAlignment.Right;
            for (int i = 0; i < buttons.Length; i++)
            {
                string label = buttons[i];
                Button b = new Button(); b.Content = label; b.Margin = new Thickness(8, 4, 0, 0); b.MinWidth = 84;
                if (i == 0) { b.Style = St("AccentBtn"); b.IsDefault = true; }
                b.Click += delegate { result = label; d.Close(); };
                bp.Children.Add(b);
            }
            root.Children.Add(bp);
            d.Content = root;
            d.ShowDialog();
            return result;
        }
        public static bool Confirm(Window owner, string title, string message, string ok)
        {
            return Choose(owner, title, message, ok, "Cancel") == ok;
        }
        public static void Info(Window owner, string title, string message) { Choose(owner, title, message, "OK"); }

        public static string Prompt(Window owner, string title, string label, string initial)
        {
            Window d = Dialog(owner, title, 460, 10);
            d.SizeToContent = SizeToContent.Height; d.ResizeMode = ResizeMode.NoResize;
            string result = null;
            StackPanel root = new StackPanel(); root.Margin = new Thickness(20);
            root.Children.Add(Label(label, true));
            TextBox tb = new TextBox(); tb.Text = initial ?? ""; tb.Margin = new Thickness(0, 8, 0, 16);
            root.Children.Add(tb);
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.HorizontalAlignment = HorizontalAlignment.Right;
            Button ok = new Button(); ok.Content = "OK"; ok.IsDefault = true; ok.MinWidth = 84; ok.Style = St("AccentBtn");
            ok.Click += delegate { result = tb.Text; d.Close(); };
            Button cancel = new Button(); cancel.Content = "Cancel"; cancel.MinWidth = 84; cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.Click += delegate { d.Close(); };
            bp.Children.Add(ok); bp.Children.Add(cancel);
            root.Children.Add(bp);
            d.Content = root;
            d.Loaded += delegate
            {
                tb.Focus();
                int dot = tb.Text.LastIndexOf('.');
                if (dot > 0 && tb.Text.IndexOf('\\') < 0) tb.Select(0, dot); else tb.SelectAll();
            };
            d.ShowDialog();
            return result;
        }

        public static string PickColor(Window owner, string current)
        {
            Window d = Dialog(owner, "Pick a colour", 330, 10);
            d.SizeToContent = SizeToContent.Height; d.ResizeMode = ResizeMode.NoResize;
            string result = null;
            StackPanel root = new StackPanel(); root.Margin = new Thickness(20);
            WrapPanel wp = new WrapPanel();
            string[] colors = Tags.Palette;
            TextBox hex = new TextBox(); hex.Text = current ?? "#58A6FF"; hex.Width = 120; hex.HorizontalAlignment = HorizontalAlignment.Left; hex.Margin = new Thickness(0, 10, 0, 16);
            foreach (string c in colors)
            {
                string cc = c;
                Border sw = new Border(); sw.Width = 34; sw.Height = 34; sw.CornerRadius = new CornerRadius(6); sw.Margin = new Thickness(0, 0, 8, 8);
                sw.Background = new SolidColorBrush(Theme.C(c)); sw.Cursor = Cursors.Hand;
                sw.MouseLeftButtonUp += delegate { hex.Text = cc; };
                wp.Children.Add(sw);
            }
            root.Children.Add(wp);
            root.Children.Add(Label("Hex value", true));
            root.Children.Add(hex);
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.HorizontalAlignment = HorizontalAlignment.Right;
            Button ok = new Button(); ok.Content = "OK"; ok.IsDefault = true; ok.MinWidth = 84; ok.Style = St("AccentBtn");
            ok.Click += delegate
            {
                try { ColorConverter.ConvertFromString(hex.Text.Trim()); result = hex.Text.Trim(); d.Close(); }
                catch { hex.SelectAll(); hex.Focus(); }
            };
            bp.Children.Add(ok);
            root.Children.Add(bp);
            d.Content = root;
            d.ShowDialog();
            return result;
        }
    }

    static class Shell
    {
        public static void Open(string path)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                try { psi.WorkingDirectory = Path.GetDirectoryName(path); } catch { }
                Process.Start(psi);
            }
            catch (Exception ex) { Log.Error("open", ex); }
        }

        public static bool Run(string exe, string args, string cwd)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = true;
                if (!string.IsNullOrEmpty(cwd) && Directory.Exists(cwd)) psi.WorkingDirectory = cwd;
                Process.Start(psi);
                return true;
            }
            catch { return false; }
        }

        public static void TerminalHere(string dir)
        {
            if (PathUtil.IsVirtual(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (Run("wt.exe", "-d \"" + dir.TrimEnd('\\') + "\"", dir)) return;
            if (Run("powershell.exe", "-NoExit -Command \"Set-Location -LiteralPath '" + dir.Replace("'", "''") + "'\"", dir)) return;
            Run("cmd.exe", "/K cd /d \"" + dir + "\"", dir);
        }

        public static void SetClipboardFiles(List<string> paths, bool cut)
        {
            try
            {
                DataObject data = new DataObject();
                System.Collections.Specialized.StringCollection sc = new System.Collections.Specialized.StringCollection();
                foreach (string p in paths) sc.Add(p);
                data.SetFileDropList(sc);
                MemoryStream ms = new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5));
                data.SetData("Preferred DropEffect", ms);
                Clipboard.SetDataObject(data, true);
            }
            catch (Exception ex) { Log.Error("clipboard", ex); }
        }

        public static List<string> GetClipboardFiles(out bool cut)
        {
            cut = false;
            List<string> res = new List<string>();
            try
            {
                IDataObject data = Clipboard.GetDataObject();
                if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return res;
                string[] files = data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) res.AddRange(files);
                MemoryStream ms = data.GetData("Preferred DropEffect") as MemoryStream;
                if (ms != null) { byte[] b = new byte[4]; ms.Position = 0; ms.Read(b, 0, 4); cut = (BitConverter.ToInt32(b, 0) & 2) != 0; }
            }
            catch { }
            return res;
        }
    }
}
