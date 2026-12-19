namespace TrafficOptimizer.Models
{
    public enum TrafficTrendDirection
    {
        Inconclusive = 0,
        Rising = 1,
        Stable = 2,
        Falling = 3
    }

    public sealed class TrafficSegmentTrend
    {
        public ushort SegmentId { get; set; }
        public ushort AdjacentJunctionNodeId { get; set; }
        public int MatchedWindows { get; set; }
        public float CurrentVanillaDensityRaw { get; set; }
        public float BaselineVanillaDensityRaw { get; set; }
        public float VanillaDensityChangeRaw { get; set; }
        public TrafficTrendDirection VanillaDensityTrend { get; set; }
        public bool HasTmpeSpeedTrend { get; set; }
        public float CurrentTmpeRelativeSpeedTenThousandths { get; set; }
        public float BaselineTmpeRelativeSpeedTenThousandths { get; set; }
        public float TmpeRelativeSpeedChangeTenThousandths { get; set; }
        public TrafficTrendDirection TmpeRelativeSpeedTrend { get; set; }
        public bool HasVehicleRecordTrend { get; set; }
        public float CurrentObservedVehicleRecords { get; set; }
        public float BaselineObservedVehicleRecords { get; set; }
        public TrafficTrendDirection VehicleRecordTrend { get; set; }
        public float ConfidenceScore { get; set; }
    }
}
