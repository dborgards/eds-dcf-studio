# Third-party notices

EdsDcf Studio itself is licensed under the [MIT License](LICENSE). It contains no third-party
source code: everything it builds on is resolved from nuget.org at build time and keeps its own
license. The one exception is the monospaced typeface, whose font files are in the repository.

This file lists those dependencies so that anyone using or redistributing a release knows what is
inside the executable. It is informational — each package carries its own license metadata, which
is what governs. The machine-readable counterpart is the CycloneDX SBOM attached to every release.

## Shipped with the application

A release is a self-contained single-file executable. It contains the application, the .NET
runtime, and the packages below.

| Component | License | Notes |
| --- | --- | --- |
| [EdsDcfNet](https://github.com/dborgards/eds-dcf-net) | MIT | Reads, writes and validates EDS, DCF, XDD and XDC. The maintainer's own library. |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) (`Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent` and their platform packages) | MIT | UI framework. |
| [Inter](https://github.com/rsms/inter) (via `Avalonia.Fonts.Inter`) | SIL Open Font License 1.1 | UI typeface, embedded as font files. |
| [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono) (the variant without ligatures, "JetBrains Mono NL", version 2.304) | SIL Open Font License 1.1 | Monospaced typeface for indices and values, embedded as font files from `src/EdsDcfStudio.App/Assets/Fonts`; the license text is `OFL.txt` beside them. Copyright 2020 The JetBrains Mono Project Authors. |
| [SkiaSharp](https://github.com/mono/SkiaSharp) and its native assets | MIT (bindings), BSD-3-Clause (Skia) | 2D rendering. |
| [HarfBuzzSharp](https://github.com/mono/SkiaSharp) and its native assets | MIT (bindings), MIT-style "Old MIT" (HarfBuzz) | Text shaping. |
| [ANGLE](https://github.com/google/angle) (via `Avalonia.Angle.Windows.Natives`, Windows only) | BSD-3-Clause | OpenGL ES on Direct3D. |
| [MicroCom.Runtime](https://github.com/kekekeks/MicroCom) | MIT | COM interop used by Avalonia. |
| [Tmds.DBus.Protocol](https://github.com/tmds/Tmds.DBus) (Linux only) | MIT | D-Bus access used by Avalonia. |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | MIT | MVVM source generators and base types. |
| [Lucide](https://lucide.dev) icons | ISC | The outlines of the line icons in `src/EdsDcfStudio.App/Styles/Icons.axaml` are derived from the Lucide icon set. Copyright (c) for portions of Lucide are held by Cole Bemis 2013-2022 as part of Feather (MIT); all other copyright (c) for Lucide are held by Lucide Contributors 2022. |
| [Microsoft.Extensions.DependencyInjection](https://github.com/dotnet/runtime) | MIT | Dependency injection container. |
| [.NET runtime](https://github.com/dotnet/runtime) | MIT | Bundled, because releases are self-contained. Its own third-party notices apply: <https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT> |

The folder `Licenses` of a download (on macOS inside the application, on Linux in the AppImage under
`usr/share/doc/eds-dcf-studio`) has the license and notice files as the packages carry them, among them the
notices of the libraries that Skia, HarfBuzz and the .NET runtime contain, and the licenses of the two
typefaces. The texts of what brings no such file are [below](#license-texts).

## Data

| What | Source | Note |
| --- | --- | --- |
| List of CANopen vendor-IDs (`canopen-vendor-id.json`) | CAN in Automation e. V., <https://can-cia.org/services/canopen-vendor-id> | A copy ships inside the application, to show the holder's name beside a vendor number. It is CiA's list as published, with the day the copy was taken; CiA states no licence terms for it. The application never fetches it. |
| Import profiles of CANopen parsers and vendor tools (`profiles.json`, `vendor-profiles.json`) | canopen-interop, <https://github.com/busandtrace/canopen-interop> | MIT. Copyright (c) 2026 Dietmar Borgards. A copy ships inside the application, for the target compatibility of an EDS or DCF; the license text is `src/EdsDcfStudio.Core/canopen-interop.LICENSE` and is embedded beside it. The application never fetches it. |

## Windows installer

The installer and its uninstaller are made with [Inno Setup](https://jrsoftware.org/isinfo.php), Copyright (C)
1997-2026 Jordan Russell, portions Copyright (C) 2000-2026 Martijn Laan (Inno Setup License).

## Build- and test-only dependencies

These never reach a user's machine.

| Package | License |
| --- | --- |
| [xunit.v3](https://github.com/xunit/xunit), xunit.runner.visualstudio | Apache-2.0 |
| [Microsoft.NET.Test.Sdk](https://github.com/microsoft/vstest) | MIT |
| [AwesomeAssertions](https://github.com/AwesomeAssertions/AwesomeAssertions) | Apache-2.0 |
| [Avalonia.Headless.XUnit](https://github.com/AvaloniaUI/Avalonia) | MIT |
| [coverlet.collector](https://github.com/coverlet-coverage/coverlet) | MIT |
| [GitVersion](https://github.com/GitTools/GitVersion) (`gitversion.tool`, a local dotnet tool) | MIT |
| [CycloneDX for .NET](https://github.com/CycloneDX/cyclonedx-dotnet) (`CycloneDX`, a local dotnet tool) | Apache-2.0 |
| [semantic-release](https://github.com/semantic-release/semantic-release) and plugins | MIT |

> AwesomeAssertions is used instead of FluentAssertions on purpose: from 8.0.0 FluentAssertions is
> published under the Xceed commercial license.

## License texts

### MIT License

Avalonia: Copyright 2013-2026 © The AvaloniaUI Project.
MicroCom.Runtime: Copyright 2021 © Nikita Tsukanov.
Tmds.DBus.Protocol: Tom Deseyn.
canopen-interop: Copyright (c) 2026 Dietmar Borgards.

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
> associated documentation files (the "Software"), to deal in the Software without restriction, including
> without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
> copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the
> following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial
> portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT
> LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO
> EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN
> AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE
> OR OTHER DEALINGS IN THE SOFTWARE.

### ISC License

Lucide, with the copyright notice in the table above.

> Permission to use, copy, modify, and/or distribute this software for any purpose with or without fee is
> hereby granted, provided that the above copyright notice and this permission notice appear in all copies.
>
> THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH REGARD TO THIS SOFTWARE
> INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
> ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE,
> DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF OR IN
> CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.

## Names and trademarks

CANopen® and CiA® are registered trademarks of CAN in Automation e. V. EdsDcf Studio is an
independent open-source project; it is not affiliated with, endorsed by, or certified by CAN in
Automation. The names are used here only to say which file formats the application handles.
