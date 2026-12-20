using System;
using System.Collections.Generic;
using System.Globalization;
using TrafficOptimizer.Models;
using TrafficOptimizer.Utils;

namespace TrafficOptimizer.Services
{
    public static class TrafficDiagnosticsAnalyzer
    {
        private const int MaximumReportedProblems = 32;

        public static TrafficAnalysisReport Analyze(
            TrafficSnapshot[] history,
            TrafficAnalysisOptions options)
        {
            options = Normalize(options);
            TrafficSnapshot current = history != null && history.Length > 0
                ? history[history.Length - 1]
                : null;

            TrafficAnalysisReport report = CreateReport(current, options);
            if (current == null)
            {
                AddProblem(
                    report,
                    TrafficProblemType.InsufficientData,
                    TrafficProblemSeverity.Information,
                    0,
                    0,
                    0,
                    -1,
                    0.1f,
                    0,
                    "No traffic snapshot is available.",
                    "Load a city and wait for the next scheduled analysis.",
                    "Without a snapshot, road, lane, and trend data cannot be evaluated.");
                return report;
            }

            DiagnosticComparisonSummary comparison;
            List<TrafficSnapshot> comparable = GetComparableHistory(
                history,
                current,
                options.MaximumComparisonGapSeconds,
                out comparison);
            report.ComparisonSummary = comparison;
            report.ComparableHistoryWindows = comparable.Count;

            TrafficSegmentMeasurement[] segments =
                current.SegmentMeasurements ?? new TrafficSegmentMeasurement[0];
            LaneTrafficSample[] laneSamples =
                current.TmpeLaneSamples ?? new LaneTrafficSample[0];

            int currentEligibleLanes = CountEligibleLaneSamples(
                laneSamples,
                options.MinimumLaneSamples);

            int segmentsWithMatchedHistory = 0;
            List<TrafficSegmentTrend> trends =
                new List<TrafficSegmentTrend>(Math.Min(segments.Length, 8192));
            for (int i = 0; i < segments.Length; i++)
            {
                TrafficSegmentMeasurement segment = segments[i];
                TrafficSegmentTrend trend = BuildSegmentTrend(
                    current,
                    segment,
                    comparable,
                    options);
                trends.Add(trend);
                if (trend.MatchedWindows > 1)
                    segmentsWithMatchedHistory++;

                BottleneckAnalyzer.AnalyzeSegment(
                    report,
                    current,
                    segment,
                    trend,
                    laneSamples,
                    comparable,
                    options);
            }
            report.SegmentTrends = trends.ToArray();
            comparison.MatchedSegments = segmentsWithMatchedHistory;
            comparison.MatchedLanes = CountMatchedLanes(
                laneSamples,
                comparable,
                options.MinimumLaneSamples);

            AnalyzeLaneBalance(
                report,
                laneSamples,
                comparable,
                options);

            BottleneckAnalyzer.AnalyzePotentialBottlenecks(
                report,
                segments,
                current,
                laneSamples,
                comparable,
                options);

            if (!current.TmpeLaneTelemetryApiAvailable ||
                currentEligibleLanes == 0)
            {
                AddProblem(
                    report,
                    TrafficProblemType.InsufficientData,
                    TrafficProblemSeverity.Information,
                    0,
                    0,
                    0,
                    -1,
                    0.2f,
                    0,
                    current.TmpeLaneTelemetryApiAvailable
                        ? "TM:PE API status: " +
                          (current.TmpeLaneTelemetryStatus ?? "available") +
                          "; expected car lanes=" +
                          current.TmpeExpectedCarLaneCount +
                          ", reads attempted=" +
                          current.TmpeLaneReadsAttempted +
                          ", lanes without recent samples=" +
                          current.TmpeLanesWithoutRecentSamples +
                          ", read failures=" +
                          current.TmpeLaneReadFailures +
                          ", invalid lane chains=" +
                          current.TmpeInvalidLaneChains + "."
                        : "TM:PE lane telemetry is unavailable: " +
                          (current.TmpeLaneTelemetryStatus ?? "unknown reason"),
                    "Enable/check TM:PE traffic measurements and collect additional samples.",
                    "Zero or missing samples are unknown data, not evidence of an empty or free lane. API source freshness is not exposed.");
            }

            if (segments.Length == 0)
            {
                AddProblem(
                    report,
                    TrafficProblemType.InsufficientData,
                    TrafficProblemSeverity.Information,
                    0,
                    0,
                    0,
                    -1,
                    0.1f,
                    0,
                    "No road segments were measured in this scan batch.",
                    "Wait for the rotating road scan to reach valid segments.",
                    "The segment scan is incremental; an empty batch cannot support a citywide conclusion.");
            }
            else if (comparable.Count == 0)
            {
                AddProblem(
                    report,
                    TrafficProblemType.InsufficientData,
                    TrafficProblemSeverity.Information,
                    0,
                    0,
                    0,
                    -1,
                    0.2f,
                    0,
                    "No comparable prior window is available.",
                    "Collect another scan with the same network revision and analysis mode.",
                    "A road edit, mode change, stale timestamp, or missing history prevents a valid trend comparison.");
            }

            if (!current.IsVehicleScanComplete)
            {
                AddProblem(
                    report,
                    TrafficProblemType.InsufficientData,
                    TrafficProblemSeverity.Information,
                    0,
                    0,
                    0,
                    -1,
                    0.25f,
                    0,
                    "Vehicle-buffer scan is incomplete or contains unreadable records.",
                    "Use full-buffer scanning and resolve any repeated buffer-read warnings.",
                    "Vehicle-record counts are excluded from conclusions; raw density and valid TM:PE lane metrics remain separate.");
            }

            float roadCoverage = current.RoadSegmentsAvailable <= 0
                ? 0f
                : Math.Min(
                    1f,
                    (float)current.RoadSegmentsScanned /
                    current.RoadSegmentsAvailable);
            float laneCoverage = current.TmpeExpectedCarLaneCount <= 0
                ? 0f
                : Math.Min(
                    1f,
                    (float)current.TmpeLanesWithRecentSamples /
                    current.TmpeExpectedCarLaneCount);
            float matchedCoverage = segments.Length == 0
                ? 0f
                : Math.Min(1f, (float)segmentsWithMatchedHistory / segments.Length);
            report.ConfidenceScore = (
                roadCoverage +
                (current.TmpeLaneTelemetryApiAvailable ? 1f : 0f) +
                laneCoverage +
                (current.IsVehicleScanComplete ? 1f : 0f) +
                matchedCoverage +
                (report.LaneSampleAgeKnown ? 1f : 0f)) / 6f;
            report.PersistentCongestionCount = CountProblems(
                report.Problems,
                TrafficProblemType.PersistentCongestion);
            report.PotentialBottleneckCount = CountProblems(
                report.Problems,
                TrafficProblemType.PotentialBottleneck);
            report.LaneImbalanceCount =
                CountProblems(report.Problems, TrafficProblemType.PossibleLaneImbalance) +
                CountProblems(report.Problems, TrafficProblemType.PossibleLaneBottleneck);

            SortAndLimitProblems(report);
            return report;
        }

