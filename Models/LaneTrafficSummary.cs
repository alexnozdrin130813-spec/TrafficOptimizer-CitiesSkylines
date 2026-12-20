using System;

namespace TrafficOptimizer.Models
{
    public sealed class LaneTrafficSummary
    {
        public bool ApiAvailable { get; set; }
        public ulong ReadFrame { get; set; }
        public DateTime ReadTimeUtc { get; set; }
        public bool LaneSampleStorageComplete { get; set; }
        public int ExpectedCarLaneCount { get; set; }
        public int LaneReadsAttempted { get; set; }
        public int LanesWithoutRecentSamples { get; set; }
        public int LaneReadFailures { get; set; }
        public int InvalidLaneChains { get; set; }
        public int InvalidSegments { get; set; }
        public string ApiStatus { get; set; }
        public int LanesWithRecentSamples { get; set; }
        public long RecentVehicleSamples { get; set; }
        public double SampleWeightedRelativeMeanSpeedTenThousandths { get; set; }
    }

    public enum LaneTrafficReadStatus
    {
        Available = 0,
        NoRecentSample = 1,
        ApiUnavailable = 2,
        InvalidLane = 3,
        ReadFailed = 4
    }
}
