# Third-party notices

## Tabler Icons 3.51.0

CrabDesk draws its interface and desktop icons with
[Tabler Icons](https://github.com/tabler/tabler-icons), shipped as the bundled
`tabler-icons.ttf` webfont. CrabDesk's own commands stay monochrome; third-party
brand logos may keep their official colors when they identify a content source
(media players, cloud drives, AI services) and are the responsibility of the
feature that embeds them.

MIT License. Copyright (c) 2020-2026 Paweł Kuna.
The complete license is included in
[licenses/Tabler-Icons-LICENSE.txt](licenses/Tabler-Icons-LICENSE.txt).

Regenerate the font and glyph tables with `node tools/generate-tabler-icons.mjs`
(verified by `--check`).

## Microsoft.Diagnostics.Tracing.TraceEvent 3.2.8

Network process ranking uses Microsoft's TraceEvent library from
[PerfView](https://github.com/microsoft/perfview) to read Windows ETW TCP/UDP events.

MIT License. Copyright (c) .NET Foundation and Contributors.
The complete license is included in [licenses/TraceEvent-LICENSE.txt](licenses/TraceEvent-LICENSE.txt).

Its dependency Microsoft.Diagnostics.NETCore.Client 0.2.510501 is provided by
[dotnet/diagnostics](https://github.com/dotnet/diagnostics) under the MIT License,
Copyright (c) .NET Foundation and Contributors.

## Microsoft.Graphics.Win2D 1.4.0

The optional acrylic comparison tool uses [Win2D](https://github.com/microsoft/Win2D)
by Microsoft when built with `CompareWin2D=true`. The application uses the system compositor.

Package license information: [Microsoft Software License Terms](http://www.microsoft.com/web/webpi/eula/eula_win2d_10012014.htm),
as identified by the NuGet package metadata.

## lunar-csharp 1.6.8

Chinese lunar calendar, festivals and solar term calculations use
[lunar-csharp](https://github.com/6tail/lunar-csharp).

MIT License

Copyright (c) 2022 6tail

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## Lyricify.Lyrics.Helper 0.2.1

Desktop lyrics use [Lyricify Lyrics Helper](https://github.com/WXRIW/Lyricify-Lyrics-Helper)
for online lyric sources and synchronized lyric formats.

Copyright 2023 XY Wang, WXRIW

Apache License, Version 2.0. The complete upstream license is included in
[licenses/Lyricify-Lyrics-Helper-LICENSE.txt](licenses/Lyricify-Lyrics-Helper-LICENSE.txt).
It was retrieved from the source revision identified by the NuGet package:
`77e7acbcabb14502924fa1d74fa9d8a3a928c59f`.

The following dependencies are included with this component.

### Newtonsoft.Json 13.0.3

Source: [Json.NET](https://github.com/JamesNK/Newtonsoft.Json).

MIT License. The complete license, including its copyright notice, is copied
from the NuGet package's `LICENSE.md` to
[licenses/Newtonsoft-Json-LICENSE.txt](licenses/Newtonsoft-Json-LICENSE.txt).

### SharpZipLib 1.4.2

Source: [SharpZipLib](https://github.com/icsharpcode/SharpZipLib).

MIT License. The complete upstream license, including its copyright notice, is
included in [licenses/SharpZipLib-LICENSE.txt](licenses/SharpZipLib-LICENSE.txt).
It was retrieved from the source revision identified by the NuGet package:
`33f64eb0f28cdd2b084cb822fcc224c7c5aba553`.