        private static TrafficAnalysisReport CreateReport(
            TrafficSnapshot snapshot,
            TrafficAnalysisOptions options)
        {
            TrafficAnalysisReport report = new TrafficAnalysisReport();
            if (snapshot == null)
                return report;

            report.Frame = snapshot.Frame;
            report.MeasurementTimeUtc = snapshot.MeasurementTimeUtc;
            report.NetworkRevision = snapshot.NetworkRevision;
            report.MinimumPersistenceWindows = options.MinimumPersistentWindows;
            report.SegmentsAnalyzed = snapshot.RoadSegmentsScanned;
            report.SegmentsAvailable = snapshot.RoadSegmentsAvailable;
            report.SegmentScanComplete = snapshot.IsRoadScanComplete;
            report.VehicleScanComplete = snapshot.IsVehicleScanComplete;
            report.LaneTelemetryApiAvailable =
                snapshot.TmpeLaneTelemetryApiAvailable;
            report.LanesWithRecentSamples =
                snapshot.TmpeLanesWithRecentSamples;
            report.LaneSampleStorageComplete =
                snapshot.TmpeLaneSampleStorageComplete;
            report.LaneTelemetryStatus =
                snapshot.TmpeLaneTelemetryStatus;
            report.LaneTelemetryReadFrame =
                snapshot.TmpeTelemetryReadFrame;
            report.LaneTelemetryReadTimeUtc =
                snapshot.TmpeTelemetryReadTimeUtc;
            report.ExpectedCarLanes =
                snapshot.TmpeExpectedCarLaneCount;
            report.LaneReadsAttempted =
                snapshot.TmpeLaneReadsAttempted;
            report.LanesWithoutRecentSamples =
                snapshot.TmpeLanesWithoutRecentSamples;
            report.LaneReadFailures =
                snapshot.TmpeLaneReadFailures;
            report.InvalidLaneChains =
                snapshot.TmpeInvalidLaneChains;
            report.LaneSegmentsUnavailable =
                snapshot.TmpeSegmentsUnavailable;
            report.LaneSampleAgeKnown = false;
            return report;
        }

