// HyperPane - Designed by Nadhim Al.riyami
// Built-in coloured file-type icons: one small vector glyph per kind of file, tinted per extension.
// To add a type: put the extension in a T(...) line below ("ext" or "ext=#RRGGBB"). Glyphs are WPF path data on a 16 x 16 box.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace HyperPane
{
    static class ExtIcons
    {
        static readonly Dictionary<string, string> glyphs = new Dictionary<string, string>();
        static readonly Dictionary<string, string[]> map = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        const string DefaultColor = "#9AA4B2";

        public static bool Enabled { get { return S.B("view.extIcons", true); } }
        public static int Count { get { return map.Count; } }

        static void T(string kind, string color, string exts)
        {
            foreach (string raw in exts.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = raw.IndexOf('=');
                if (i < 0) map[raw] = new[] { kind, color };
                else map[raw.Substring(0, i)] = new[] { kind, raw.Substring(i + 1) };
            }
        }

        static ExtIcons()
        {
            glyphs["file"] = "F1 M3,1 H10 L13,4 V15 H3 Z";
            glyphs["doc"] = "F0 M3,1 H10 L13,4 V15 H3 Z M5,6 H11 V7.2 H5 Z M5,8.6 H11 V9.8 H5 Z M5,11.2 H9 V12.4 H5 Z";
            glyphs["image"] = "F0 M1,2 H15 V14 H1 Z M2.5,3.5 H13.5 V9.5 L11,7 L8.5,9.5 L6,6 L2.5,10 Z M9.4,5.5 A1.1,1.1 0 1 0 11.6,5.5 A1.1,1.1 0 1 0 9.4,5.5 Z";
            glyphs["vector"] = "F1 M1.5,9 H7 V14.5 H1.5 Z M11.5,8.5 A3,3 0 1 0 11.5,14.5 A3,3 0 1 0 11.5,8.5 Z M8,1.5 L11.5,7 H4.5 Z";
            glyphs["video"] = "F0 M1,3 H15 V13 H1 Z M6.5,5.5 V10.5 L11,8 Z";
            glyphs["audio"] = "F1 M6,2.5 L13,1.5 V10.5 A2.2,1.8 0 1 1 11.5,8.9 V4.3 L7.5,4.9 V12 A2.2,1.8 0 1 1 6,10.4 Z";
            glyphs["code"] = "F1 M5.5,3.5 L6.6,4.6 L3.2,8 L6.6,11.4 L5.5,12.5 L1,8 Z M10.5,3.5 L15,8 L10.5,12.5 L9.4,11.4 L12.8,8 L9.4,4.6 Z";
            glyphs["script"] = "F0 M1,2 H15 V14 H1 Z M3,5 L4,4.2 L7.2,7.5 L4,10.8 L3,10 L5.4,7.5 Z M8,10 H12.5 V11.2 H8 Z";
            glyphs["archive"] = "F0 M2,2 H14 V14 H2 Z M7,2 H9 V4 H7 Z M7,5 H9 V7 H7 Z M7,8 H9 V11 H7 Z";
            glyphs["model"] = "F1 M8,1.2 L14,4.4 L8,7.6 L2,4.4 Z|F1 M1.5,5.6 L7.4,8.7 V14.8 L1.5,11.6 Z|F1 M14.5,5.6 V11.6 L8.6,14.8 V8.7 Z";
            glyphs["font"] = "F0 M6.6,2 H9.4 L14,14 H11.6 L10.7,11.4 H5.3 L4.4,14 H2 Z M8,5 L6.1,9.4 H9.9 Z";
            glyphs["sheet"] = "F0 M1.5,2 H14.5 V14 H1.5 Z M3,5.5 H6 V8 H3 Z M7.2,5.5 H13 V8 H7.2 Z M3,9.2 H6 V12.5 H3 Z M7.2,9.2 H13 V12.5 H7.2 Z";
            glyphs["slides"] = "F1 M1,2 H15 V11 H9 V13 H11.5 V14.2 H4.5 V13 H7 V11 H1 Z";
            glyphs["db"] = "F1 M2.5,4 A5.5,2.2 0 1 1 13.5,4 A5.5,2.2 0 1 1 2.5,4 Z|F1 M2.5,6 A5.5,2.2 0 0 0 13.5,6 V8.3 A5.5,2.2 0 0 1 2.5,8.3 Z|F1 M2.5,10.2 A5.5,2.2 0 0 0 13.5,10.2 V12 A5.5,2.2 0 0 1 2.5,12 Z";
            glyphs["binary"] = "F0 M4,1 H5.5 V3 H7.2 V1 H8.8 V3 H10.5 V1 H12 V3 H13 V4 H15 V5.5 H13 V7.2 H15 V8.8 H13 V10.5 H15 V12 H13 V13 H12 V15 H10.5 V13 H8.8 V15 H7.2 V13 H5.5 V15 H4 V13 H3 V12 H1 V10.5 H3 V8.8 H1 V7.2 H3 V5.5 H1 V4 H3 V3 H4 Z M5.5,5.5 H10.5 V10.5 H5.5 Z";
            glyphs["config"] = "F1 M1,3.4 H9 V2 H11 V3.4 H15 V4.6 H11 V6 H9 V4.6 H1 Z|F1 M1,7.4 H4 V6 H6 V7.4 H15 V8.6 H6 V10 H4 V8.6 H1 Z|F1 M1,11.4 H10 V10 H12 V11.4 H15 V12.6 H12 V14 H10 V12.6 H1 Z";
            glyphs["web"] = "F0 M8,1 A7,7 0 1 0 8,15 A7,7 0 1 0 8,1 Z M8,2.4 A5.6,5.6 0 1 0 8,13.6 A5.6,5.6 0 1 0 8,2.4 Z|F0 M8,1.5 A3.2,6.5 0 1 0 8,14.5 A3.2,6.5 0 1 0 8,1.5 Z M8,2.9 A2,5.1 0 1 0 8,13.1 A2,5.1 0 1 0 8,2.9 Z|F1 M1.8,7.4 H14.2 V8.6 H1.8 Z";
            glyphs["disc"] = "F0 M8,1 A7,7 0 1 0 8,15 A7,7 0 1 0 8,1 Z M8,6 A2,2 0 1 0 8,10 A2,2 0 1 0 8,6 Z";
            glyphs["lock"] = "F0 M4.5,7 V5 A3.5,3.5 0 0 1 11.5,5 V7 H13 V14.5 H3 V7 Z M6,7 H10 V5 A2,2 0 0 0 6,5 Z";
            glyphs["download"] = "F1 M6.5,1.5 H9.5 V7.5 H12.5 L8,12.5 L3.5,7.5 H6.5 Z|F1 M2,13.5 H14 V15 H2 Z";

            T("image", "#4FC3F7", "png jpg jpeg jfif jpe bmp gif=#F06292 tif tiff webp=#4DD0E1 heic heif avif ico cur tga=#81C784 dds=#81C784 exr=#FFB74D hdr=#FFB74D ktx ktx2 pvr raw cr2 cr3 nef arw dng orf rw2 psd=#31A8FF psb=#31A8FF xcf=#A1887F kra=#F48FB1 clip=#90CAF9 sai ora pdn spp=#E0503C sbs=#E0503C sbsar=#E0503C spsm=#E0503C tx pcx ppm pgm pbm icns jxl jp2");
            T("vector", "#FFB13B", "svg svgz ai=#FF9A00 eps=#FF9A00 cdr=#7CB342 emf wmf fig=#A259FF sketch=#FDB300 xd=#FF61F6 afdesign=#3B9BEA afphoto=#7E4DD2 indd=#FF3366 dwg=#EF5350 dxf=#EF5350 vsd=#5C7BD9 vsdx=#5C7BD9 drawio=#F08705");
            T("video", "#BA68C8", "mp4 m4v mov=#9575CD wmv avi mkv=#7986CB webm=#66BB6A mpg mpeg flv f4v 3gp 3g2 mts m2ts vob ogv mxf rm rmvb asf divx prproj=#9999FF aep=#9999FF veg drp=#FF7043 kdenlive mlt");
            T("audio", "#26C6DA", "mp3 wav=#4DB6AC ogg=#FF8A65 oga flac=#AED581 m4a aac wma opus aiff aif ape alac amr mid=#F06292 midi=#F06292 mka ac3 dts caf au ra wv bnk=#78909C wem=#78909C fsb=#78909C flp=#FFA726 als=#B0BEC5 ptx rpp=#66BB6A cue m3u m3u8 pls sf2 xm mod=#26A69A it s3m");
            T("model", "#FF8A50", "blend=#F5792A blend1=#B26A3C fbx=#C77DFF obj=#90A4AE gltf=#8BC34A glb=#8BC34A stl=#4DB6AC dae 3ds max=#26A69A ma=#26A69A mb=#26A69A c4d=#5C6BC0 ztl=#EF5350 zpr=#EF5350 zbr=#EF5350 usd=#42A5F5 usda=#42A5F5 usdc=#42A5F5 usdz=#42A5F5 abc ply x3d lwo lxo skp=#E53935 3mf step stp iges igs vrm=#F06292 pmx pmd bvh=#B0BEC5 hip=#FF7043 hda=#FF7043 vdb mdl unity=#B0BEC5 prefab=#4FC3F7 unitypackage=#B0BEC5 uasset=#90A4AE umap=#90A4AE uproject=#90A4AE tscn=#478CBF scn=#478CBF");
            T("code", "#64B5F6", "cs=#9B6CD6 c=#5C9DD5 h=#A074C4 cpp=#5C9DD5 cc=#5C9DD5 cxx=#5C9DD5 hpp=#A074C4 hxx=#A074C4 java=#E76F00 kt=#A97BFF kts=#A97BFF swift=#F05138 m=#8E8E93 mm=#8E8E93 go=#00ADD8 rs=#DEA584 py=#4B8BBE pyw=#4B8BBE pyi=#4B8BBE ipynb=#F37626 rb=#CC342D php=#8892BF js=#F0DB4F mjs=#F0DB4F cjs=#F0DB4F jsx=#61DAFB ts=#3178C6 tsx=#61DAFB vue=#42B883 svelte=#FF3E00 dart=#40C4FF lua=#5C6BC0 r=#4F8EDB jl=#9558B2 scala=#DC322F hs=#8F6FBF ex=#9B6CD6 exs=#9B6CD6 erl=#B83998 clj=#63B132 fs=#378BBA fsx=#378BBA vb=#68A0D8 pas=#E3B341 asm=#90A4AE s=#90A4AE zig=#F7A41D nim=#FFE953 d=#B03931 pl=#6C7EC9 pm=#6C7EC9 tcl gd=#478CBF shader=#B388FF hlsl=#B388FF glsl=#B388FF cginc=#B388FF compute=#B388FF vert=#B388FF frag=#B388FF fx=#B388FF shadergraph=#B388FF shadersubgraph=#B388FF usf=#B388FF ush=#B388FF wgsl=#B388FF asmdef=#B0BEC5 sln=#9B6CD6 csproj=#9B6CD6 vcxproj=#9B6CD6 proj=#9B6CD6 gradle=#7CB342 cmake=#7CB342 make=#7CB342 mk=#7CB342 patch=#FFB74D diff=#FFB74D");
            T("script", "#8BC34A", "bat cmd ps1=#5391FE psm1=#5391FE psd1=#5391FE sh=#4EAA25 bash=#4EAA25 zsh=#4EAA25 fish=#4EAA25 vbs=#68A0D8 wsf ahk=#66BB6A awk sed reg=#4FC3F7 scpt applescript command");
            T("web", "#FF7043", "html htm xhtml mhtml mht css=#42A5F5 scss=#CF649A sass=#CF649A less=#5C7CBA styl asp=#68A0D8 aspx=#68A0D8 jsp=#E76F00 ejs hbs pug twig razor=#9B6CD6 cshtml=#9B6CD6 webmanifest wasm=#654FF0 url webloc");
            T("config", "#FFCA28", "json json5=#FFCA28 jsonc jsonl ndjson xml=#FF8A65 xsd=#FF8A65 xsl=#FF8A65 xslt=#FF8A65 xaml=#4FC3F7 yaml=#EF5350 yml=#EF5350 toml=#B0855A ini=#B0BEC5 cfg=#B0BEC5 conf=#B0BEC5 config=#B0BEC5 properties=#B0BEC5 env=#ECD53F editorconfig gitignore=#F4511E gitattributes=#F4511E gitmodules=#F4511E meta=#78909C plist=#B0BEC5 manifest=#B0BEC5 inf=#B0BEC5 iss=#B0BEC5 lock=#78909C asset=#B0BEC5 mat=#4DD0E1 physicmaterial=#4DD0E1 anim=#F06292 controller=#F06292 mask=#F06292 preset=#B0BEC5 uplugin=#90A4AE tres=#478CBF godot=#478CBF import=#78909C");
            T("doc", "#B0BEC5", "txt text log=#78909C md=#42A5F5 markdown=#42A5F5 mdx=#42A5F5 rst=#42A5F5 rtf=#7986CB doc=#2B7CD3 docx=#2B7CD3 docm=#2B7CD3 dot=#2B7CD3 dotx=#2B7CD3 odt=#4FA3E0 pages=#FF9500 pdf=#EF5350 xps=#EF5350 epub=#8BC34A mobi=#8BC34A azw=#8BC34A azw3=#8BC34A fb2=#8BC34A djvu=#8BC34A cbz=#FFB74D cbr=#FFB74D tex=#3D9970 bib=#3D9970 srt=#CE93D8 ass=#CE93D8 ssa=#CE93D8 vtt=#CE93D8 sub=#CE93D8 nfo=#78909C readme license=#FFD54F lic=#FFD54F me one=#80397B wps wpd chm=#FFD54F hlp=#FFD54F");
            T("sheet", "#33C481", "xls xlsx xlsm xlsb xlt xltx ods numbers csv=#66BB6A tsv=#66BB6A tab=#66BB6A");
            T("slides", "#FF8F6B", "ppt pptx pptm pps ppsx pot potx odp key=#42A5F5");
            T("db", "#F06292", "db sqlite sqlite3 db3 sql=#FFB74D mdb=#C94F5E accdb=#C94F5E dbf mdf ldf bak=#78909C dump parquet=#4DD0E1 arrow=#4DD0E1 feather=#4DD0E1 h5=#4DD0E1 hdf5=#4DD0E1 npy=#4DD0E1 npz=#4DD0E1 pkl=#4DD0E1 pickle=#4DD0E1 dat=#90A4AE sav=#90A4AE save=#90A4AE");
            T("archive", "#FFA726", "zip rar=#AB47BC 7z=#8D6E63 tar=#A1887F gz=#A1887F tgz=#A1887F bz2=#A1887F tbz2=#A1887F xz=#A1887F txz=#A1887F zst=#A1887F lz lz4 lzma cab=#90A4AE arj z jar=#E76F00 war=#E76F00 ear=#E76F00 apk=#A4C639 aab=#A4C639 ipa=#B0BEC5 xpi nupkg=#42A5F5 whl=#4B8BBE egg=#4B8BBE deb=#D70A53 rpm=#EE0000 pkg msix=#4FC3F7 appx=#4FC3F7 vsix=#9B6CD6 pak=#90A4AE pck=#478CBF bundle=#90A4AE assets=#90A4AE resource=#90A4AE vpk=#90A4AE wad=#90A4AE");
            T("disc", "#90CAF9", "iso img=#90CAF9 bin=#90A4AE nrg mds dmg=#B0BEC5 vhd=#7986CB vhdx=#7986CB vmdk=#7986CB vdi=#7986CB qcow2=#7986CB wim=#7986CB esd=#7986CB toast ccd");
            T("binary", "#90A4AE", "dll sys=#EF9A9A drv=#EF9A9A ocx so=#A5D6A7 dylib=#B0BEC5 lib a o pdb=#78909C ilk exp class=#E76F00 pyc=#4B8BBE pyo=#4B8BBE pyd=#4B8BBE msi=#4FC3F7 msp=#4FC3F7 com scr=#EF9A9A cpl efi rom=#CE93D8 nes=#CE93D8 gba=#CE93D8 nds=#CE93D8 n64=#CE93D8 elf=#A5D6A7 hex fw uf2 safetensors=#FFB74D ckpt=#FFB74D pt=#FFB74D pth=#FFB74D onnx=#FFB74D gguf=#FFB74D tflite=#FFB74D");
            T("font", "#F48FB1", "ttf otf woff woff2 eot fon ttc pfb pfm fnt=#CE93D8 fontasset=#CE93D8");
            T("lock", "#FFD54F", "pem crt cer der pfx p12 p7b csr pub gpg pgp asc sig kdbx=#66BB6A keystore jks ovpn=#FF8A65 enc=#EF5350 aes=#EF5350 htpasswd");
            T("download", "#66BB6A", "torrent crdownload=#90A4AE part=#90A4AE partial=#90A4AE download=#90A4AE tmp=#78909C temp=#78909C old=#78909C orig=#78909C swp=#78909C cache=#78909C");
        }

        /// <summary>Icon for a file extension (no dot). Unknown types get a plain grey page. UI thread only.</summary>
        public static ImageSource For(string ext)
        {
            if (ext == null) ext = "";
            ImageSource img;
            if (cache.TryGetValue(ext, out img)) return img;
            string kind = "file", color = DefaultColor;
            string[] e;
            if (map.TryGetValue(ext, out e)) { kind = e[0]; color = e[1]; }
            try { img = Build(glyphs[kind], color); }
            catch { img = null; }
            cache[ext] = img;
            return img;
        }

        static ImageSource Build(string glyph, string color)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            b.Freeze();
            DrawingGroup g = new DrawingGroup();
            // an invisible 16 x 16 box keeps every icon the same size whatever its glyph covers
            g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
            foreach (string part in glyph.Split('|'))
                g.Children.Add(new GeometryDrawing(b, null, Geometry.Parse(part)));
            DrawingImage di = new DrawingImage(g);
            di.Freeze();
            return di;
        }
    }
}
