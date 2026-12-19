# TrafficOptimizer: roadmap to measured traffic optimization

Date: 19 December 2026  
Scope: Cities: Skylines 1, prepared TrafficOptimizer 1.4.7 Beta, installed TM:PE API 11.9.4.25100.

## Status and evidence boundary

Stage 1 (API and limitation research) is complete. Stage 2's observational architecture is implemented. Stage 3 now has bounded, save-persisted per-segment/per-lane snapshots, matched-snapshot comparisons, an in-game report/history viewer, and bounded CSV export. Stage 4 has evidence-based lane-speed imbalance candidates; Stage 5 has a read-only congestion and spatial bottleneck candidate detector. These stages do not apply network or route changes. Observation/Balanced/Intensive modes and their bounded scan budgets are persisted; the automatic-intervention master switch remains off by default. Controlled gameplay validation and large-city profiling remain outstanding. This document distinguishes source/API facts from hypotheses requiring matched in-game tests. No result is inferred from the reported city traffic change from approximately 73% to 75%; the two values are not a controlled comparison and their metric/source is not established.

Traffic diagnostics are observational. No automatic lane balancing, congestion reaction, route changes, or junction mutation is implemented by the new diagnostics. Existing legacy TM:PE lane-connection behavior remains separately gated by the master switch and its own option.

## 1. Reassessment of current behavior

### Confirmed in the local project

- `TrafficService` scans at an interval of 120–600 configured seconds. The service is called only once per 64 new simulation frames; the scan is not a continuous traffic-control loop.
- `RoadAnalyzer` counts vehicles found by `VehicleAnalyzer`, then `LaneLoadAnalyzer` computes `VehicleCount / LaneCount`. This is a point-in-time count-per-lane proxy, not occupancy, throughput, speed, or a physical congestion percentage. It is unbounded and can exceed 1. The old conversion to a percentage has been removed.
- `RoadAnalyzer` indexes all created segments and scans them in rotating batches, with budgets of 2,048/4,096/8,192 segments by mode. A batch that is smaller than the network is explicitly marked incomplete; each snapshot is not necessarily city-wide.
- The default vehicle scan covers the available buffer (the installed game assembly reports `VehicleManager.MAX_VEHICLE_COUNT = 16384`). The optional Limited mode scans at most 10,000 prefix slots; the adaptive FPS guard can also reduce coverage. Those partial scans are explicitly marked incomplete and excluded from vehicle-count diagnostics. A complete scan counts `Created` records across all available slots; IDs are slots, not a random sample.
- Per-vehicle speed is currently scaled by `0.01` without a verified unit conversion. The snapshot's `AverageSpeed` is not populated. “Stuck” means over 30 repeated analyzer samples below the local threshold; because scans are separated by minutes, this is not a 30-frame stuck detector.
- `TrafficService` stores raw `NetSegment.m_trafficDensity` and, when the TM:PE measurement API is compatible and returns samples, records per-lane sample counts and relative mean speed for scanned segments. A snapshot retains bounded per-segment and per-lane records (lane samples capped at 20,000, with an explicit completeness flag) and separately records aggregate telemetry. These signals are not translated into occupancy or a congestion percentage.
- The telemetry report distinguishes expected car lanes, attempted reads, lanes without recent samples, read failures, invalid lane chains, and unavailable game network segments. Expected-lane count includes all definitions even where lane index cannot be addressed. TM:PE getter exposes no per-lane sample timestamp; saved frame/time identify the mod's read, not the age of the source sample. A no-sample result is not interpreted as an empty lane.
- Up to 24 snapshots, including frame/time, network revision, per-segment/per-lane records, scan coverage and categorized vehicle counts, are serialized to the current city save. Binary format v4 reads v1/v2/v3 and has a 16 MiB payload limit; corrupted/unsupported data is rejected. The analyzer matches compatible snapshots and reports why prior records were rejected (network revision, mode, invalid time or gap). It reports matched segments/lanes and time span, but the records are not fixed experimental windows, there are no control segments or intervention journal, and no causal outcome is estimated.
- A CSV export writes unit-labelled snapshots, segment records, lane telemetry and candidates to LocalAppData, with quoted field escaping and a 200,000 data-row cap. Export presence verifies output formatting only; it does not imply live-data freshness or a measured traffic improvement.
- `VehicleAnalyzer` records available/scanned slot counts and per-slot read failures. Full-buffer mode avoids prefix-selection bias, while any partial scan remains unsuitable for citywide conclusions. Vehicle categories are populated from the analyzer's existing heuristic classification, not a verified exhaustive game/TM:PE taxonomy. A verified city-population statistic is not available and remains unset (`-1`).
- `DecisionEngine` invokes `TrafficDiagnosticsAnalyzer` when a snapshot arrives, attaches the report to saved history and publishes it for the in-game viewer. It ranks/classifies only evidence-backed diagnostic candidates; it does not select or apply a traffic-network action and does not measure intervention outcomes.
- A separate legacy service can add TM:PE lane connections at eligible junctions only when both the explicit master switch and legacy option are enabled. This template is based on lane directions, flags and geometry, not observed traffic demand; it has no before/after score and cannot establish that a connection improves flow. It may affect routing because it changes which lane-to-lane movements are available.
- The previous code does not patch `VehicleAI` or call `PathManager.CreatePath`. Existing vehicle paths are not reassigned.
- The current junction scanner covers car-type lanes; it does not build per-vehicle-class junction demand. Its all-or-nothing coverage and shape heuristics are not proof that a template is suitable for every custom road.

