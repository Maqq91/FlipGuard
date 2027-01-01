# Third-party notices

FlipGuard itself is under the MIT License, see `LICENSE`. It contains and uses the work of others, listed here.

## Inside the release

Packages that bring their own license files have them in the `licenses` folder of the release, including the notices of the components they contain.

| Component | Used for | License | Copyright |
| --- | --- | --- | --- |
| [PresentMon](https://github.com/GameTechDev/PresentMon) 2.6.1, unmodified, in `tools` | Measures frames | MIT | 2017-2024 Intel Corporation |
| [.NET](https://github.com/dotnet/runtime) 10 | Runtime | MIT | .NET Foundation and Contributors |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) 12 | User interface | MIT | 2013-2026 The AvaloniaUI Project |
| [SkiaSharp and HarfBuzzSharp](https://github.com/mono/SkiaSharp) | Drawing and text | MIT | 2015-2016 Xamarin, Inc., 2017-2018 Microsoft Corporation |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | View models | MIT | .NET Foundation and Contributors |
| [TraceEvent](https://github.com/microsoft/perfview) and [Microsoft.Diagnostics.NETCore.Client](https://github.com/dotnet/diagnostics) | Windows event tracing | MIT | Microsoft Corporation |
| Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Logging.Abstractions | Needed by TraceEvent | MIT | .NET Foundation and Contributors |
| [MicroCom.Runtime](https://github.com/kekekeks/MicroCom) | Needed by Avalonia | MIT | 2021 Nikita Tsukanov |
| [Tmds.DBus.Protocol](https://github.com/tmds/Tmds.DBus) | Needed by Avalonia | MIT | Tom Deseyn |
| [NVAPI](https://github.com/NVIDIA/nvapi) | Function ids and one structure layout | MIT | 2019-2026 NVIDIA CORPORATION & AFFILIATES |
| [Barlow](https://github.com/jpt/barlow) | Typeface | SIL Open Font License 1.1, see `licenses/Barlow` | 2017 The Barlow Project Authors |

## Only in the source code

| Component | Used for | License | Copyright |
| --- | --- | --- | --- |
| PresentMon | Three trace files in `tests/FlipGuard.Tests/Fixtures` | MIT | 2017-2024 Intel Corporation |
| [CsWin32](https://github.com/microsoft/CsWin32) | Generates Win32 signatures while building | MIT | Microsoft Corporation |
| [xUnit.net](https://github.com/xunit/xunit) | Tests | Apache 2.0 | .NET Foundation and Contributors |

## MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
