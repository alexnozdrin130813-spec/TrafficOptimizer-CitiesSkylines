using System;

namespace TrafficOptimizer.Models
{
    public sealed class TrafficAnalysisReport
    {
        public TrafficAnalysisReport()
        {
            Problems = new TrafficProblem[0];
            SegmentTrends = new TrafficSegmentTrend[0];
            ComparisonSummary = new DiagnosticComparisonSummary();
            MeasurementTimeUtc = DateTime.MinValue;
            ConfidenceMeaning =
                "Evidence coverage = the unweighted mean of segment coverage, TM:PE API availability, observed/expected car lanes, complete vehicle-buffer scan, matched segment coverage, and known TM:PE sample age. It is not a probability or a causal-effect estimate.";
        }

        public ulong Frame { get; set; }
        public DateTime MeasurementTimeUtc { get; set; }
        public int NetworkRevision { get; set; }
        public int SegmentsAnalyzed { get; set; }
        public int SegmentsAvailable { get; set; }
        public bool SegmentScanComplete { get; set; }
        public bool VehicleScanComplete { get; set; }
        public bool LaneTelemetryApiAvailable { get; set; }
        public bool LaneSampleAgeKnown { get; set; }
        public bool LaneSampleStorageComplete { get; set; }
        public string LaneTelemetryStatus { get; set; }
        public ulong LaneTelemetryReadFrame { get; set; }
        public DateTime LaneTelemetryReadTimeUtc { get; set; }
        public int ExpectedCarLanes { get; set; }
        public int LaneReadsAttempted { get; set; }
        public int LanesWithoutRecentSamples { get; set; }
        public int LaneReadFailures { get; set; }
        public int InvalidLaneChains { get; set; }
        public int LaneSegmentsUnavailable { get; set; }
        public int LanesWithRecentSamples { get; set; }
        public int ComparableHistoryWindows { get; set; }
        public int MinimumPersistenceWindows { get; set; }
        public int PersistentCongestionCount { get; set; }
        public int PotentialBottleneckCount { get; set; }
        public int LaneImbalanceCount { get; set; }
        public float ConfidenceScore { get; set; }
        public string ConfidenceMeaning { get; set; }
        public TrafficProblem[] Problems { get; set; }
        public TrafficSegmentTrend[] SegmentTrends { get; set; }
        public DiagnosticComparisonSummary ComparisonSummary { get; set; }
    }
}