### Confirmed measurement and routing APIs

- The local Cities: Skylines `Assembly-CSharp.dll` has a public byte field `NetSegment.m_trafficDensity`. Reflection found it read by `PathFind.ProcessItemCosts` and by road rendering code, and written during vanilla segment simulation. It is a game-maintained segment signal that participates in vanilla routing, but its exact mapping to a percentage is not established here. Preserve and report the raw value; do not write to it.
- The installed TM:PE API exposes `IManagerFactory.TrafficMeasurementManager` and `ITrafficMeasurementManager.GetLaneTrafficData(ushort segmentId, byte laneIndex, out LaneTrafficData)`.
- TM:PE `LaneTrafficData` defines:
  - `meanSpeed`: relative mean speed per 10,000 (10,000 is the reference speed limit, not km/h);
  - `trafficBuffer`: vehicle observations since the last speed measurement;
  - `lastTrafficBuffer`: observation count from the previous measurement;
  - `maxTrafficBuffer`: all-time maximum for that lane;
  - `accumulatedSpeeds`: accumulated sampled speeds before the measurement.
- The inspected TM:PE implementation samples `RoadBaseAI.SimulationStep`; depending on simulation accuracy it updates every segment, every second segment, or every fourth segment. `AddTraffic` is gated by TM:PE's `advancedAI` option. Thus the API can provide genuine per-lane speed/sample signals when present and active, but those counters are not queue length, occupancy, or unique vehicles per wall-clock second. Missing/stale/zero-sample data must be marked unavailable, not interpreted as a free lane.
- The current collector resolves TM:PE's public `GetLaneTrafficData(ushort, byte, out LaneTrafficData)` method through reflection, validates its signature, reuses invocation arguments under a lock, and excludes lanes with no samples in the last measurement. It scans car-capable lanes on the current rotating segment batch; zero samples do not reveal whether advanced AI is disabled, the lane has not been sampled, or the API is unavailable. The lane direction, lane ID/index and sample values are retained in each lane record.
- Using the getter avoids retaining/directly indexing TM:PE's mutable array, but the inspected manager does not expose a synchronization/freshness contract. The exact thread context of this mod's `OnUpdate` relative to TM:PE simulation-step writes remains unverified. Do not use this telemetry for interventions until live runtime checks confirm consistency and freshness.
- The implementation aggregates `VehicleInfo.VehicleType.Car`; the lane telemetry does not split passenger cars, buses, cargo, and emergency services. TM:PE's public `IExtVehicleManager.ExtVehicles` array contains per-vehicle current/next segment and lane indices, an extended vehicle category, and flags, but the mutable array has no public freshness/synchronization contract for an external reader. A collector has deliberately not been added; those fields are not treated as authoritative or used for candidate decisions.
- The public TM:PE `IRoutingManager` exposes routing data and lane-end helpers, not a supported setter for arbitrary route costs. The checked public lane-arrow API is read-only; the lane-connection API queries connectivity, while connection mutation is on TM:PE concrete implementations. TM:PE also exposes vehicle path/lane helper methods, but using them to replace a live vehicle's path is outside a safe observer contract.
- Vanilla `PathManager.CreatePath` exists, but creating a path does not safely install it into an already moving vehicle. Replacing `Vehicle.m_path` requires correct path-unit ownership/reference counts and AI state transitions. TrafficOptimizer will not do this or patch vanilla pathfinding without a separate, demonstrated design and test case.