        private static void AnalyzeLaneBalance(
            TrafficAnalysisReport report,
            LaneTrafficSample[] currentSamples,
            List<TrafficSnapshot> comparable,
            TrafficAnalysisOptions options)
        {
            bool anyEligiblePair = false;
            bool foundImbalance = false;

            int groupStart = 0;
            while (groupStart < currentSamples.Length)
            {
                ushort segmentId = currentSamples[groupStart].SegmentId;
                int groupEnd = groupStart + 1;
                while (groupEnd < currentSamples.Length &&
                       currentSamples[groupEnd].SegmentId == segmentId)
                    groupEnd++;

                for (int i = groupStart; i < groupEnd; i++)
                {
                    LaneTrafficSample first = currentSamples[i];
                    if (!IsEligible(first, options.MinimumLaneSamples))
                        continue;

                    for (int j = i + 1; j < groupEnd; j++)
                    {
                        LaneTrafficSample second = currentSamples[j];
                        if (first.LaneId == second.LaneId ||
                            first.LaneDirection != second.LaneDirection ||
                            !IsEligible(second, options.MinimumLaneSamples))
                            continue;

                        anyEligiblePair = true;
                        LaneTrafficSample slower;
                        LaneTrafficSample faster;
                        if (first.RelativeMeanSpeedTenThousandths <=
                            second.RelativeMeanSpeedTenThousandths)
                        {
                            slower = first;
                            faster = second;
                        }
                        else
                        {
                            slower = second;
                            faster = first;
                        }

                        int speedDifference =
                            faster.RelativeMeanSpeedTenThousandths -
                            slower.RelativeMeanSpeedTenThousandths;
                        if (speedDifference <
                                options.LaneSpeedDifferenceThresholdTenThousandths ||
                            slower.RelativeMeanSpeedTenThousandths >
                                options.SlowRelativeSpeedThresholdTenThousandths)
                            continue;

                        foundImbalance = true;
                        DateTime firstObservation;
                        int historicalSampleSupport;
                        int supportingWindows = CountLaneDifferenceWindows(
                            comparable,
                            slower,
                            faster,
                            options,
                            out firstObservation,
                            out historicalSampleSupport);
                        TrafficProblemType type =
                            slower.RelativeMeanSpeedTenThousandths <=
                                options.SevereRelativeSpeedThresholdTenThousandths
                                ? TrafficProblemType.PossibleLaneBottleneck
                                : TrafficProblemType.PossibleLaneImbalance;
                        int confidenceCriteriaMet = 4;
                        if (supportingWindows >= options.MinimumPersistentWindows)
                            confidenceCriteriaMet++;
                        if (report.LaneSampleStorageComplete)
                            confidenceCriteriaMet++;
                        if (report.SegmentScanComplete)
                            confidenceCriteriaMet++;
                        const int confidenceCriteriaTotal = 8;
                        float evidenceCoverage =
                            (float)confidenceCriteriaMet /
                            confidenceCriteriaTotal;

                        AddProblem(
                            report,
                            type,
                            type == TrafficProblemType.PossibleLaneBottleneck
                                ? TrafficProblemSeverity.Moderate
                                : TrafficProblemSeverity.Low,
                            slower.SegmentId,
                            0,
                            slower.LaneId,
                            slower.LaneDirection,
                            evidenceCoverage,
                            supportingWindows,
                            "Same-segment, same-direction lanes have relative mean speeds " +
                            slower.RelativeMeanSpeedTenThousandths + "/10000 and " +
                            faster.RelativeMeanSpeedTenThousandths + "/10000; speed difference=" +
                            speedDifference + "/10000; each lane has at least " +
                            options.MinimumLaneSamples + " recent observations (slower/faster lane samples=" +
                            slower.SamplesInLastMeasurement + "/" +
                            faster.SamplesInLastMeasurement + "). Difference supported by " +
                            supportingWindows + " comparable windows.",
                            "Review turn-arrow assignments and lane connections for this segment in TM:PE.",
                            "A persistent speed difference is a possible imbalance signal, not proof of vehicle counts or a cause. No TM:PE setting was changed.",
                            new TrafficProblemDetails
                            {
                                RelatedLaneId = faster.LaneId,
                                DataSources =
                                    TrafficDataSource.TmpeLaneSpeed |
                                    TrafficDataSource.TmpeObservationCount |
                                    (supportingWindows > 1
                                        ? TrafficDataSource.HistoricalComparison
                                        : TrafficDataSource.None),
                                FirstObservationUtc = firstObservation,
                                SampleSupportCount =
                                    slower.SamplesInLastMeasurement +
                                    faster.SamplesInLastMeasurement +
                                    historicalSampleSupport,
                                RequiredPersistenceWindows =
                                    options.MinimumPersistentWindows,
                                ConfidenceCriteriaMet =
                                    confidenceCriteriaMet,
                                ConfidenceCriteriaTotal =
                                    confidenceCriteriaTotal,
                                ConfidenceFactors =
                                    "Equal evidence checks: both lanes meet the sample minimum, same direction, configured speed gap, slower-lane threshold, required persistence, complete lane storage, complete segment scan, known source age. " +
                                    confidenceCriteriaMet + "/" +
                                    confidenceCriteriaTotal +
                                    " passed; TM:PE source age is unavailable.",
                                ExpectedEffect = "Review may identify a mismatch between allowed lane movements and observed relative speeds; it does not prove demand imbalance.",
                                PotentialRisk = "Changing lane arrows or connections can block legal turns, shift queues, or affect buses, freight and emergency vehicles.",
                                VerificationSteps = "Check permitted movement on both lanes, adjacent segment capacity and same-revision samples before any manual change."
                            });
                    }
                }

                groupStart = groupEnd;
            }

            if (anyEligiblePair && !foundImbalance)
            {
                AddProblem(
                    report,
                    TrafficProblemType.NoSignificantImbalance,
                    TrafficProblemSeverity.Information,
                    0,
                    0,
                    0,
                    -1,
                    0.6f,
                    1,
                    "No same-direction lane pair exceeded the configured relative-speed difference threshold in this scan.",
                    "Continue observing; this does not prove that lane usage is balanced.",
                    "Only lanes with enough recent TM:PE observations were compared.");
            }
        }

