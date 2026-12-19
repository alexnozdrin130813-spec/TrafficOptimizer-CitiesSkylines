using System;
using System.Collections.Generic;
using System.Globalization;
using TrafficOptimizer.Models;
using TrafficOptimizer.Services;

namespace TrafficOptimizer.Utils
{
    public static class BottleneckAnalyzer
    {
        private const int RelativeSpeedLowCongestionThreshold = 8000;

        public static void AnalyzeSegment(
            TrafficAnalysisReport report,
            TrafficSnapshot current,
            TrafficSegmentMeasurement segment,
            TrafficSegmentTrend trend,
            LaneTrafficSample[] currentLaneSamples,
            List<TrafficSnapshot> comparable,
            TrafficAnalysisOptions options)
        {
            if (segment.VanillaTrafficDensityRaw <
                options.HighRawDensityThreshold)
                return;

            float currentSpeed;
            int currentSamples;
            bool hasCurrentSpeed = TrafficDiagnosticsAnalyzer.TryGetSegmentSpeed(
                currentLaneSamples,
                segment.SegmentId,
                options.MinimumLaneSamples,
                out currentSpeed,
                out currentSamples);

            if (!hasCurrentSpeed)
            {
                TrafficDiagnosticsAnalyzer.AddProblem(
                    report,
                    TrafficProblemType.HighRawDensitySignal,
                    TrafficProblemSeverity.Low,
                    segment.SegmentId,
                    segment.AdjacentJunctionNodeId,
                    0,
                    -1,
                    0.35f,
                    0,
                    "Vanilla traffic-density raw byte is " +
                    segment.VanillaTrafficDensityRaw +
                    "; no sufficient TM:PE lane-speed sample supports a congestion classification.",
                    "Inspect this segment and collect valid lane telemetry before prioritizing an intervention.",
                    "Raw density is a separate game signal, not a percentage; the vehicle-count proxy is not used as occupancy.",
                    new TrafficProblemDetails
                    {
                        DataSources = TrafficDataSource.VanillaRawDensity,
                        ConfidenceCriteriaMet = 1,
                        ConfidenceCriteriaTotal = 5,
                        ConfidenceFactors = "Raw-density threshold passed; lane-speed, persistence, completeness and freshness evidence are insufficient.",
                        ExpectedEffect = "Collecting valid TM:PE observations may determine whether the raw-density signal coincides with slow traffic.",
                        PotentialRisk = "Raw density alone may be misread as occupancy or a queue.",
                        VerificationSteps = "Check API status and sample counters, then compare this segment in a later same-revision snapshot."
                    });
                return;
            }

            int lowSpeedThreshold = Math.Max(
                RelativeSpeedLowCongestionThreshold,
                options.SlowRelativeSpeedThresholdTenThousandths);
            if (currentSpeed > lowSpeedThreshold)
                return;

            int support = 1;
            float previousSpeedTotal = 0f;
            int previousSpeedWindows = 0;
            DateTime firstObservation = current.MeasurementTimeUtc;
            for (int i = 0; i < comparable.Count; i++)
            {
                TrafficSnapshot prior = comparable[i];
                TrafficSegmentMeasurement priorSegment;
                if (!TrafficDiagnosticsAnalyzer.TryFindSegment(
                        prior.SegmentMeasurements,
                        segment.SegmentId,
                        out priorSegment) ||
                    priorSegment.VanillaTrafficDensityRaw <
                        options.HighRawDensityThreshold)
                    continue;

                float priorSpeed;
                int priorSamples;
                if (!TrafficDiagnosticsAnalyzer.TryGetSegmentSpeed(
                        prior.TmpeLaneSamples,
                        segment.SegmentId,
                        options.MinimumLaneSamples,
                        out priorSpeed,
                        out priorSamples) ||
                    priorSpeed > lowSpeedThreshold)
                    continue;

                support++;
                previousSpeedTotal += priorSpeed;
                previousSpeedWindows++;
                if (prior.MeasurementTimeUtc < firstObservation)
                    firstObservation = prior.MeasurementTimeUtc;
            }

            TrafficProblemType type;
            TrafficProblemSeverity severity;
            if (support >= options.MinimumPersistentWindows)
            {
                type = TrafficProblemType.PersistentCongestion;
                severity = currentSpeed <=
                           options.SevereRelativeSpeedThresholdTenThousandths
                    ? TrafficProblemSeverity.Severe
                    : TrafficProblemSeverity.Moderate;
            }
            else if (currentSpeed <=
                     options.SevereRelativeSpeedThresholdTenThousandths)
            {
                type = TrafficProblemType.SevereCongestion;
                severity = TrafficProblemSeverity.Severe;
            }
            else if (currentSpeed <=
                     options.SlowRelativeSpeedThresholdTenThousandths)
            {
                type = TrafficProblemType.ModerateCongestion;
                severity = TrafficProblemSeverity.Moderate;
            }
            else
            {
                type = TrafficProblemType.LowCongestion;
                severity = TrafficProblemSeverity.Low;
            }

            int confidenceCriteriaMet = 3;
            if (support >= options.MinimumPersistentWindows)
                confidenceCriteriaMet++;
            if (current.IsRoadScanComplete)
                confidenceCriteriaMet++;
            if (current.TmpeLaneSampleStorageComplete)
                confidenceCriteriaMet++;
            int confidenceCriteriaTotal = 7;
            float confidence =
                (float)confidenceCriteriaMet / confidenceCriteriaTotal;

            string evidence =
                "Vanilla density raw=" + segment.VanillaTrafficDensityRaw +
                " (configured raw-byte threshold=" +
                options.HighRawDensityThreshold +
                "); TM:PE sample-weighted relative mean speed=" +
                currentSpeed.ToString("F0", CultureInfo.InvariantCulture) +
                "/10000, observations=" + currentSamples +
                "; qualifying same-revision windows=" + support + ".";
            if (previousSpeedWindows > 0)
            {
                evidence += " Prior qualifying speed mean=" +
                            (previousSpeedTotal / previousSpeedWindows)
                                .ToString("F0", CultureInfo.InvariantCulture) +
                            "/10000.";
            }

            TrafficDiagnosticsAnalyzer.AddProblem(
                report,
                type,
                severity,
                segment.SegmentId,
                segment.AdjacentJunctionNodeId,
                0,
                -1,
                Math.Min(1f, confidence),
                support,
                evidence,
                "Review nearby junction movements, lane arrows, and adjacent segments; do not change the network automatically.",
                "The classification requires elevated raw vanilla density and adequate TM:PE speed observations. Relative speed is not km/h, and vehicle count is not occupancy.",
                new TrafficProblemDetails
                {
                    DataSources = TrafficDataSource.VanillaRawDensity |
                                  TrafficDataSource.TmpeLaneSpeed |
                                  TrafficDataSource.TmpeObservationCount |
                                  (support > 1
                                      ? TrafficDataSource.HistoricalComparison
                                      : TrafficDataSource.None),
                    FirstObservationUtc = firstObservation,
                    SampleSupportCount = currentSamples,
                    RequiredPersistenceWindows = options.MinimumPersistentWindows,
                    ConfidenceCriteriaMet = confidenceCriteriaMet,
                    ConfidenceCriteriaTotal = confidenceCriteriaTotal,
                    ConfidenceFactors =
                        "Equal evidence checks: raw density threshold, minimum lane sample support, low relative-speed threshold, configured persistence, complete segment scan, complete lane storage, known source age. " +
                        confidenceCriteriaMet + "/" + confidenceCriteriaTotal +
                        " passed; TM:PE source age is unavailable.",
                    ExpectedEffect = "Manual review may identify whether low relative speed coincides with elevated raw density; no cause or improvement is assumed.",
                    PotentialRisk = "The signals do not prove a queue or junction cause; lane changes can redirect traffic and affect other vehicle classes.",
                    VerificationSteps = "Inspect segment and adjacent roads, verify sample support and network revision, and compare several later windows before any manual change."
                });
        }

