# TrafficOptimizer for Cities: Skylines

TrafficOptimizer is a Cities: Skylines 1 mod that collects bounded traffic measurements and presents diagnostic reports. It does not rewrite vehicle paths or claim that diagnostic indicators are physical speed or traffic-volume percentages.

## Release

**TrafficOptimizer 1.4.8 Stable**

## Installation

Copy `TrafficOptimizer.dll` into the mod's folder under the Cities: Skylines local mods directory, for example:

```text
%LOCALAPPDATA%\Colossal Order\Cities_Skylines\Addons\Mods\TrafficOptimizer\TrafficOptimizer.dll
```

Restart the game and enable TrafficOptimizer in Content Manager. Diagnostic history is stored with the city save. CSV exports are written to the user's local application data directory.

The mod uses vanilla Cities: Skylines APIs. TM:PE telemetry and the separately gated legacy lane-connection option are available only when a compatible TM:PE API is present. Automatic lane-connection changes are disabled unless explicitly enabled in the mod settings.

## Build

The project targets .NET Framework 4.7.2 and requires the Cities: Skylines 1 managed assemblies. The project defaults to the standard 32-bit Steam installation path. For a different game installation, provide the `CitiesManagedDir` MSBuild property:

```powershell
$managed = "C:\Program Files (x86)\Steam\steamapps\common\Cities_Skylines\Cities_Data\Managed"
dotnet build .\TrafficOptimizer.csproj --configuration Release "-p:CitiesManagedDir=$managed"
```

The test harness is in `Tests\TrafficOptimizer.Tests.csproj` and can be run with:

```powershell
dotnet run --project .\Tests\TrafficOptimizer.Tests.csproj --configuration Release
```

## Documentation

- [Technical analysis](docs/TECHNICAL_ANALYSIS.md)
- [Optimization roadmap](docs/OPTIMIZATION_ROADMAP.md)
- [Changelog](CHANGELOG.md)

## License

TrafficOptimizer is distributed under the [MIT License](LICENSE).