        private static int CountLaneDifferenceWindows(
            List<TrafficSnapshot> comparable,
            LaneTrafficSample slower,
            LaneTrafficSample faster,
            TrafficAnalysisOptions options,
            out DateTime firstObservation,
            out int historicalSampleSupport)
        {
            int support = 1;
            firstObservation = DateTime.MaxValue;
            historicalSampleSupport = 0;
            for (int i = 0; i < comparable.Count; i++)
            {
                LaneTrafficSample oldSlow;
                LaneTrafficSample oldFast;
                if (!TryFindLane(
                        comparable[i].TmpeLaneSamples,
                        slower.SegmentId,
                        slower.LaneId,
                        slower.LaneDirection,
                        out oldSlow) ||
                    !TryFindLane(
                        comparable[i].TmpeLaneSamples,
                        faster.SegmentId,
                        faster.LaneId,
                        faster.LaneDirection,
                        out oldFast) ||
                    !IsEligible(oldSlow, options.MinimumLaneSamples) ||
                    !IsEligible(oldFast, options.MinimumLaneSamples))
                    continue;

                int oldDifference =
                    oldFast.RelativeMeanSpeedTenThousandths -
                    oldSlow.RelativeMeanSpeedTenThousandths;
                if (oldDifference >= options.LaneSpeedDifferenceThresholdTenThousandths &&
                    oldSlow.RelativeMeanSpeedTenThousandths <=
                    options.SlowRelativeSpeedThresholdTenThousandths)
                {
                    support++;
                    historicalSampleSupport +=
                        oldSlow.SamplesInLastMeasurement +
                        oldFast.SamplesInLastMeasurement;
                    if (comparable[i].MeasurementTimeUtc < firstObservation)
                        firstObservation = comparable[i].MeasurementTimeUtc;
                }
            }

            if (firstObservation == DateTime.MaxValue)
                firstObservation = DateTime.MinValue;
            return support;
        }

        private static List<TrafficSnapshot> GetComparableHistory(
            TrafficSnapshot[] history,
            TrafficSnapshot current,
            int maximumGapSeconds,
            out DiagnosticComparisonSummary summary)
        {
            List<TrafficSnapshot> result = new List<TrafficSnapshot>();
            summary = new DiagnosticComparisonSummary
            {
                PriorSnapshotsConsidered =
                    history == null ? 0 : Math.Max(0, history.Length - 1),
                Limitations =
                    "These are diagnostic matched-snapshot trends, not controlled experiments. No control segments or interventions are recorded; population and simulation-accuracy data are unknown, and TM:PE sample age is unavailable."
            };
            if (history == null || history.Length < 2)
                return result;

            for (int i = history.Length - 2; i >= 0; i--)
            {
                TrafficSnapshot previous = history[i];
                if (previous == null)
                    continue;

                if (previous.NetworkRevision != current.NetworkRevision)
                {
                    summary.RejectedForNetworkRevision++;
                    continue;
                }
                if (previous.AnalysisMode != current.AnalysisMode)
                {
                    summary.RejectedForAnalysisMode++;
                    continue;
                }
                if (previous.MeasurementTimeUtc == DateTime.MinValue ||
                    current.MeasurementTimeUtc == DateTime.MinValue)
                {
                    summary.RejectedForMissingTime++;
                    continue;
                }

                double gap = (current.MeasurementTimeUtc -
                              previous.MeasurementTimeUtc).TotalSeconds;
                if (gap <= 0d)
                {
                    summary.RejectedForNonPositiveGap++;
                    continue;
                }
                if (gap > maximumGapSeconds)
                {
                    summary.RejectedForTimeGap++;
                    continue;
                }

                result.Add(previous);
                summary.ComparableSnapshots++;
                if (summary.FirstComparableTimeUtc == DateTime.MinValue ||
                    previous.MeasurementTimeUtc < summary.FirstComparableTimeUtc)
                    summary.FirstComparableTimeUtc = previous.MeasurementTimeUtc;
                if (previous.MeasurementTimeUtc > summary.LastComparableTimeUtc)
                    summary.LastComparableTimeUtc = previous.MeasurementTimeUtc;
            }

            summary.Status = summary.PriorSnapshotsConsidered == 0
                ? DiagnosticComparisonStatus.NoPriorSnapshots
                : summary.ComparableSnapshots > 0
                    ? DiagnosticComparisonStatus.ComparableSnapshots
                    : DiagnosticComparisonStatus.NoComparableSnapshots;
            return result;
        }