        public static void AnalyzePotentialBottlenecks(
            TrafficAnalysisReport report,
            TrafficSegmentMeasurement[] segments,
            TrafficSnapshot currentSnapshot,
            LaneTrafficSample[] currentLaneSamples,
            List<TrafficSnapshot> comparable,
            TrafficAnalysisOptions options)
        {
            Dictionary<ushort, List<TrafficSegmentMeasurement>> byNode =
                new Dictionary<ushort, List<TrafficSegmentMeasurement>>();
            for (int i = 0; i < segments.Length; i++)
            {
                AddSegmentToNode(byNode, segments[i].StartNodeId, segments[i]);
                if (segments[i].EndNodeId != segments[i].StartNodeId)
                    AddSegmentToNode(byNode, segments[i].EndNodeId, segments[i]);
            }

            for (int i = 0; i < segments.Length; i++)
            {
                TrafficSegmentMeasurement currentSegment = segments[i];
                for (int nodeIndex = 0; nodeIndex < 2; nodeIndex++)
                {
                    ushort nodeId = nodeIndex == 0
                        ? currentSegment.StartNodeId
                        : currentSegment.EndNodeId;
                    if (nodeId == 0 ||
                        (nodeIndex == 1 &&
                         nodeId == currentSegment.StartNodeId))
                        continue;

                    List<TrafficSegmentMeasurement> adjacentSegments;
                    if (!byNode.TryGetValue(nodeId, out adjacentSegments))
                        continue;

                    for (int j = 0; j < adjacentSegments.Count; j++)
                    {
                        TrafficSegmentMeasurement adjacent = adjacentSegments[j];
                        if (adjacent.SegmentId == currentSegment.SegmentId ||
                            currentSegment.SegmentId > adjacent.SegmentId)
                            continue;

                        TrafficSegmentMeasurement highDensity =
                            currentSegment.VanillaTrafficDensityRaw >=
                            adjacent.VanillaTrafficDensityRaw
                                ? currentSegment
                                : adjacent;
                        TrafficSegmentMeasurement lowDensity =
                            highDensity.SegmentId == currentSegment.SegmentId
                                ? adjacent
                                : currentSegment;
                        int difference = highDensity.VanillaTrafficDensityRaw -
                                         lowDensity.VanillaTrafficDensityRaw;
                        if (difference < options.MinimumRawDensityDifference)
                            continue;

                        int support = 1;
                        DateTime firstObservation =
                            currentSnapshot.MeasurementTimeUtc;
                        for (int priorIndex = 0;
                             priorIndex < comparable.Count;
                             priorIndex++)
                        {
                            TrafficSegmentMeasurement priorHigh;
                            TrafficSegmentMeasurement priorLow;
                            if (!TrafficDiagnosticsAnalyzer.TryFindSegment(
                                    comparable[priorIndex].SegmentMeasurements,
                                    highDensity.SegmentId,
                                    out priorHigh) ||
                                !TrafficDiagnosticsAnalyzer.TryFindSegment(
                                    comparable[priorIndex].SegmentMeasurements,
                                    lowDensity.SegmentId,
                                    out priorLow) ||
                                priorHigh.VanillaTrafficDensityRaw -
                                priorLow.VanillaTrafficDensityRaw <
                                options.MinimumRawDensityDifference)
                                continue;

                            support++;
                            if (comparable[priorIndex].MeasurementTimeUtc <
                                firstObservation)
                                firstObservation =
                                    comparable[priorIndex].MeasurementTimeUtc;
                        }

                        float highSpeed;
                        float lowSpeed;
                        int highSamples;
                        int lowSamples;
                        bool highHasSpeed =
                            TrafficDiagnosticsAnalyzer.TryGetSegmentSpeed(
                                currentLaneSamples,
                                highDensity.SegmentId,
                                options.MinimumLaneSamples,
                                out highSpeed,
                                out highSamples);
                        bool lowHasSpeed =
                            TrafficDiagnosticsAnalyzer.TryGetSegmentSpeed(
                                currentLaneSamples,
                                lowDensity.SegmentId,
                                options.MinimumLaneSamples,
                                out lowSpeed,
                                out lowSamples);
                        bool hasSpeedSupport = highHasSpeed && lowHasSpeed;

                        bool persistent =
                            support >= options.MinimumPersistentWindows;
                        int confidenceCriteriaMet = 2;
                        if (persistent)
                            confidenceCriteriaMet++;
                        if (currentSnapshot.IsRoadScanComplete)
                            confidenceCriteriaMet++;
                        if (hasSpeedSupport)
                            confidenceCriteriaMet++;
                        if (currentSnapshot.TmpeLaneSampleStorageComplete)
                            confidenceCriteriaMet++;
                        float confidence = confidenceCriteriaMet / 7f;
                        TrafficProblemType type = persistent
                            ? TrafficProblemType.PersistentBottleneckCandidate
                            : TrafficProblemType.PotentialBottleneck;
                        TrafficDataSource dataSources =
                            TrafficDataSource.VanillaRawDensity |
                            TrafficDataSource.SegmentTopology;
                        if (support > 1)
                            dataSources |= TrafficDataSource.HistoricalComparison;
                        if (hasSpeedSupport)
                            dataSources |= TrafficDataSource.TmpeLaneSpeed |
                                           TrafficDataSource.TmpeObservationCount;

                        string evidence =
                            "Connected segment raw density: " +
                            highDensity.SegmentId + "=" +
                            highDensity.VanillaTrafficDensityRaw + ", " +
                            lowDensity.SegmentId + "=" +
                            lowDensity.VanillaTrafficDensityRaw +
                            "; difference=" + difference +
                            "; shared node=" + nodeId +
                            "; same-pair supporting windows=" + support + ".";
                        if (hasSpeedSupport)
                            evidence += " TM:PE relative-speed observations are available for both segments (" +
                                        highSamples + " and " + lowSamples +
                                        "); speeds=" +
                                        highSpeed.ToString("F0", CultureInfo.InvariantCulture) +
                                        "/" +
                                        lowSpeed.ToString("F0", CultureInfo.InvariantCulture) +
                                        " per 10000.";

                        TrafficDiagnosticsAnalyzer.AddProblem(
                            report,
                            type,
                            TrafficProblemSeverity.Low,
                            highDensity.SegmentId,
                            nodeId,
                            0,
                            -1,
                            confidence,
                            support,
                            evidence,
                            "Inspect both connected segments and their shared node; check the downstream capacity and movement restrictions.",
                            "A spatial raw-density discontinuity is not proof of a queue, failed connection, or causal bottleneck.",
                            new TrafficProblemDetails
                            {
                                RelatedSegmentId = lowDensity.SegmentId,
                                DataSources = dataSources,
                                FirstObservationUtc = firstObservation,
                                SampleSupportCount = hasSpeedSupport
                                    ? highSamples + lowSamples
                                    : 0,
                                RequiredPersistenceWindows =
                                    options.MinimumPersistentWindows,
                                ConfidenceCriteriaMet = confidenceCriteriaMet,
                                ConfidenceCriteriaTotal = 7,
                                ConfidenceFactors =
                                    "Equal evidence checks: connected segment identities, configured density gap, repeated same-pair gap, complete segment scan, speed samples on both segments, complete lane storage, known source age. " +
                                    confidenceCriteriaMet +
                                    "/7 passed; TM:PE source age is unavailable.",
                                ExpectedEffect = "Review may clarify whether the density transition coincides with a speed drop; the spatial signal alone cannot identify a cause.",
                                PotentialRisk = "Raw density may differ due to geometry or measurement timing; changing a node could restrict legal routes or shift queues.",
                                VerificationSteps = "Inspect both segments and the shared node, compare later same-revision windows, and verify TM:PE samples before considering any manual action."
                            });
                    }
                }
            }
        }

        private static void AddSegmentToNode(
            Dictionary<ushort, List<TrafficSegmentMeasurement>> byNode,
            ushort nodeId,
            TrafficSegmentMeasurement segment)
        {
            if (nodeId == 0)
                return;

            List<TrafficSegmentMeasurement> connected;
            if (!byNode.TryGetValue(nodeId, out connected))
            {
                connected = new List<TrafficSegmentMeasurement>(4);
                byNode.Add(nodeId, connected);
            }

            connected.Add(segment);
        }
    }
}
