// HyperPane - Designed by Nadhim Al.riyami
// "Edit in <app>" choices: one app per kind of file, picked in Settings > Editors & Open with.
using System;
using System.Collections.Generic;
using System.IO;

namespace HyperPane
{
    static class Editors
    {
        public sealed class Slot
        {
            public string Key, Label, Help; public HashSet<string> Exts;   // Exts == null: any other file
        }

        static HashSet<string> X(string s) { return new HashSet<string>(s.Split(' '), StringComparer.OrdinalIgnoreCase); }

        // Order matters: the first slot with an app set that matches the file wins. The two older keys keep their names so saved settings still work.
        public static readonly Slot[] Slots = new Slot[]
        {
            new Slot { Key = "ed.audio", Label = "Audio editor", Help = "e.g. Adobe Audition (Audition.exe) or Audacity. Used for wav, mp3, ogg, flac, aac, m4a, aiff, opus.", Exts = X("wav mp3 ogg flac aac m4a aiff aif opus wma") },
            new Slot { Key = "ed.video", Label = "Video editor", Help = "e.g. Premiere Pro, DaVinci Resolve, Shotcut. Used for mp4, mov, mkv, avi, webm, wmv.", Exts = X("mp4 mov mkv avi webm wmv m4v flv mpg mpeg") },
            new Slot { Key = "ops.editorImage", Label = "Image editor", Help = "e.g. Photoshop.exe, Krita, GIMP, Paint.NET. Used for png, jpg, bmp, gif, tga, psd, webp, tif.", Exts = X("png jpg jpeg bmp gif tga psd webp tif tiff ico dds exr hdr") },
            new Slot { Key = "ed.vector", Label = "Vector / design editor", Help = "e.g. Illustrator, Inkscape, Affinity Designer. Used for svg, ai, eps.", Exts = X("svg ai eps") },
            new Slot { Key = "ed.3d", Label = "3D editor", Help = "e.g. blender.exe. Used for blend, fbx, obj, gltf, glb, dae.", Exts = X("blend fbx obj gltf glb dae stl 3ds") },
            new Slot { Key = "ed.dotnet", Label = "C# / C++ / Visual Studio", Help = "e.g. devenv.exe (Visual Studio) or Rider. Used for cs, cpp, h, sln, csproj, vcxproj.", Exts = X("cs cpp c h hpp sln csproj vcxproj vb xaml") },
            new Slot { Key = "ed.unity", Label = "Unity / game assets text editor", Help = "e.g. Rider or VS Code. Used for shader, hlsl, cginc, compute, unity, prefab, asmdef, uss, uxml.", Exts = X("shader hlsl cginc compute glsl unity prefab asmdef uss uxml mat anim controller") },
            new Slot { Key = "ed.python", Label = "Python / notebooks", Help = "e.g. PyCharm, Spyder, Jupyter launcher. Used for py, pyw, ipynb.", Exts = X("py pyw ipynb") },
            new Slot { Key = "ed.web", Label = "Web (HTML / JS / TS / CSS)", Help = "e.g. WebStorm, VS Code. Used for html, css, js, ts, jsx, tsx, vue, php.", Exts = X("html htm css scss js mjs ts jsx tsx vue php") },
            new Slot { Key = "ed.config", Label = "Config / data text editor", Help = "e.g. Notepad++, Sublime Text. Used for json, xml, yaml, toml, ini, csv, md, txt, log.", Exts = X("json xml yaml yml toml ini cfg conf csv tsv md txt log env") },
            new Slot { Key = "ed.script", Label = "Shell / PowerShell / batch", Help = "e.g. PowerShell ISE, VS Code. Used for ps1, sh, bat, cmd, psm1.", Exts = X("ps1 psm1 sh bash bat cmd") },
            new Slot { Key = "ed.sql", Label = "Database / SQL", Help = "e.g. DB Browser for SQLite, DBeaver, SSMS. Used for sql, db, sqlite, sqlite3.", Exts = X("sql db sqlite sqlite3 mdb") },
            new Slot { Key = "ed.hex", Label = "Hex / binary", Help = "e.g. HxD. Used for bin, dat, dll, exe, pak.", Exts = X("bin dat dll exe pak so obj o lib") },
            new Slot { Key = "ed.doc", Label = "Documents / PDF", Help = "e.g. Acrobat, Word, SumatraPDF. Used for pdf, doc, docx, rtf, odt.", Exts = X("pdf doc docx rtf odt") },
            new Slot { Key = "ops.editorCode", Label = "Everything else (general code editor)", Help = "e.g. C:\\Users\\you\\AppData\\Local\\Programs\\Microsoft VS Code\\Code.exe \u2014 used for any file no other app above is set for.", Exts = null },
        };

        /// <summary>The editor to offer for this file extension, or null. Specific kinds first, then the general editor.</summary>
        public static string For(string ext)
        {
            if (ext == null) ext = "";
            foreach (Slot s in Slots)
            {
                if (s.Exts != null && !s.Exts.Contains(ext)) continue;
                string p = S.Get(s.Key, "");
                if (p.Length > 0 && File.Exists(p)) return p;
            }
            return null;
        }
    }
}
