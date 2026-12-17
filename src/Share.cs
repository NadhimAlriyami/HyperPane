// HyperPane - Designed by Nadhim Al.riyami
// "Share this folder": a temporary, read-only web page on the local network. A phone types the PC's address and browses / downloads the files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace HyperPane
{
    static class ShareServer
    {
        static TcpListener listener;
        static volatile bool on;
        static string root = "", password = "";
        static HashSet<string> only;   // null = the whole folder; otherwise just these top-level names
        static DateTime endsAt;
        static int failed;
        public static int Port;
        public static Action Stopped;
        public static bool Running { get { return on; } }
        public static string Folder { get { return root; } }
        public static string Password { get { return password; } }
        public static DateTime EndsAt { get { return endsAt; } }

        /// <summary>Addresses of this PC on the local network, the one with a router first.</summary>
        public static List<string> LanIps()
        {
            List<string> withGw = new List<string>(), other = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    IPInterfaceProperties ip = ni.GetIPProperties(); bool gw = ip.GatewayAddresses.Any(delegate(GatewayIPAddressInformation g) { return g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any); });
                    foreach (UnicastIPAddressInformation ua in ip.UnicastAddresses)
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && IsPrivate(ua.Address)) (gw ? withGw : other).Add(ua.Address.ToString());
                }
            }
            catch { }
            withGw.AddRange(other);
            return withGw;
        }

        static bool IsPrivate(IPAddress a)
        {
            byte[] b = a.GetAddressBytes(); if (b.Length != 4) return false;
            return b[0] == 10 || b[0] == 127 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 169 && b[1] == 254);
        }

        public static bool Start(string folder, HashSet<string> names, string pwd, int minutes, out string error)
        {
            error = null;
            if (on) { error = "Already sharing."; return false; }
            TcpListener l = null;
            for (int p = 8765; p < 8790; p++)
            {
                try { l = new TcpListener(IPAddress.Any, p); l.ExclusiveAddressUse = true; l.Start(); Port = p; break; }
                catch (SocketException) { l = null; }
            }
            if (l == null) { error = "No free port was found (8765-8789)."; return false; }
            listener = l; only = names; root = System.IO.Path.GetFullPath(folder).TrimEnd('\\'); password = pwd ?? ""; failed = 0;
            endsAt = DateTime.Now.AddMinutes(Math.Max(1, minutes)); on = true;
            Thread t = new Thread(Loop); t.IsBackground = true; t.Start();
            Thread w = new Thread(delegate() { while (on) { Thread.Sleep(5000); if (DateTime.Now >= endsAt) { Stop(); } } }); w.IsBackground = true; w.Start();
            Log.Op("SHARE-START", root, "port " + Port);
            return true;
        }

        public static void Stop()
        {
            if (!on) return;
            on = false;
            try { listener.Stop(); } catch { }
            Log.Op("SHARE-STOP", root, null);
            Action a = Stopped; if (a != null) { try { a(); } catch { } }
        }

        static void Loop()
        {
            while (on)
            {
                TcpClient c = null;
                try { c = listener.AcceptTcpClient(); } catch { break; }
                TcpClient cc = c;
                ThreadPool.QueueUserWorkItem(delegate { try { Handle(cc); } catch { } finally { try { cc.Close(); } catch { } } });
            }
        }

        static void Send(NetworkStream ns, int code, string status, string ctype, byte[] body, string extra)
        {
            string head = "HTTP/1.1 " + code + " " + status + "\r\nContent-Type: " + ctype + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\nCache-Control: no-store\r\n" + (extra ?? "") + "\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(head);
            ns.Write(hb, 0, hb.Length); if (body.Length > 0) ns.Write(body, 0, body.Length);
        }

        static void SendText(NetworkStream ns, int code, string status, string text, string extra)
        {
            Send(ns, code, status, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page(status, "<p>" + WebUtility.HtmlEncode(text) + "</p>")), extra);
        }

        static string Page(string title, string body)
        {
            return "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>" + WebUtility.HtmlEncode(title) + "</title>" +
                "<style>body{font-family:Segoe UI,Arial,sans-serif;background:#111;color:#e6e6e6;margin:0;padding:16px}a{color:#58a6ff;text-decoration:none}" +
                "h1{font-size:18px;word-break:break-all}.r{display:flex;justify-content:space-between;gap:12px;padding:12px 4px;border-bottom:1px solid #2a2a2a}.r span{color:#888;white-space:nowrap;font-size:13px}" +
                ".n{word-break:break-all}</style></head><body>" + body + "</body></html>";
        }

        static string Mime(string ext)
        {
            switch ((ext ?? "").TrimStart('.').ToLowerInvariant())
            {
                case "txt": case "log": case "md": case "json": case "xml": case "cs": case "csv": return "text/plain; charset=utf-8";
                case "png": return "image/png";
                case "jpg": case "jpeg": return "image/jpeg";
                case "gif": return "image/gif";
                case "webp": return "image/webp";
                case "svg": return "image/svg+xml";
                case "mp4": case "m4v": return "video/mp4";
                case "webm": return "video/webm";
                case "mp3": return "audio/mpeg";
                case "wav": return "audio/wav";
                case "ogg": return "audio/ogg";
                case "pdf": return "application/pdf";
                case "zip": return "application/zip";
                default: return "application/octet-stream";
            }
        }

        static void Handle(TcpClient c)
        {
            IPEndPoint rep = c.Client.RemoteEndPoint as IPEndPoint;
            if (rep == null || !IsPrivate(rep.Address)) return;   // only devices on the local network
            c.ReceiveTimeout = 15000; c.SendTimeout = 60000;
            NetworkStream ns = c.GetStream();
            byte[] buf = new byte[16384]; int len = 0;
            while (len < buf.Length)
            {
                int n = ns.Read(buf, len, buf.Length - len); if (n <= 0) return;
                len += n;
                if (len >= 4 && Encoding.ASCII.GetString(buf, 0, len).IndexOf("\r\n\r\n", StringComparison.Ordinal) >= 0) break;
            }
            string[] lines = Encoding.ASCII.GetString(buf, 0, len).Split(new string[] { "\r\n" }, StringSplitOptions.None);
            string[] rl = lines[0].Split(' ');
            if (rl.Length < 2) return;
            string method = rl[0].ToUpperInvariant(), target = rl[1];
            Dictionary<string, string> hd = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++) { int k = lines[i].IndexOf(':'); if (k > 0) hd[lines[i].Substring(0, k).Trim()] = lines[i].Substring(k + 1).Trim(); }
            if (method != "GET" && method != "HEAD") { SendText(ns, 405, "Method Not Allowed", "This share is read-only.", "Allow: GET, HEAD\r\n"); return; }

            if (password.Length > 0)
            {
                bool ok = false; string auth;
                if (hd.TryGetValue("Authorization", out auth) && auth.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
                {
                    try { string up = Encoding.UTF8.GetString(Convert.FromBase64String(auth.Substring(6).Trim())); ok = up.Substring(up.IndexOf(':') + 1) == password; } catch { }
                    if (!ok && Interlocked.Increment(ref failed) >= 30) { Stop(); return; }   // someone is guessing: shut the share down
                }
                if (!ok) { SendText(ns, 401, "Unauthorized", "Enter the password shown on the PC. The user name can be anything.", "WWW-Authenticate: Basic realm=\"HyperPane share\"\r\n"); return; }
            }

            string path = target; int q = path.IndexOf('?'); if (q >= 0) path = path.Substring(0, q);
            string[] segs = path.Split('/').Where(delegate(string x) { return x.Length > 0; }).Select(delegate(string x) { return Uri.UnescapeDataString(x); }).ToArray();
            if (only != null && segs.Length > 0 && !only.Contains(segs[0])) { SendText(ns, 404, "Not Found", "Not found.", null); return; }
            if (segs.Any(delegate(string x) { return x == ".." || x == "." || x.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0; })) { SendText(ns, 400, "Bad Request", "Bad path.", null); return; }
            string full = segs.Length == 0 ? root : System.IO.Path.GetFullPath(System.IO.Path.Combine(root, string.Join("\\", segs)));
            if (!(full.Equals(root, StringComparison.OrdinalIgnoreCase) || full.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))) { SendText(ns, 403, "Forbidden", "Not allowed.", null); return; }

            if (Directory.Exists(full))
            {
                if (!path.EndsWith("/")) { Send(ns, 301, "Moved Permanently", "text/plain", new byte[0], "Location: " + path + "/\r\n"); return; }
                StringBuilder sb = new StringBuilder();
                sb.Append("<h1>").Append(WebUtility.HtmlEncode(segs.Length == 0 ? System.IO.Path.GetFileName(root) : string.Join(" / ", segs))).Append("</h1>");
                if (segs.Length > 0) sb.Append("<div class=\"r\"><a href=\"../\">⬆ Up</a></div>");
                DirectoryInfo di = new DirectoryInfo(full);
                try
                {
                    foreach (DirectoryInfo d in di.GetDirectories().OrderBy(delegate(DirectoryInfo x) { return x.Name; }, StringComparer.OrdinalIgnoreCase))
                    {
                        if ((d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        if (only != null && segs.Length == 0 && !only.Contains(d.Name)) continue;
                        sb.Append("<div class=\"r\"><a class=\"n\" href=\"").Append(Uri.EscapeDataString(d.Name)).Append("/\">📁 ").Append(WebUtility.HtmlEncode(d.Name)).Append("</a></div>");
                    }
                    foreach (FileInfo f in di.GetFiles().OrderBy(delegate(FileInfo x) { return x.Name; }, StringComparer.OrdinalIgnoreCase))
                    {
                        if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        if (only != null && segs.Length == 0 && !only.Contains(f.Name)) continue;
                        sb.Append("<div class=\"r\"><a class=\"n\" href=\"").Append(Uri.EscapeDataString(f.Name)).Append("\">").Append(WebUtility.HtmlEncode(f.Name)).Append("</a><span>").Append(Fmt.Size(f.Length)).Append("</span></div>");
                    }
                }
                catch { sb.Append("<p>This folder cannot be read.</p>"); }
                Send(ns, 200, "OK", "text/html; charset=utf-8", method == "HEAD" ? new byte[0] : Encoding.UTF8.GetBytes(Page("Shared files", sb.ToString())), null);
                return;
            }
            if (!File.Exists(full)) { SendText(ns, 404, "Not Found", "Not found.", null); return; }

            using (FileStream fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                long total = fs.Length, start = 0, end = total - 1; bool partial = false; string rng;
                if (hd.TryGetValue("Range", out rng) && rng.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
                {
                    string[] r = rng.Substring(6).Split(',')[0].Split('-');
                    try
                    {
                        if (r[0].Length > 0) { start = long.Parse(r[0]); if (r.Length > 1 && r[1].Length > 0) end = Math.Min(end, long.Parse(r[1])); }
                        else if (r.Length > 1 && r[1].Length > 0) { start = Math.Max(0, total - long.Parse(r[1])); }
                        partial = start <= end && start < total;
                    }
                    catch { partial = false; }
                    if (!partial) { start = 0; end = total - 1; }
                }
                long count = end - start + 1; if (total == 0) count = 0;
                string head = "HTTP/1.1 " + (partial ? "206 Partial Content" : "200 OK") + "\r\nContent-Type: " + Mime(System.IO.Path.GetExtension(full)) + "\r\nContent-Length: " + count +
                    "\r\nAccept-Ranges: bytes\r\n" + (partial ? "Content-Range: bytes " + start + "-" + end + "/" + total + "\r\n" : "") +
                    "Content-Disposition: inline; filename*=UTF-8''" + Uri.EscapeDataString(System.IO.Path.GetFileName(full)) + "\r\nConnection: close\r\n\r\n";
                byte[] hb = Encoding.ASCII.GetBytes(head); ns.Write(hb, 0, hb.Length);
                if (method == "HEAD" || count == 0) return;
                fs.Seek(start, SeekOrigin.Begin);
                byte[] chunk = new byte[65536]; long left = count;
                while (left > 0 && on)
                {
                    int n = fs.Read(chunk, 0, (int)Math.Min(chunk.Length, left)); if (n <= 0) break;
                    ns.Write(chunk, 0, n); left -= n;
                }
            }
        }

        // ------------------------------------------------------------------ dialog
        public static void ShowDialog(MainWindow h, string folder) { ShowDialog(h, folder, null); }

        /// <summary>names = only these items of the folder are shared (null = the whole folder).</summary>
        public static void ShowDialog(MainWindow h, string folder, List<string> names)
        {
            HashSet<string> chosen = names == null || names.Count == 0 ? null : new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            string what = chosen == null ? folder : chosen.Count + " selected item(s) from\n" + folder;
            Window d = Ui.Dialog(h, "Share this folder", 560, 10); d.SizeToContent = SizeToContent.Height; d.ResizeMode = ResizeMode.NoResize;
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(22); d.Content = sp;
            DispatcherTimer tm = new DispatcherTimer(); tm.Interval = TimeSpan.FromSeconds(1);
            d.Closed += delegate { tm.Stop(); };
            Action onTick = null;
            tm.Tick += delegate { if (onTick != null) onTick(); };
            Action<string> build = null;
            build = delegate(string unused)
            {
                tm.Stop(); sp.Children.Clear();
                if (!on)
                {
                    TextBlock t = Ui.Label("Let a phone or another PC on the same Wi-Fi browse and download\n" + what + "\n\nIt is read-only, only devices on your local network can connect, and it switches itself off after the time you choose.", false);
                    t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 14); sp.Children.Add(t);
                    CheckBox usePw = new CheckBox { Content = "Ask for a password", IsChecked = true, Margin = new Thickness(0, 0, 0, 6) };
                    byte[] rb = new byte[4]; RandomNumberGenerator.Create().GetBytes(rb);
                    TextBox pw = new TextBox { Text = (BitConverter.ToUInt32(rb, 0) % 900000 + 100000).ToString(), Width = 140, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
                    usePw.Checked += delegate { pw.IsEnabled = true; }; usePw.Unchecked += delegate { pw.IsEnabled = false; };
                    sp.Children.Add(usePw); sp.Children.Add(pw);
                    StackPanel mp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
                    mp.Children.Add(Ui.Label("Switch off after   ", true));
                    ComboBox cb = new ComboBox { Width = 120 };
                    int[] opts = new int[] { 10, 30, 60, 120, 240 }; int def = S.I("share.minutes", 30);
                    foreach (int o in opts) cb.Items.Add(o + " minutes");
                    cb.SelectedIndex = Math.Max(0, Array.IndexOf(opts, def));
                    mp.Children.Add(cb); sp.Children.Add(mp);
                    StackPanel bp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                    Button go = new Button { Content = "Start sharing", MinWidth = 120, Style = Ui.St("AccentBtn"), IsDefault = true };
                    Button cancel = new Button { Content = "Cancel", MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) }; cancel.Click += delegate { d.Close(); };
                    go.Click += delegate
                    {
                        string err; string pass = usePw.IsChecked == true ? pw.Text.Trim() : "";
                        if (usePw.IsChecked == true && pass.Length < 4) { h.Toast("Use a password of at least 4 characters"); return; }
                        if (!Start(folder, chosen, pass, opts[Math.Max(0, cb.SelectedIndex)], out err)) { Ui.Info(d, "Share", err); return; }
                        S.Set("share.minutes", opts[Math.Max(0, cb.SelectedIndex)]);
                        Stopped = delegate { h.Dispatcher.BeginInvoke(new Action(delegate { h.Toast("Sharing stopped"); })); };
                        build(null);
                    };
                    bp.Children.Add(go); bp.Children.Add(cancel); sp.Children.Add(bp);
                    return;
                }
                List<string> ips = LanIps();
                TextBlock head = Ui.Label("Sharing is ON  —  " + (only == null ? Folder : only.Count + " item(s) from " + Folder), false); head.TextWrapping = TextWrapping.Wrap; head.FontWeight = FontWeights.SemiBold; head.Margin = new Thickness(0, 0, 0, 10); sp.Children.Add(head);
                sp.Children.Add(Ui.Label("On the phone (same Wi-Fi), open the browser and type:", true));
                TextBox addr = new TextBox { Text = ips.Count > 0 ? "http://" + ips[0] + ":" + Port : "No network address found", IsReadOnly = true, FontSize = 22, FontFamily = Ui.Mono, Margin = new Thickness(0, 6, 0, 8), Padding = new Thickness(8, 6, 8, 6) };
                sp.Children.Add(addr);
                if (ips.Count > 1) { TextBlock more = Ui.Label("Other addresses if that one does not work: " + string.Join(",  ", ips.Skip(1).Select(delegate(string x) { return "http://" + x + ":" + Port; }).ToArray()), true); more.TextWrapping = TextWrapping.Wrap; more.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(more); }
                TextBlock pwl = Ui.Label(password.Length > 0 ? "Password:  " + password + "     (the phone asks for it; the user name can be anything)" : "No password is set.", false); pwl.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(pwl);
                TextBlock left = Ui.Label("", true); left.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(left);
                TextBlock note = Ui.Label("Windows may ask once to allow HyperPane on the network: tick Private networks. The page is not encrypted, so use it only on your own Wi-Fi.", true);
                note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 0, 0, 14); sp.Children.Add(note);
                onTick = delegate
                {
                    if (!on) { build(null); return; }
                    TimeSpan r = endsAt - DateTime.Now; if (r < TimeSpan.Zero) r = TimeSpan.Zero;
                    left.Text = "Switches off in " + (int)r.TotalMinutes + " min " + r.Seconds + " s";
                };
                tm.Start();
                StackPanel bp2 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                Button copy = new Button { Content = "Copy address", MinWidth = 120 }; copy.Click += delegate { try { Clipboard.SetText(addr.Text); h.Toast("Address copied"); } catch { } };
                Button stop = new Button { Content = "Stop sharing", MinWidth = 120, Margin = new Thickness(8, 0, 0, 0), Style = Ui.St("AccentBtn") }; stop.Click += delegate { Stop(); build(null); };
                Button close = new Button { Content = "Close", MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) }; close.Click += delegate { d.Close(); };
                bp2.Children.Add(copy); bp2.Children.Add(stop); bp2.Children.Add(close); sp.Children.Add(bp2);
            };
            build(null);
            d.Show();
        }
    }
}
