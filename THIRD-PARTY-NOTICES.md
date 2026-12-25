# Third-party notices

Good Family is licensed under the GNU Affero General Public License v3.0 (see `LICENSE`). Copyright © 2026 Phillip Fisher.

The app includes these components, with versions pinned in `Directory.Packages.props`:

| Component | Version | License | Copyright |
|---|---|---|---|
| .NET runtime and libraries | 11.0 | MIT | © .NET Foundation and Contributors |
| .NET MAUI | 11.0.20 | MIT | © .NET Foundation and Contributors |
| Microsoft.Data.Sqlite | 11.0.1 | MIT | © Microsoft Corporation |
| SQLitePCLRaw | as resolved | Apache 2.0 | © SourceGear, LLC |
| SQLite | bundled | Public domain | |
| SkiaSharp, SkiaSharp.Views.Maui.Controls | 4.159.0 | MIT | © Microsoft Corporation, © Xamarin Inc. |
| Skia and its bundled libraries | bundled | BSD 3-Clause and other permissive licenses | © Google LLC and respective authors |
| AndroidX and Material (Android) | as resolved by MAUI | Apache 2.0 | © The Android Open Source Project, Google LLC |
| Windows App SDK (Windows) | as resolved by MAUI | Microsoft license terms | © Microsoft Corporation |

Used only for tests and tools, not shipped: xUnit v3, Microsoft.Extensions.TimeProvider.Testing, Svg.Skia, SkiaSharp.NativeAssets.Linux.NoDependencies.

## Original assets

| Asset | Origin | Status |
|---|---|---|
| `art/avatars/*.svg` (32 avatars) and the PNG files rendered from them by `tools/RenderArt` | Drawn as SVG for this project by Claude Code, December 2026 | In test builds; not formally approved |
| `src/Good.Family.App/Resources/AppIcon`, `Resources/Splash` | Copied unchanged from [Good.Games](https://github.com/phillipfisher/Good.Games) `34ac672`, `assets/icons/candidates/good-family/appicon.svg` and `appiconfg.svg` | Chosen by the owner on 24 December 2026 |

No third-party art, fonts or sounds are bundled.
