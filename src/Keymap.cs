// HyperPane - Designed by Nadhim Al.riyami
// Command registry + remappable keyboard shortcuts (persisted in the "keymap" table).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace HyperPane
{
    sealed class Cmd
    {
        public string Id, Title, Group, Default, Gesture;
        public Action Run;
    }

    static class Keymap
    {
        public static readonly List<Cmd> All = new List<Cmd>();

        public static void Register(string id, string group, string title, string def, Action run)
        {
            Cmd c = new Cmd(); c.Id = id; c.Group = group; c.Title = title; c.Default = def; c.Gesture = def; c.Run = run;
            All.Add(c);
        }

        public static void Load()
        {
            foreach (object[] r in Db.Query("SELECT command, gesture FROM keymap"))
            {
                Cmd c = Get((string)r[0]);
                if (c != null) c.Gesture = r[1] as string ?? "";
            }
        }

        public static Cmd Get(string id) { return All.FirstOrDefault(delegate(Cmd c) { return c.Id == id; }); }
        public static Cmd Find(string gesture)
        {
            if (string.IsNullOrEmpty(gesture)) return null;
            return All.FirstOrDefault(delegate(Cmd c) { return string.Equals(c.Gesture, gesture, StringComparison.OrdinalIgnoreCase); });
        }
        public static string GestureFor(string id) { Cmd c = Get(id); return c == null ? "" : c.Gesture; }

        public static void Set(string id, string gesture)
        {
            Cmd c = Get(id); if (c == null) return;
            c.Gesture = gesture ?? "";
            if (c.Gesture == c.Default) Db.Exec("DELETE FROM keymap WHERE command=?", id);
            else Db.Exec("INSERT OR REPLACE INTO keymap(command, gesture) VALUES(?, ?)", id, c.Gesture);
        }
        public static void ResetAll()
        {
            Db.Exec("DELETE FROM keymap");
            foreach (Cmd c in All) c.Gesture = c.Default;
        }

        public static string Export()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            foreach (Cmd c in All) d[c.Id] = c.Gesture;
            return Json.Write(d);
        }
        public static int Import(string json)
        {
            Dictionary<string, object> d = Json.Obj(Json.Parse(json));
            if (d == null) return 0;
            int n = 0;
            foreach (KeyValuePair<string, object> kv in d)
                if (Get(kv.Key) != null) { Set(kv.Key, Convert.ToString(kv.Value)); n++; }
            return n;
        }

        public static bool IsModifier(Key k)
        {
            return k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift
                || k == Key.LWin || k == Key.RWin || k == Key.System || k == Key.None || k == Key.ImeProcessed || k == Key.DeadCharProcessed;
        }

        public static Key RealKey(KeyEventArgs e)
        {
            return e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        }

        /// <summary>"Ctrl+Shift+T" style text for a key event; empty for bare modifier presses.</summary>
        public static string GestureOf(KeyEventArgs e)
        {
            Key k = RealKey(e);
            if (IsModifier(k)) return "";
            return Compose(Keyboard.Modifiers, k);
        }

        public static string Compose(ModifierKeys m, Key k)
        {
            string s = "";
            if ((m & ModifierKeys.Control) != 0) s += "Ctrl+";
            if ((m & ModifierKeys.Alt) != 0) s += "Alt+";
            if ((m & ModifierKeys.Shift) != 0) s += "Shift+";
            if ((m & ModifierKeys.Windows) != 0) s += "Win+";
            return s + KeyName(k);
        }

        public static string KeyName(Key k)
        {
            if (k >= Key.D0 && k <= Key.D9) return ((int)(k - Key.D0)).ToString();
            switch (k)
            {
                case Key.OemComma: return ",";
                case Key.OemPeriod: return ".";
                case Key.Oem3: return "`";
                case Key.OemPlus: return "=";
                case Key.OemMinus: return "-";
                case Key.Return: return "Enter";
                case Key.Back: return "Backspace";
                case Key.Next: return "PageDown";
                case Key.Prior: return "PageUp";
                case Key.Capital: return "CapsLock";
                case Key.Oem2: return "/";
                case Key.Oem5: return "\\";
                case Key.Oem4: return "[";
                case Key.Oem6: return "]";
                case Key.Oem1: return ";";
                case Key.Oem7: return "'";
                default: return k.ToString();
            }
        }

        /// <summary>Parses "Ctrl+Alt+E" into Win32 modifier flags + virtual key for RegisterHotKey.</summary>
        public static bool ParseHotkey(string gesture, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrEmpty(gesture)) return false;
            string[] parts = gesture.Split('+');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                string p = parts[i].Trim().ToLowerInvariant();
                if (p == "ctrl") mods |= 2; else if (p == "alt") mods |= 1; else if (p == "shift") mods |= 4; else if (p == "win") mods |= 8;
            }
            string last = parts[parts.Length - 1].Trim();
            if (last.Length == 0) return false;
            Key key = Key.None;
            foreach (Key k in Enum.GetValues(typeof(Key)))
                if (string.Equals(KeyName(k), last, StringComparison.OrdinalIgnoreCase)) { key = k; break; }
            if (key == Key.None) return false;
            vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            return vk != 0 && mods != 0;
        }
    }
}
