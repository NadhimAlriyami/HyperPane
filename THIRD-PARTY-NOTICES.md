# Third-party notices

HyperPane itself is MIT-licensed (see `LICENSE.txt`). It uses or bundles the following. Check each licence before redistributing.

| Component | Used for | Licence |
|---|---|---|
| Microsoft Edge WebView2 (`Microsoft.Web.WebView2.*.dll`, `WebView2Loader.dll`) | Web tabs and the 3D Quick Look preview | Microsoft licence, see `WebView2-LICENSE.txt` |
| three.js (r187, bundled and minified in `web3d/app.js`) with its OrbitControls, GLTFLoader, FBXLoader and OBJLoader | 3D preview | MIT, Copyright (c) three.js authors |
| HDRI lighting maps in `web3d/hdri` (`ferndale_studio_04_1k.hdr`, `monochrome_studio_02_1k.hdr`) | 3D preview lighting | Believed to be from Poly Haven (CC0). Please confirm the source before release. |
| FFmpeg (not bundled; the user points HyperPane at their own `ffmpeg.exe`) | Optional video/audio preview, optimizing, joining | LGPL or GPL, depending on the build the user installs. If you ever ship `ffmpeg.exe` with HyperPane, you must include its licence text and offer its source. |
| SQLite (`winsqlite3.dll`) | Index and tags | Part of Windows, not redistributed |
