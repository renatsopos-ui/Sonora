# Third-party notices

The Sonora application code is distributed under the MIT license. The dependency versions are recorded in the per-project NuGet lock files.

- [NAudio](https://github.com/naudio/NAudio), MIT. Core and WASAPI 2.2.1, © Mark Heath 2023. Core.VST/Vendor contains the hosting portion of [NAudio.Vst3 v3.4.0](https://github.com/naudio/NAudio/tree/v3.4.0/src/NAudio.Vst3), © 2008–2026 Mark Heath. The optional sample providers and MIDI instrument adapter are omitted. The .NET 8 port replaces System.Threading.Lock with a dedicated object and two newer Convert.FromHexString overloads with the array-based API. See Core.VST/Vendor/LICENSE in the source or Assets/LICENSE in the binary distribution.
- VST is a registered trademark of Steinberg Media Technologies GmbH. No Steinberg SDK binaries, third-party plug-ins, microphone measurements or product logos are included.
- VB-CABLE by VB-Audio, [www.vb-cable.com](https://www.vb-cable.com/), is donationware. Contributions are welcome. The original Pack 46 archive is distributed unchanged under [VB-Audio's separate terms](https://vb-audio.com/Services/licensing.htm). Its contents are excluded from the Sonora MIT license. Review the enclosed readme.txt before installation and consult the publisher regarding professional use and redistribution.
- [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono), SIL OFL 1.1. See Assets/Fonts/OFL.txt in source or Assets/OFL.txt in the binary distribution.
- [Helix Toolkit](https://github.com/helix-toolkit/helix-toolkit) 3.1.2, MIT. See Assets/Licenses/HelixToolkit.txt.
- [SharpDX](https://github.com/sharpdx/SharpDX) 4.2.0, Copyright (c) 2010–2016 Alexandre Mutel. [Cyotek BitmapFont](https://github.com/cyotek/Cyotek.Drawing.BitmapFont) 2.0.4, Copyright © 2012–2022 Cyotek Ltd. All rights reserved. Both are distributed under the MIT terms below.
- .NET, Windows Desktop and CommunityToolkit license texts and notices are under Assets/Licenses.
- The FIFINE action uses [ws](https://github.com/websockets/ws) 8.23.4 under MIT. Its license is included in the plug-in at plugin/vendor/ws/LICENSE.
- The Windows installer is built with [Inno Setup](https://jrsoftware.org/), © 1997–2026 Jordan Russell, portions © 2000–2026 Martijn Laan.

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