        private static int CountMatchedLanes(
            LaneTrafficSample[] currentSamples,
            List<TrafficSnapshot> comparable,
            int minimumSamples)
        {
            HashSet<LaneIdentity> current = new HashSet<LaneIdentity>(
                currentSamples.Length);
            for (int i = 0; i < currentSamples.Length; i++)
            {
                LaneTrafficSample sample = currentSamples[i];
                if (IsEligible(sample, minimumSamples))
                    current.Add(new LaneIdentity(sample));
            }

            HashSet<LaneIdentity> matched = new HashSet<LaneIdentity>();
            for (int i = 0; i < comparable.Count; i++)
            {
                LaneTrafficSample[] previousSamples =
                    comparable[i].TmpeLaneSamples;
                if (previousSamples == null)
                    continue;
                for (int j = 0; j < previousSamples.Length; j++)
                {
                    LaneTrafficSample previous = previousSamples[j];
                    if (!IsEligible(previous, minimumSamples))
                        continue;

                    LaneIdentity identity = new LaneIdentity(previous);
                    if (current.Contains(identity))
                        matched.Add(identity);
                }
            }

            return matched.Count;
        }

        private struct LaneIdentity : IEquatable<LaneIdentity>
        {
            public readonly ushort SegmentId;
            public readonly uint LaneId;
            public readonly int Direction;

            public LaneIdentity(LaneTrafficSample sample)
            {
                SegmentId = sample.SegmentId;
                LaneId = sample.LaneId;
                Direction = sample.LaneDirection;
            }

            public bool Equals(LaneIdentity other)
            {
                return SegmentId == other.SegmentId &&
                       LaneId == other.LaneId &&
                       Direction == other.Direction;
            }

            public override bool Equals(object obj)
            {
                return obj is LaneIdentity && Equals((LaneIdentity)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = SegmentId;
                    hash = (hash * 397) ^ LaneId.GetHashCode();
                    return (hash * 397) ^ Direction;
                }
            }
        }

        private static TrafficSegmentTrend BuildSegmentTrend(
            TrafficSnapshot current,
            TrafficSegmentMeasurement currentSegment,
            List<TrafficSnapshot> comparable,
            TrafficAnalysisOptions options)
        {
            TrafficSegmentTrend trend = new TrafficSegmentTrend
            {
                SegmentId = currentSegment.SegmentId,
                AdjacentJunctionNodeId = currentSegment.AdjacentJunctionNodeId,
                CurrentVanillaDensityRaw = currentSegment.VanillaTrafficDensityRaw,
                VanillaDensityTrend = TrafficTrendDirection.Inconclusive,
                TmpeRelativeSpeedTrend = TrafficTrendDirection.Inconclusive,
                VehicleRecordTrend = TrafficTrendDirection.Inconclusive
            };

            float densityTotal = 0f;
            int densityWindows = 0;
            float speedTotal = 0f;
            int speedWindows = 0;
            float vehicleTotal = 0f;
            int vehicleWindows = 0;

            for (int i = 0; i < comparable.Count; i++)
            {
                TrafficSnapshot previous = comparable[i];
                TrafficSegmentMeasurement previousSegment;
                if (!TryFindSegment(
                        previous.SegmentMeasurements,
                        currentSegment.SegmentId,
                        out previousSegment))
                    continue;

                densityTotal += previousSegment.VanillaTrafficDensityRaw;
                densityWindows++;

                if (current.IsVehicleScanComplete &&
                    previous.IsVehicleScanComplete &&
                    current.VehicleSlotsScanned == previous.VehicleSlotsScanned &&
                    current.VehicleSlotsAvailable == previous.VehicleSlotsAvailable)
                {
                    vehicleTotal += previousSegment.ObservedVehicleCount;
                    vehicleWindows++;
                }

                float previousSpeed;
                int previousSamples;
                if (TryGetSegmentSpeed(
                        previous.TmpeLaneSamples,
                        currentSegment.SegmentId,
                        options.MinimumLaneSamples,
                        out previousSpeed,
                        out previousSamples))
                {
                    speedTotal += previousSpeed;
                    speedWindows++;
                }
            }

            trend.MatchedWindows = densityWindows + 1;
            if (densityWindows >= 2)
            {
                trend.BaselineVanillaDensityRaw = densityTotal / densityWindows;
                trend.VanillaDensityChangeRaw =
                    trend.CurrentVanillaDensityRaw -
                    trend.BaselineVanillaDensityRaw;
                trend.VanillaDensityTrend =
                    GetTrendDirection(trend.VanillaDensityChangeRaw);
            }

            float currentSpeed;
            int currentSpeedSamples;
            if (speedWindows >= 2 &&
                TryGetSegmentSpeed(
                    current.TmpeLaneSamples,
                    currentSegment.SegmentId,
                    options.MinimumLaneSamples,
                    out currentSpeed,
                    out currentSpeedSamples))
            {
                trend.HasTmpeSpeedTrend = true;
                trend.CurrentTmpeRelativeSpeedTenThousandths = currentSpeed;
                trend.BaselineTmpeRelativeSpeedTenThousandths =
                    speedTotal / speedWindows;
                trend.TmpeRelativeSpeedChangeTenThousandths =
                    trend.CurrentTmpeRelativeSpeedTenThousandths -
                    trend.BaselineTmpeRelativeSpeedTenThousandths;
                trend.TmpeRelativeSpeedTrend = GetTrendDirection(
                    trend.TmpeRelativeSpeedChangeTenThousandths);
            }

            if (vehicleWindows >= 2 &&
                current.IsVehicleScanComplete &&
                current.VehicleSlotsScanned > 0)
            {
                TrafficSegmentMeasurement currentMeasurement;
                if (TryFindSegment(
                        current.SegmentMeasurements,
                        currentSegment.SegmentId,
                        out currentMeasurement))
                {
                    trend.HasVehicleRecordTrend = true;
                    trend.CurrentObservedVehicleRecords =
                        currentMeasurement.ObservedVehicleCount;
                    trend.BaselineObservedVehicleRecords =
                        vehicleTotal / vehicleWindows;
                    trend.VehicleRecordTrend = GetTrendDirection(
                        trend.CurrentObservedVehicleRecords -
                        trend.BaselineObservedVehicleRecords);
                }
            }

            int comparableMetricCount =
                (densityWindows >= 2 ? 1 : 0) +
                (trend.HasTmpeSpeedTrend ? 1 : 0) +
                (trend.HasVehicleRecordTrend ? 1 : 0);
            trend.ConfidenceScore = comparableMetricCount / 3f;
            return trend;
        }

