using System;

namespace TrafficOptimizer.Models
{
    public enum DiagnosticComparisonStatus
    {
        NoPriorSnapshots = 0,
        NoComparableSnapshots = 1,
        ComparableSnapshots = 2
    }

    public sealed class DiagnosticComparisonSummary
    {
        public DiagnosticComparisonSummary()
        {
            Status = DiagnosticComparisonStatus.NoPriorSnapshots;
            FirstComparableTimeUtc = DateTime.MinValue;
            LastComparableTimeUtc = DateTime.MinValue;
            ControlSegmentsUsed = false;
            CausalEffectEstimated = false;
            PopulationKnown = false;
            SimulationAccuracyKnown = false;
            Limitations =
                "Diagnostic comparisons are not controlled experiments. No control segments or intervention outcomes are recorded.";
        }

        public DiagnosticComparisonStatus Status { get; set; }
        public int PriorSnapshotsConsidered { get; set; }
        public int ComparableSnapshots { get; set; }
        public int RejectedForNetworkRevision { get; set; }
        public int RejectedForAnalysisMode { get; set; }
        public int RejectedForMissingTime { get; set; }
        public int RejectedForTimeGap { get; set; }
        public int RejectedForNonPositiveGap { get; set; }
        public int MatchedSegments { get; set; }
        public int MatchedLanes { get; set; }
        public DateTime FirstComparableTimeUtc { get; set; }
        public DateTime LastComparableTimeUtc { get; set; }
        public bool PopulationKnown { get; set; }
        public bool SimulationAccuracyKnown { get; set; }
        public bool ControlSegmentsUsed { get; set; }
        public bool CausalEffectEstimated { get; set; }
        public string Limitations { get; set; }
    }
}
