using System;

namespace TrafficOptimizer.Models
{
    public enum TrafficProblemType
    {
        InsufficientData = 0,
        LowCongestion = 1,
        ModerateCongestion = 2,
        SevereCongestion = 3,
        PersistentCongestion = 4,
        PotentialBottleneck = 5,
        PossibleLaneImbalance = 6,
        PossibleLaneBottleneck = 7,
        NoSignificantImbalance = 8,
        HighRawDensitySignal = 9,
        PersistentBottleneckCandidate = 10
    }

    public enum TrafficProblemSeverity
    {
        Information = 0,
        Low = 1,
        Moderate = 2,
        Severe = 3
    }

    public enum TrafficCandidatePriority
    {
        Inconclusive = 0,
        Low = 1,
        Medium = 2,
        High = 3,
        Critical = 4
    }

    [Flags]
    public enum TrafficDataSource
    {
        None = 0,
        VanillaRawDensity = 1,
        TmpeLaneSpeed = 2,
        TmpeObservationCount = 4,
        VehicleBuffer = 8,
        SegmentTopology = 16,
        HistoricalComparison = 32
    }

    public sealed class TrafficProblem
    {
        public string CandidateId { get; set; }
        public TrafficProblemType Type { get; set; }
        public TrafficProblemSeverity Severity { get; set; }
        public TrafficCandidatePriority Priority { get; set; }
        public ushort SegmentId { get; set; }
        public ushort RelatedSegmentId { get; set; }
        public ushort NodeId { get; set; }
        public uint LaneId { get; set; }
        public uint RelatedLaneId { get; set; }
        public int LaneDirection { get; set; }
        public float ConfidenceScore { get; set; }
        public string ConfidenceFactors { get; set; }
        public int SupportingWindows { get; set; }
        public int SampleSupportCount { get; set; }
        public int RequiredPersistenceWindows { get; set; }
        public TrafficDataSource DataSources { get; set; }
        public DateTime FirstObservationUtc { get; set; }
        public DateTime LastObservationUtc { get; set; }
        public string Evidence { get; set; }
        public string RecommendedAction { get; set; }
        public string RecommendationReason { get; set; }
        public string ExpectedEffect { get; set; }
        public string PotentialRisk { get; set; }
        public string VerificationSteps { get; set; }
        public int ConfidenceCriteriaMet { get; set; }
        public int ConfidenceCriteriaTotal { get; set; }
    }

    public sealed class TrafficProblemDetails
    {
        public ushort RelatedSegmentId { get; set; }
        public uint RelatedLaneId { get; set; }
        public TrafficDataSource DataSources { get; set; }
        public DateTime FirstObservationUtc { get; set; }
        public int SampleSupportCount { get; set; }
        public string ConfidenceFactors { get; set; }
        public string ExpectedEffect { get; set; }
        public string PotentialRisk { get; set; }
        public string VerificationSteps { get; set; }
        public int ConfidenceCriteriaMet { get; set; }
        public int ConfidenceCriteriaTotal { get; set; }
        public int RequiredPersistenceWindows { get; set; }
    }
}
