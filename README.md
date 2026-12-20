# TrafficOptimizer

**TrafficOptimizer** is a performance-conscious diagnostics mod for
*Cities: Skylines I*. It collects bounded traffic telemetry, detects
persistent lane and congestion candidates, and presents the results in-game
and as CSV data.

[![Steam Workshop](https://img.shields.io/badge/Steam-Workshop-blue)](https://steamcommunity.com/sharedfiles/filedetails/?id=3817309797)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

> **Current status:** TrafficOptimizer 1.4.7 Beta provides observational
> diagnostics. It does **not** automatically change vehicle routes or patch
> `VehicleAI`. Automatic network interventions are disabled by default.

## Features

- **Traffic snapshots** - bounded vanilla segment-density and vehicle
  observations collected on a configurable scan schedule.
- **Lane telemetry** - optional compatible TM:PE lane speed and sample data
  with explicit coverage and failure reporting.
- **Diagnostic reports** - in-game viewer for the latest report and saved
  analysis history.
- **CSV export** - snapshots, lane records, comparisons and candidates exported
  from the mod settings.
- **Persistent history** - up to 24 bounded snapshots saved with the current
  city.
- **Adaptive scanning** - configurable scan depth, interval and startup delay
  to reduce load impact.
- **Safe TM:PE integration** - legacy lane connections require both the master
  intervention switch and the legacy lane-connection option.

## Installation

### Steam Workshop

1. Open the
   [TrafficOptimizer Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3817309797).
2. Subscribe to the mod.
3. Enable **TrafficOptimizer** in **Content Manager -> Mods**.

### Manual build

TrafficOptimizer is built for **.NET Framework 4.7.2** and references game
assemblies from a local Cities: Skylines installation.

```text
Cities_Skylines/
  Cities_Data/
    Managed/
      Assembly-CSharp.dll
      ColossalManaged.dll
      ICities.dll
      UnityEngine.dll
```

Build `TrafficOptimizer.csproj` with the `CitiesManagedDir` property pointing
to the Managed directory:

```powershell
msbuild TrafficOptimizer.csproj /p:Configuration=Release /p:CitiesManagedDir="C:\Program Files (x86)\Steam\steamapps\common\Cities_Skylines\Cities_Data\Managed"
```

Alternatively, use an IDE configured with the same MSBuild property.

## Compatibility

- **Cities: Skylines I**
- **TM:PE** is optional and detected through reflection.
- Missing or incompatible TM:PE APIs do not prevent vanilla diagnostics.
- Automatic interventions remain opt-in and are off by default.

## Project structure

```text
Core/       Lifecycle, configuration, logging and version data
Loading/    Per-city save-data integration
Models/     Traffic snapshots and diagnostic records
Patches/    Harmony network-change patches
Services/   Collection, analysis, history and TM:PE adapters
Utils/      Vehicle, road, lane and scheduling helpers
docs/       Technical analysis and implementation roadmap
```

## Documentation

- [Technical analysis](docs/TECHNICAL_ANALYSIS.md)
- [Optimization roadmap](docs/OPTIMIZATION_ROADMAP.md)

## Contributing

Contributions are welcome. Please preserve the evidence boundaries in this
project: do not describe a measurement or candidate as an intervention result
without a controlled before/after comparison.

## License

TrafficOptimizer is available under the [MIT License](LICENSE).