        private static TrafficTrendDirection GetTrendDirection(float change)
        {
            if (change > 0f)
                return TrafficTrendDirection.Rising;
            if (change < 0f)
                return TrafficTrendDirection.Falling;
            return TrafficTrendDirection.Stable;
        }

        internal static bool TryFindSegment(
            TrafficSegmentMeasurement[] measurements,
            ushort segmentId,
            out TrafficSegmentMeasurement result)
        {
            if (measurements != null)
            {
                int low = 0;
                int high = measurements.Length - 1;
                while (low <= high)
                {
                    int middle = low + ((high - low) / 2);
                    ushort currentId = measurements[middle].SegmentId;
                    if (currentId == segmentId)
                    {
                        result = measurements[middle];
                        return true;
                    }

                    if (currentId < segmentId)
                        low = middle + 1;
                    else
                        high = middle - 1;
                }
            }

            result = default(TrafficSegmentMeasurement);
            return false;
        }

        internal static bool TryGetSegmentSpeed(
            LaneTrafficSample[] samples,
            ushort segmentId,
            int minimumSamples,
            out float speed,
            out int sampleCount)
        {
            double weightedSpeed = 0d;
            sampleCount = 0;
            if (samples != null)
            {
                int start = FindFirstLaneSampleIndex(samples, segmentId);
                for (int i = start; i < samples.Length &&
                                    samples[i].SegmentId == segmentId; i++)
                {
                    LaneTrafficSample sample = samples[i];
                    if (!IsEligible(sample, minimumSamples))
                        continue;

                    int count = sample.SamplesInLastMeasurement;
                    sampleCount += count;
                    weightedSpeed +=
                        (double)sample.RelativeMeanSpeedTenThousandths * count;
                }
            }

            if (sampleCount == 0)
            {
                speed = 0f;
                return false;
            }

            speed = (float)(weightedSpeed / sampleCount);
            return true;
        }

        private static bool TryFindLane(
            LaneTrafficSample[] samples,
            ushort segmentId,
            uint laneId,
            int direction,
            out LaneTrafficSample result)
        {
            if (samples != null && laneId != 0)
            {
                int start = FindFirstLaneSampleIndex(samples, segmentId);
                for (int i = start; i < samples.Length &&
                                    samples[i].SegmentId == segmentId; i++)
                {
                    LaneTrafficSample sample = samples[i];
                    if (sample.LaneId == laneId &&
                        sample.LaneDirection == direction)
                    {
                        result = sample;
                        return true;
                    }
                }
            }

            result = default(LaneTrafficSample);
            return false;
        }

        private static int FindFirstLaneSampleIndex(
            LaneTrafficSample[] samples,
            ushort segmentId)
        {
            int low = 0;
            int high = samples.Length;
            while (low < high)
            {
                int middle = low + ((high - low) / 2);
                if (samples[middle].SegmentId < segmentId)
                    low = middle + 1;
                else
                    high = middle;
            }

            return low;
        }

        private static bool IsEligible(
            LaneTrafficSample sample,
            int minimumSamples)
        {
            return sample.LaneId != 0 &&
                   sample.SamplesInLastMeasurement >= minimumSamples;
        }

        private static int CountEligibleLaneSamples(
            LaneTrafficSample[] samples,
            int minimumSamples)
        {
            int count = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                if (IsEligible(samples[i], minimumSamples))
                    count++;
            }

            return count;
        }

