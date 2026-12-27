# TrafficOptimizer

TrafficOptimizer is a **Cities: Skylines I** mod for collecting traffic
measurements and reviewing diagnostic reports. The current stable release is
**1.4.8**.

[![Latest release](https://img.shields.io/github/v/release/alexnozdrin130813-spec/TrafficOptimizer-CitiesSkylines?display_name=tag&label=latest%20release)](https://github.com/alexnozdrin130813-spec/TrafficOptimizer-CitiesSkylines/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![Cities: Skylines I](https://img.shields.io/badge/Cities%3A%20Skylines-I-blue)](https://store.steampowered.com/app/255710/Cities_Skylines/)

> **Diagnostics, not automatic traffic control.** TrafficOptimizer reports
> traffic indicators and potential issues; it does not reroute vehicles or
> modify `VehicleAI`. Diagnostic candidates are not guarantees of improved
> traffic. Automatic network interventions are disabled by default.

## Features

- Collects bounded traffic snapshots and analyzes persistent congestion and
  lane-speed imbalance candidates.
- Uses optional TM:PE lane speed and sample telemetry when a compatible API is
  available.
- Displays diagnostic reports and recent analysis history in-game.
- Exports diagnostic data to CSV.
- Saves up to 24 snapshots with the current city for later comparisons.
- Offers configurable scan modes and performance-related scan settings.
- Keeps legacy automatic TM:PE lane connections behind explicit settings.

## Download and install

- [Download the latest stable release](https://github.com/alexnozdrin130813-spec/TrafficOptimizer-CitiesSkylines/releases/latest)
- [Steam Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3817309797)

For the manual installation, extract the release ZIP and copy the included
`TrafficOptimizer` folder to:

```text
%LOCALAPPDATA%\Colossal Order\Cities_Skylines\Addons\Mods\
```

Restart the game, then enable **TrafficOptimizer** in **Content Manager ->
Mods**. TM:PE is optional; its telemetry and legacy connection features
require a compatible TM:PE API.

## Build from source

The mod targets **.NET Framework 4.7.2** and requires the Cities: Skylines I
managed assemblies. Set `CitiesManagedDir` to the game's `Cities_Data\Managed`
directory:

```powershell
$managed = "C:\Program Files (x86)\Steam\steamapps\common\Cities_Skylines\Cities_Data\Managed"
dotnet build .\TrafficOptimizer.csproj --configuration Release "-p:CitiesManagedDir=$managed"
```

Run the regression test harness with:

```powershell
dotnet run --project .\Tests\TrafficOptimizer.Tests.csproj --configuration Release
```

## Repository layout

```text
Core/         Configuration, lifecycle, logging, and version information
Loading/      City loading and save-data integration
Models/       Traffic snapshots and diagnostic data models
Patches/      Harmony patches
Properties/   Assembly metadata
Runtime/      Game mod entry points and simulation update loop
Services/     Traffic collection, analysis, history, and TM:PE integration
Tests/        Regression test harness
Utils/        Road, lane, vehicle, and scan utilities
docs/         Technical analysis and development roadmap
```

Project files, package configuration, changelog, and license remain at the
repository root.

## Documentation

- [Changelog](CHANGELOG.md)
- [Technical analysis](docs/TECHNICAL_ANALYSIS.md)
- [Optimization roadmap](docs/OPTIMIZATION_ROADMAP.md)

## Support the project

If you find TrafficOptimizer useful, you can support its development on
[DonationAlerts](https://www.donationalerts.com/r/31xela).

## License

TrafficOptimizer is distributed under the [MIT License](LICENSE).
