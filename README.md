# DeskitoFlow.Formats.Mpp

Pure C# (.NET 10) read-only parser for Microsoft Project `.mpp` files (MPP14 format, saved by 2010 and later versions).

Maintained for **[Deskito Flow](https://www.deskito.app/en/flow)** — an offline project planner for Android, Windows and browser ([github.com/deskitoapp/flow](https://github.com/deskitoapp/flow)).

## License

- **GNU Lesser General Public License v2.1 or later** ([`LICENSE`](./LICENSE))
- Distributed as a separate, replaceable assembly (`DeskitoFlow.Formats.Mpp.dll`).
- Derived from [MPXJ](https://github.com/joniles/mpxj) (LGPL-2.1-or-later) via [mpxrust](https://github.com/jj-p-p/mpxrust), [zaf-mpp](https://github.com/zenith-consulting-services/zaf-mpp) and [mppgo](https://github.com/TinToSer/mppgo); uses [OpenMcdf](https://github.com/ironfede/openmcdf) (MPL-2.0). See [`NOTICE.md`](./NOTICE.md) for full attribution.

## Usage

``csharp
using DeskitoFlow.Formats.Mpp;

MppProject project = MppReader.Read(File.ReadAllBytes("plan.mpp"));
Console.WriteLine($"Tasks: {project.Tasks.Count}");
``

## Build

``bash
dotnet build DeskitoFlow.Formats.Mpp.csproj -c Release
``