        internal static void AddProblem(
            TrafficAnalysisReport report,
            TrafficProblemType type,
            TrafficProblemSeverity severity,
            ushort segmentId,
            ushort nodeId,
            uint laneId,
            int laneDirection,
            float confidence,
            int supportingWindows,
            string evidence,
            string action,
            string reason,
            TrafficProblemDetails details = null)
        {
            List<TrafficProblem> problems = report.Problems == null
                ? new List<TrafficProblem>()
                : new List<TrafficProblem>(report.Problems);
            if (problems.Count >= MaximumReportedProblems)
                return;

            TrafficProblem problem = new TrafficProblem
            {
                Type = type,
                Severity = severity,
                SegmentId = segmentId,
                NodeId = nodeId,
                RelatedSegmentId = details == null ? (ushort)0 : details.RelatedSegmentId,
                LaneId = laneId,
                RelatedLaneId = details == null ? 0 : details.RelatedLaneId,
                LaneDirection = laneDirection,
                ConfidenceScore = details != null &&
                                  details.ConfidenceCriteriaTotal > 0
                    ? (float)details.ConfidenceCriteriaMet /
                      details.ConfidenceCriteriaTotal
                    : Math.Max(0f, Math.Min(1f, confidence)),
                SupportingWindows = Math.Max(0, Math.Min(12, supportingWindows)),
                RequiredPersistenceWindows = details == null
                    ? 0
                    : Math.Max(0, details.RequiredPersistenceWindows),
                SampleSupportCount = details == null
                    ? 0
                    : Math.Max(0, details.SampleSupportCount),
                DataSources = details == null
                    ? InferDataSources(type)
                    : details.DataSources,
                FirstObservationUtc = details == null ||
                                      details.FirstObservationUtc == DateTime.MinValue
                    ? report.MeasurementTimeUtc
                    : details.FirstObservationUtc,
                LastObservationUtc = report.MeasurementTimeUtc,
                ConfidenceFactors = details == null
                    ? "See evidence and collection-quality counters; source freshness is unknown."
                    : details.ConfidenceFactors ??
                      (details.ConfidenceCriteriaMet + "/" +
                       details.ConfidenceCriteriaTotal +
                       " documented evidence checks passed; this is completeness, not probability."),
                ConfidenceCriteriaMet = details == null
                    ? 0
                    : Math.Max(0, details.ConfidenceCriteriaMet),
                ConfidenceCriteriaTotal = details == null
                    ? 0
                    : Math.Max(0, details.ConfidenceCriteriaTotal),
                Evidence = evidence ?? string.Empty,
                RecommendedAction = action ?? string.Empty,
                RecommendationReason = reason ?? string.Empty,
                ExpectedEffect = details == null ? null : details.ExpectedEffect,
                PotentialRisk = details == null ? null : details.PotentialRisk,
                VerificationSteps = details == null ? null : details.VerificationSteps
            };
            problem.CandidateId = CreateCandidateId(problem);
            problem.Priority = ClassifyPriority(
                problem,
                report.MinimumPersistenceWindows);
            SetRecommendationDetails(problem);
            problems.Add(problem);
            report.Problems = problems.ToArray();
        }

        private static string CreateCandidateId(TrafficProblem problem)
        {
            return ((int)problem.Type).ToString() + ":" +
                   problem.SegmentId.ToString(CultureInfo.InvariantCulture) + ":" +
                   problem.RelatedSegmentId.ToString(CultureInfo.InvariantCulture) + ":" +
                   problem.NodeId.ToString(CultureInfo.InvariantCulture) + ":" +
                   problem.LaneId.ToString(CultureInfo.InvariantCulture) + ":" +
                   problem.RelatedLaneId.ToString(CultureInfo.InvariantCulture) + ":" +
                   problem.LaneDirection.ToString(CultureInfo.InvariantCulture);
        }

        private static TrafficCandidatePriority ClassifyPriority(
            TrafficProblem problem,
            int minimumPersistenceWindows)
        {
            if (problem.Type == TrafficProblemType.InsufficientData ||
                problem.Type == TrafficProblemType.NoSignificantImbalance ||
                problem.ConfidenceScore < 0.4f)
                return TrafficCandidatePriority.Inconclusive;

            if ((problem.Severity == TrafficProblemSeverity.Severe &&
                 problem.SupportingWindows >= minimumPersistenceWindows &&
                 problem.ConfidenceScore >= 0.8f) ||
                problem.Type == TrafficProblemType.PersistentBottleneckCandidate &&
                problem.SupportingWindows >= minimumPersistenceWindows &&
                problem.ConfidenceScore >= 0.8f)
                return TrafficCandidatePriority.Critical;

            if (problem.Severity == TrafficProblemSeverity.Severe ||
                problem.Type == TrafficProblemType.PersistentCongestion ||
                problem.Type == TrafficProblemType.PersistentBottleneckCandidate)
                return TrafficCandidatePriority.High;

            if (problem.Type == TrafficProblemType.PotentialBottleneck ||
                problem.Type == TrafficProblemType.HighRawDensitySignal ||
                problem.Type == TrafficProblemType.LowCongestion)
                return TrafficCandidatePriority.Low;

            return TrafficCandidatePriority.Medium;
        }