TM:PE source evidence (inspected at commit `7d1360d39047a7fcee59743aabdc705b8fe29914`):

- [ITrafficMeasurementManager](https://github.com/CitiesSkylinesMods/TMPE/blob/7d1360d39047a7fcee59743aabdc705b8fe29914/TLM/TMPE.API/Manager/ITrafficMeasurementManager.cs)
- [LaneTrafficData units and field descriptions](https://github.com/CitiesSkylinesMods/TMPE/blob/7d1360d39047a7fcee59743aabdc705b8fe29914/TLM/TMPE.API/Traffic/Data/LaneTrafficData.cs)
- [TM:PE traffic sampling implementation](https://github.com/CitiesSkylinesMods/TMPE/blob/7d1360d39047a7fcee59743aabdc705b8fe29914/TLM/TLM/Manager/Impl/TrafficMeasurementManager.cs)
- [TM:PE segment sampling cadence](https://github.com/CitiesSkylinesMods/TMPE/blob/7d1360d39047a7fcee59743aabdc705b8fe29914/TLM/TLM/Patch/_RoadBaseAI/SegmentSimulationStepPatch.cs)
- [TM:PE extended vehicle data](https://github.com/CitiesSkylinesMods/TMPE/blob/7d1360d39047a7fcee59743aabdc705b8fe29914/TLM/TMPE.API/Traffic/Data/ExtVehicle.cs)

### Hypotheses, not conclusions

- Generated lane connections could improve a particular junction if they correct a real missing/late lane movement. They could also reduce feasible routes or redirect demand into a neighboring bottleneck. Current code has no evidence distinguishing these outcomes.
- The user's 73%/75% readings may be affected by population, time of day, events, construction, simulation accuracy, save state, or which game/UI metric was read. The difference alone neither proves a regression nor an improvement.
- TM:PE lane telemetry may be sufficient for safe candidate ranking, but its effective sample count and update freshness must be measured in a loaded city, particularly with TM:PE `advancedAI` disabled and under different simulation-accuracy settings.

## 2. Target architecture

Use a read-only measurement pipeline before enabling any adaptive intervention:

1. **Collectors** read vanilla raw segment density, bounded active-vehicle observations, and optional TM:PE lane telemetry.
2. **Normalized records** retain source, units, simulation frame, segment/lane identity, direction, sample count, simulation accuracy, population, and network revision. Estimates remain explicitly labelled as estimates.
3. **Problem detector** groups same-direction lanes and junction movements; it requires repeated observations and adequate TM:PE sample support rather than a single threshold crossing. This detector is target architecture, not current behavior.
4. **Decision engine** ranks candidates by persistent severity, likely benefit, neighboring-road risk, transport-class impact, API availability, and ownership confidence.
5. **Action adapter** is allow-listed, TM:PE-version-checked, rate-limited, and reversible. It never writes vanilla traffic-density fields, path units, or VehicleAI state.
6. **Outcome tracker** records matched pre/post windows, control segments, action identity, and rollback reason. Successful means measured improvement beyond a configured noise margin without sustained neighbor or protected-class regression; “API call succeeded” is not success.

### Modes and safety policy

- **Observation**: implemented default; collect metrics and report candidates only. The new diagnostics do not apply lane connections, arrows, traffic-light changes, speed-limit changes, or path changes. The separate master intervention switch is implemented and defaults off; legacy lane-connection automation requires both that switch and its existing option.
- **Balanced**: target future action policy: enable only interventions that pass confidence, ownership, compatibility, persistence and neighboring-segment guards. Currently this mode changes only the segment scan budget.
- **Intensive**: target future action policy: may increase a bounded action budget but cannot bypass safety checks, manual TM:PE settings, rollback criteria, or ownership requirements. Currently this mode changes only the segment scan budget.
- A separate master switch disables all automatic interventions. Missing TM:PE, incomplete API, stale telemetry, an unrecognized lane type, or ambiguous user ownership always behaves as Observation.
- Do not add a connection to a node with existing user connections or custom arrows. Do not use a global reset. Persist an action journal keyed to the city/save before considering interventions that survive a save; if ownership cannot be proven after reload, request user action rather than deleting a connection.

### Measurement and comparison

- Keep separate fields for raw vanilla traffic-density byte, TM:PE relative lane speed (0–10,000), TM:PE traffic sample count, observed vehicle count, and any estimated class/movement counts.
- Do not call `VehicleCount / LaneCount` a congestion percentage. Retain it only as a clearly named point-in-time proxy if it remains useful.
- Compare identical segments and directions over fixed simulation-frame windows. Save population/vehicle count, simulation time, simulation accuracy, network revision, and available telemetry confidence with every window.
- For an intervention, collect multiple pre-windows, allow a settling interval, then collect multiple post-windows. Also compare adjacent affected segments and matched unchanged controls. Reject comparisons that cross a road edit, city load, or insufficient-sample interval.
- Use hysteresis, a minimum persistence duration, one-action budgets, per-node cooldown, and a rollback threshold larger than observed baseline noise. Exact thresholds are to be calibrated with in-game runs, not guessed from the current `0.85` ratio.

## 3. Staged implementation and exit gates

| Stage | Work | Exit gate |
|---|---|---|
| 1. API research | **Complete.** Verify local game/TM:PE signatures, telemetry semantics, pathfinding limits and per-type gaps. | Evidence and units are recorded above; unknowns remain explicit. |
| 2. Architecture | Define data units, observation default, decision/action boundaries, experiment windows, ownership journal and mode semantics. | No proposed action lacks a rollback/ownership story; no estimated field is labelled as exact. |
| 3. Reliable metrics | **Bounded observational collection and export implemented; runtime freshness remains unverified.** Optional TM:PE per-lane sample/speed collection via the public getter, raw vanilla segment-density capture, explicit expected/attempted/missing/failure/invalid-chain coverage, bounded per-segment/per-lane records, coarse vehicle-class counts, full-buffer scan by default, rotating segment coverage, read frame/time/network revision, v4 save-persisted history, comparison rejection reasons, report/history viewer, and CSV export are implemented. Sample age, verified population/simulation-accuracy inputs, fixed windows, controls, and intervention outcomes remain unavailable. | Focused Debug and Release suites pass 59 assertions with 0 build warnings/errors. Representative in-game sampling remains required. |
| 4. Smart Lane Balancing | **Read-only candidate analysis implemented.** Same-direction lane pairs are compared using TM:PE sample-weighted relative mean speed and minimum observations. Persistent support requires the same lane IDs and same slower/faster ordering in prior comparable windows. Turn demand and per-class lane use are not measured; no settings are changed. | In-game checks must show lane classifications agree with observed traffic on representative junctions and vehicle classes before any intervention is considered. |
| 5. Congestion Reaction | **Candidate detection only.** High raw vanilla density plus adequate low TM:PE relative-speed samples can produce congestion candidates; connected-segment raw-density discontinuities are separately reported using a configurable threshold. No action state machine, cooldown, rollback, or network mutation is part of this diagnostics pipeline. | Controlled tests are still required before designing actions; any future intervention must demonstrate repeatable improvement and no sustained neighbor/class regression, with rollback tested. |
| 6. Junction optimization | Validate T/Y/X, asymmetry, multi-lane and highway cases; preserve manually configured TM:PE nodes. | Every supported template has route-coverage tests and in-game scenarios; unsupported geometry fails closed. |
| 7. Effectiveness measurement | **Diagnostic matched-snapshot trends and CSV only.** Reports expose matching/rejection coverage and explicitly state they are not controlled experiments. There is no intervention journal, control segment, or success/neutral/regression outcome because the diagnostics do not intervene. | Before action outcome claims, add fixed comparable windows, controls, contextual metrics (population/simulation accuracy), intervention identity, settling/cooldown and explicit post-action rollback evaluation. |
| 8. Validation/performance | **Debug/Release builds and focused synthetic tests pass.** Profiling large cities and testing TM:PE absent/present alongside mod interactions remain outstanding. | No critical correctness or performance issue; publish only after reproducible gameplay validation. |

### First implementation boundary

The current milestone is observational for the new diagnostics: it consumes TM:PE lane data where available, persists bounded raw measurements, compares compatible history, and reports candidates with explicit evidence limits. Observation/Balanced/Intensive are persisted and affect scan budgets; none of them enables these new diagnostics to modify the network. The separate legacy automatic lane-connection option remains behind the default-off master switch. Do not implement lane flipping, arbitrary path reassignment, traffic-light timing, speed-limit changes, or more Harmony patches as a shortcut. Move from recommendations to interventions only after the stage exit gates are met.
