namespace TrafficOptimizer.Models
{
    public sealed class TrafficAnalysisOptions
    {
        public TrafficAnalysisOptions()
        {
            MinimumLaneSamples = 5;
            HighRawDensityThreshold = 128;
            MinimumRawDensityDifference = 32;
            SlowRelativeSpeedThresholdTenThousandths = 6500;
            SevereRelativeSpeedThresholdTenThousandths = 3500;
            LaneSpeedDifferenceThresholdTenThousandths = 1500;
            MinimumPersistentWindows = 3;
            MaximumComparisonGapSeconds = 1800;
        }

        public TrafficAnalysisMode Mode { get; set; }
        public int MinimumLaneSamples { get; set; }
        public int HighRawDensityThreshold { get; set; }
        public int MinimumRawDensityDifference { get; set; }
        public int SlowRelativeSpeedThresholdTenThousandths { get; set; }
        public int SevereRelativeSpeedThresholdTenThousandths { get; set; }
        public int LaneSpeedDifferenceThresholdTenThousandths { get; set; }
        public int MinimumPersistentWindows { get; set; }
        public int MaximumComparisonGapSeconds { get; set; }
    }
}