        private static TrafficDataSource InferDataSources(TrafficProblemType type)
        {
            switch (type)
            {
                case TrafficProblemType.HighRawDensitySignal:
                    return TrafficDataSource.VanillaRawDensity;
                case TrafficProblemType.PotentialBottleneck:
                case TrafficProblemType.PersistentBottleneckCandidate:
                    return TrafficDataSource.VanillaRawDensity |
                           TrafficDataSource.SegmentTopology |
                           TrafficDataSource.HistoricalComparison;
                case TrafficProblemType.PossibleLaneImbalance:
                case TrafficProblemType.PossibleLaneBottleneck:
                    return TrafficDataSource.TmpeLaneSpeed |
                           TrafficDataSource.TmpeObservationCount |
                           TrafficDataSource.HistoricalComparison;
                case TrafficProblemType.PersistentCongestion:
                case TrafficProblemType.SevereCongestion:
                case TrafficProblemType.ModerateCongestion:
                case TrafficProblemType.LowCongestion:
                    return TrafficDataSource.VanillaRawDensity |
                           TrafficDataSource.TmpeLaneSpeed |
                           TrafficDataSource.TmpeObservationCount |
                           TrafficDataSource.HistoricalComparison;
                default:
                    return TrafficDataSource.None;
            }
        }

        private static void SetRecommendationDetails(TrafficProblem problem)
        {
            if (!string.IsNullOrEmpty(problem.ExpectedEffect))
                return;

            switch (problem.Type)
            {
                case TrafficProblemType.PossibleLaneImbalance:
                case TrafficProblemType.PossibleLaneBottleneck:
                    problem.ExpectedEffect =
                        "A manual review may identify whether lane assignments align with the observed speed difference; no improvement is assumed.";
                    problem.PotentialRisk =
                        "Changing arrows or connections can restrict legal movements or move queues to another lane/segment.";
                    problem.VerificationSteps =
                        "Check both lanes' permitted movements and the downstream segment; compare matched samples before considering a manual change.";
                    break;
                case TrafficProblemType.PotentialBottleneck:
                case TrafficProblemType.PersistentBottleneckCandidate:
                    problem.ExpectedEffect =
                        "Inspecting the connected segments may identify a capacity transition; this signal alone does not establish a cause.";
                    problem.PotentialRisk =
                        "A density difference may reflect different road geometry or sampling, not a queue or failed connection.";
                    problem.VerificationSteps =
                        "Inspect both segment records, their common node, scan coverage and available TM:PE speed samples.";
                    break;
                case TrafficProblemType.HighRawDensitySignal:
                    problem.ExpectedEffect =
                        "Collecting valid TM:PE samples can determine whether low speed accompanies the raw-density signal.";
                    problem.PotentialRisk =
                        "Treating raw density as occupancy or congestion percentage would overstate the evidence.";
                    problem.VerificationSteps =
                        "Wait for valid per-lane observations and compare later snapshots with the same network revision.";
                    break;
                default:
                    problem.ExpectedEffect =
                        "Further observation may clarify whether the measured signal persists.";
                    problem.PotentialRisk =
                        "The reported signal may be transient or caused by incomplete/stale telemetry.";
                    problem.VerificationSteps =
                        "Review metric units, sample support, timestamps and network revision before acting.";
                    break;
            }
        }

        private static int CountProblems(
            TrafficProblem[] problems,
            TrafficProblemType type)
        {
            int count = 0;
            for (int i = 0; i < problems.Length; i++)
            {
                if (problems[i].Type == type)
                    count++;
            }

            return count;
        }

        private static void SortAndLimitProblems(TrafficAnalysisReport report)
        {
            List<TrafficProblem> problems =
                new List<TrafficProblem>(report.Problems);
            problems.Sort(delegate(TrafficProblem left, TrafficProblem right)
            {
                int priority = right.Priority.CompareTo(left.Priority);
                if (priority != 0)
                    return priority;
                int severity = right.Severity.CompareTo(left.Severity);
                return severity != 0
                    ? severity
                    : right.ConfidenceScore.CompareTo(left.ConfidenceScore);
            });

            if (problems.Count > MaximumReportedProblems)
                problems.RemoveRange(
                    MaximumReportedProblems,
                    problems.Count - MaximumReportedProblems);

            report.Problems = problems.ToArray();
        }

        private static TrafficAnalysisOptions Normalize(
            TrafficAnalysisOptions options)
        {
            if (options == null)
                options = new TrafficAnalysisOptions();

            options.MinimumLaneSamples = Math.Max(1, Math.Min(100, options.MinimumLaneSamples));
            options.HighRawDensityThreshold = Math.Max(1, Math.Min(255, options.HighRawDensityThreshold));
            options.MinimumRawDensityDifference =
                Math.Max(1, Math.Min(255, options.MinimumRawDensityDifference));
            options.SlowRelativeSpeedThresholdTenThousandths =
                Math.Max(1000, Math.Min(9500, options.SlowRelativeSpeedThresholdTenThousandths));
            options.SevereRelativeSpeedThresholdTenThousandths =
                Math.Max(500, Math.Min(
                    options.SlowRelativeSpeedThresholdTenThousandths - 1,
                    options.SevereRelativeSpeedThresholdTenThousandths));
            options.LaneSpeedDifferenceThresholdTenThousandths =
                Math.Max(250, Math.Min(8000, options.LaneSpeedDifferenceThresholdTenThousandths));
            options.MinimumPersistentWindows =
                Math.Max(2, Math.Min(12, options.MinimumPersistentWindows));
            options.MaximumComparisonGapSeconds =
                Math.Max(120, Math.Min(86400, options.MaximumComparisonGapSeconds));
            return options;
        }

    }
}
