namespace TrafficOptimizer.Models
{
    public struct LaneTrafficSample
    {
        public ushort SegmentId { get; private set; }
        public uint LaneId { get; private set; }
        public byte LaneIndex { get; private set; }
        public int LaneDirection { get; private set; }
        public ushort SamplesInCurrentBuffer { get; private set; }
        public ushort SamplesInLastMeasurement { get; private set; }
        public ushort MaximumSamplesObserved { get; private set; }
        public ushort RelativeMeanSpeedTenThousandths { get; private set; }

        public LaneTrafficSample(
            ushort segmentId,
            uint laneId,
            byte laneIndex,
            int laneDirection,
            ushort samplesInCurrentBuffer,
            ushort samplesInLastMeasurement,
            ushort maximumSamplesObserved,
            ushort relativeMeanSpeedTenThousandths)
        {
            SegmentId = segmentId;
            LaneId = laneId;
            LaneIndex = laneIndex;
            LaneDirection = laneDirection;
            SamplesInCurrentBuffer = samplesInCurrentBuffer;
            SamplesInLastMeasurement = samplesInLastMeasurement;
            MaximumSamplesObserved = maximumSamplesObserved;
            RelativeMeanSpeedTenThousandths = relativeMeanSpeedTenThousandths;
        }

        public LaneTrafficSample(
            ushort segmentId,
            byte laneIndex,
            int laneDirection,
            ushort samplesInCurrentBuffer,
            ushort samplesInLastMeasurement,
            ushort maximumSamplesObserved,
            ushort relativeMeanSpeedTenThousandths)
            : this(
                segmentId,
                0,
                laneIndex,
                laneDirection,
                samplesInCurrentBuffer,
                samplesInLastMeasurement,
                maximumSamplesObserved,
                relativeMeanSpeedTenThousandths)
        {
        }
    }
}
