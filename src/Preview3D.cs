// HyperPane - Designed by Nadhim Al.riyami
// 3D preview for Quick Look: the 3DView viewer (three.js, PBR textures found automatically) inside a pane, reduced to the bare viewport.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace HyperPane
{
    sealed class Viewer3D
    {
        const string AppHost = "https://app.3dview/", FileHost = "https://file.3dview/";
        static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".webp", ".gif", ".avif" };
        public static readonly string[] ModelExt = { "fbx", "obj", "glb", "gltf", "blend" };

        readonly Microsoft.Web.WebView2.Wpf.WebView2 wv = new Microsoft.Web.WebView2.Wpf.WebView2();
        public FrameworkElement Element { get { return wv; } }
        public event Action<string> Failed, Status, KeyPressed;
        string pending, webDir; bool ready, disposed; int token;

        public static bool Supports(string ext) { return Array.IndexOf(ModelExt, (ext ?? "").ToLowerInvariant()) >= 0; }
        public static string WebDir() { string d = Path.Combine(Path.GetDirectoryName(AppInfo.ExePath), "web3d"); return File.Exists(Path.Combine(d, "index.html")) ? d : null; }

        public Viewer3D(string dir)
        {
            webDir = dir;
            wv.DefaultBackgroundColor = System.Drawing.Color.FromArgb(24, 24, 24);
            wv.CreationProperties = new Microsoft.Web.WebView2.Wpf.CoreWebView2CreationProperties
            {
                UserDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperPane", "WebView2-3D"),
                AdditionalBrowserArguments = "--ignore-gpu-blocklist --enable-features=SharedArrayBuffer"
            };
            wv.CoreWebView2InitializationCompleted += delegate(object s, CoreWebView2InitializationCompletedEventArgs e)
            {
                if (!e.IsSuccess) { if (Failed != null) Failed(e.InitializationException == null ? "WebView2 could not start." : e.InitializationException.Message); return; }
                try { Setup(wv.CoreWebView2); } catch (Exception ex) { if (Failed != null) Failed(ex.Message); }
            };
            try { wv.EnsureCoreWebView2Async(null); } catch (Exception ex) { if (Failed != null) Failed(ex.Message); }
        }

        // Hides everything except the viewport (no panels, toolbar or status bar) and forwards the keys Quick Look needs.
        const string Boot = @"
(function () {
  var css = '#left,#right,#status,#toolbar,#camInfo,#viewMode,#empty,#dropHint{display:none!important}' +
    '#app{display:block!important;padding:0!important;height:100vh!important}' +
    '#center{height:100vh!important;border:0!important;border-radius:0!important}' +
    'html,body{background:#181818!important}';
  function put() {
    if (document.getElementById('hp-q')) return true;
    var host = document.head || document.documentElement; if (!host) return false;
    var s = document.createElement('style'); s.id = 'hp-q'; s.textContent = css; host.appendChild(s); return true;
  }
  if (!put()) { var mo = new MutationObserver(function () { if (put()) mo.disconnect(); }); mo.observe(document, { childList: true, subtree: true }); }
})();
window.addEventListener('keydown', function (e) {
  var k = e.key;
  if (k === ' ' || k === 'Escape' || k === 'Enter' || k === 'ArrowLeft' || k === 'ArrowRight' || k === 'ArrowUp' || k === 'ArrowDown') {
    e.preventDefault(); e.stopPropagation();
    if (!e.repeat) window.chrome.webview.postMessage({ cmd: 'ql', key: k });
  }
}, true);
";

        void Setup(CoreWebView2 c)
        {
            c.Settings.AreDefaultContextMenusEnabled = false; c.Settings.IsZoomControlEnabled = false; c.Settings.IsStatusBarEnabled = false;
            c.Settings.AreBrowserAcceleratorKeysEnabled = false; c.Settings.AreDevToolsEnabled = false;
            c.AddWebResourceRequestedFilter(AppHost + "*", CoreWebView2WebResourceContext.All);
            c.AddWebResourceRequestedFilter(FileHost + "*", CoreWebView2WebResourceContext.All);
            c.WebResourceRequested += OnResource;
            c.WebMessageReceived += OnMessage;
            c.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs a) { a.Handled = true; };
            c.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs a) { if (!a.Uri.StartsWith(AppHost)) a.Cancel = true; };
            c.AddScriptToExecuteOnDocumentCreatedAsync(Boot);
            c.Navigate(AppHost + "index.html");
        }

        static string Mime(string p)
        {
            switch (Path.GetExtension(p).ToLowerInvariant())
            {
                case ".html": return "text/html; charset=utf-8"; case ".js": return "text/javascript; charset=utf-8"; case ".css": return "text/css; charset=utf-8";
                case ".png": return "image/png"; case ".jpg": case ".jpeg": return "image/jpeg"; case ".webp": return "image/webp"; case ".gif": return "image/gif";
                case ".bmp": return "image/bmp"; case ".avif": return "image/avif"; case ".svg": return "image/svg+xml";
                case ".obj": case ".mtl": return "text/plain; charset=utf-8"; case ".gltf": return "model/gltf+json"; case ".glb": return "model/gltf-binary";
                default: return "application/octet-stream";
            }
        }

        static Stream OpenShared(string p)
        {
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    using (FileStream fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    { MemoryStream ms = new MemoryStream((int)Math.Min(fs.Length, int.MaxValue)); fs.CopyTo(ms); ms.Position = 0; return ms; }
                }
                catch (IOException) { if (i == 4) throw; System.Threading.Thread.Sleep(150); }
            }
            throw new IOException("busy");
        }

        void OnResource(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            CoreWebView2Environment env = wv.CoreWebView2.Environment;
            try
            {
                Uri uri = new Uri(e.Request.Uri);
                string rel = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
                if (e.Request.Uri.StartsWith(AppHost))
                {
                    string f = Path.GetFullPath(Path.Combine(webDir, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (!f.StartsWith(webDir, StringComparison.OrdinalIgnoreCase) || !File.Exists(f)) { e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", ""); return; }
                    e.Response = env.CreateWebResourceResponse(OpenShared(f), 200, "OK", "Content-Type: " + Mime(f) + "\nCache-Control: no-cache");
                    return;
                }
                if (e.Request.Uri.StartsWith(FileHost))
                {
                    string p = rel; if (p.StartsWith("UNC/")) p = "\\\\" + p.Substring(4);
                    p = p.Replace('/', Path.DirectorySeparatorChar);
                    if (!File.Exists(p)) { e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "Access-Control-Allow-Origin: *"); return; }
                    Stream fs = OpenShared(p);
                    e.Response = env.CreateWebResourceResponse(fs, 200, "OK", "Content-Type: " + Mime(p) + "\nAccess-Control-Allow-Origin: *\nCache-Control: no-store\nContent-Length: " + fs.Length);
                }
            }
            catch { try { e.Response = env.CreateWebResourceResponse(null, 500, "Error", "Access-Control-Allow-Origin: *"); } catch { } }
        }

        void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs a)
        {
            string j; try { j = a.WebMessageAsJson; } catch { return; }
            Match m = Regex.Match(j, "\"cmd\"\\s*:\\s*\"([^\"]*)\"");
            if (!m.Success) return;
            if (m.Groups[1].Value == "ready") { ready = true; if (pending != null) { string p = pending; pending = null; Open(p); } }
            else if (m.Groups[1].Value == "ql") { Match k = Regex.Match(j, "\"key\"\\s*:\\s*\"([^\"]*)\""); if (k.Success && KeyPressed != null) KeyPressed(k.Groups[1].Value); }
        }

        // ------------------------------------------------------------------ open a model
        static string Esc(string s)
        {
            StringBuilder b = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '\\') b.Append("\\\\"); else if (c == '"') b.Append("\\\""); else if (c < 32) b.Append("\\u" + ((int)c).ToString("x4")); else b.Append(c);
            }
            return b.Append('"').ToString();
        }

        void Post(string json) { if (disposed || wv.CoreWebView2 == null) return; try { wv.CoreWebView2.PostWebMessageAsJson(json); } catch { } }

        public void Open(string path)
        {
            if (disposed) return;
            if (!ready) { pending = path; return; }
            int my = ++token;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string model = path, display = null, via = null;
                    if (ext == ".blend")
                    {
                        string err; model = ConvertBlend(path, out err, my);
                        if (model == null) { Ui(delegate { if (my == token && Status != null) Status(err); }); return; }
                        display = Path.GetFileName(path); via = "converted with Blender";
                    }
                    string dir = Path.GetDirectoryName(path);
                    string tex = ScanTextures(dir);
                    string json = "{\"type\":\"open\",\"model\":" + Esc(model) + ",\"folder\":" + Esc(dir) + ",\"textures\":" + tex +
                        (display != null ? ",\"display\":" + Esc(display) + ",\"source\":" + Esc(path) + ",\"via\":" + Esc(via) : "") + "}";
                    Ui(delegate { if (my == token) Post(json); });
                }
                catch (Exception ex) { Ui(delegate { if (Status != null) Status("Could not open: " + ex.Message); }); }
            });
        }

        void Ui(Action a) { if (!disposed) wv.Dispatcher.BeginInvoke(a); }

        static IEnumerable<string> SafeFiles(string dir, int depth)
        {
            List<string> list = new List<string>();
            Action<string, int> walk = null;
            walk = delegate(string d, int lvl)
            {
                if (list.Count > 5000) return;
                try { list.AddRange(Directory.GetFiles(d)); } catch { return; }
                if (lvl >= depth) return;
                string[] subs; try { subs = Directory.GetDirectories(d); } catch { return; }
                foreach (string s in subs)
                {
                    string n = Path.GetFileName(s);
                    if (n.StartsWith(".") || n.Equals("node_modules", StringComparison.OrdinalIgnoreCase) || n.Equals("Library", StringComparison.OrdinalIgnoreCase)) continue;
                    try { if ((new DirectoryInfo(s).Attributes & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                    walk(s, lvl + 1);
                }
            };
            walk(dir, 0);
            return list;
        }

        static string ScanTextures(string dir)
        {
            List<string> items = new List<string>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return "[]";
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> files = SafeFiles(dir, 3).ToList();
            string parent = Path.GetDirectoryName(dir);
            if (parent != null)
            {
                try
                {
                    foreach (string sd in Directory.GetDirectories(parent))
                    {
                        string n = Path.GetFileName(sd).ToLowerInvariant();
                        if (sd.Equals(dir, StringComparison.OrdinalIgnoreCase)) continue;
                        if (n.Contains("tex") || n.Contains("material") || n == "maps" || n.Contains("image")) files.AddRange(SafeFiles(sd, 2));
                    }
                }
                catch { }
            }
            foreach (string f in files)
            {
                if (Array.IndexOf(ImageExt, Path.GetExtension(f).ToLowerInvariant()) < 0) continue;
                if (!seen.Add(f)) continue;
                FileInfo fi = new FileInfo(f);
                string rel = f.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase) ? f.Substring(dir.Length + 1) : fi.Name;
                long mt = fi.Exists ? (long)(fi.LastWriteTimeUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds : 0;
                items.Add("{\"path\":" + Esc(f) + ",\"name\":" + Esc(fi.Name) + ",\"rel\":" + Esc(rel) + ",\"size\":" + (fi.Exists ? fi.Length : 0) + ",\"mtime\":" + mt + "}");
                if (items.Count >= 2000) break;
            }
            return "[" + string.Join(",", items.ToArray()) + "]";
        }

        // ------------------------------------------------------------------ .blend through Blender (converted once, cached in HyperPane's own data folder)
        const string BlendScript = @"
import bpy, sys, traceback
argv = sys.argv[sys.argv.index('--') + 1:]
out = argv[0]
kw = dict(filepath=out, export_format='GLB', export_apply=True, export_yup=True, export_materials='EXPORT',
          export_cameras=False, export_lights=False, export_animations=True, export_image_format='AUTO',
          use_visible=False, use_renderable=True, export_texcoords=True, export_normals=True, export_tangents=False)
for attempt in range(20):
    try:
        bpy.ops.export_scene.gltf(**kw)
        print('3DVIEW_OK')
        break
    except TypeError as e:
        msg = str(e)
        bad = [k for k in list(kw) if k != 'filepath' and (('\'' + k + '\'') in msg or ('""' + k + '""') in msg)]
        if not bad:
            traceback.print_exc(); sys.exit(3)
        for k in bad: kw.pop(k, None)
    except Exception:
        traceback.print_exc(); sys.exit(2)
";

        static string FindBlender(string dataDir)
        {
            string set = S.Get("blender.path", ""); if (set.Length > 0 && File.Exists(set)) return set;
            List<string> c = new List<string>();
            foreach (string root in new string[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
            {
                try { string bf = Path.Combine(root, "Blender Foundation"); if (Directory.Exists(bf)) foreach (string d in Directory.GetDirectories(bf)) { string exe = Path.Combine(d, "blender.exe"); if (File.Exists(exe)) c.Add(exe); } } catch { }
            }
            foreach (string steam in new string[] { @"C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe", @"D:\SteamLibrary\steamapps\common\Blender\blender.exe" }) if (File.Exists(steam)) c.Add(steam);
            return c.OrderByDescending(delegate(string p) { return p; }).FirstOrDefault();
        }

        string ConvertBlend(string path, out string err, int my)
        {
            err = null;
            string dataDir = Path.Combine(Db.DataDir, "Blend3D");
            string cache = Path.Combine(dataDir, "cache"); Directory.CreateDirectory(cache);
            FileInfo fi = new FileInfo(path);
            string key;
            using (System.Security.Cryptography.SHA1 sha = System.Security.Cryptography.SHA1.Create())
                key = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path.ToLowerInvariant() + "|" + fi.LastWriteTimeUtc.Ticks + "|" + fi.Length))).Replace("-", "").Substring(0, 16);
            string glb = Path.Combine(cache, key + ".glb");
            if (File.Exists(glb)) return glb;
            string blender = FindBlender(dataDir);
            if (blender == null) { err = "Previewing .blend files needs Blender installed (blender.exe was not found). Set its path in Settings, Editors & Open with."; return null; }
            Ui(delegate { if (my == token && Status != null) Status("Converting " + fi.Name + " with Blender\u2026 (first time only)"); });
            string script = Path.Combine(cache, "export_glb.py"); File.WriteAllText(script, BlendScript);
            string tmp = glb + ".tmp.glb";
            ProcessStartInfo psi = new ProcessStartInfo(blender, "-b \"" + path + "\" --factory-startup --python \"" + script + "\" -- \"" + tmp + "\"");
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.WorkingDirectory = fi.DirectoryName;
            string output = "";
            try
            {
                using (Process p = Process.Start(psi))
                {
                    System.Threading.Tasks.Task<string> so = p.StandardOutput.ReadToEndAsync(), se = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(10 * 60 * 1000)) { try { p.Kill(); } catch { } }
                    output = so.Result + "\n" + se.Result;
                }
            }
            catch (Exception ex) { output = ex.Message; }
            if (!File.Exists(tmp) || !output.Contains("3DVIEW_OK")) { err = "Blender could not convert " + fi.Name + "."; try { File.Delete(tmp); } catch { } return null; }
            try { if (File.Exists(glb)) File.Delete(glb); File.Move(tmp, glb); } catch { glb = tmp; }
            return glb;
        }

        public void Dispose() { disposed = true; try { wv.Dispose(); } catch { } }
    }
}
