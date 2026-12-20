namespace TrafficOptimizer.Models
{
    public struct TrafficSegmentMeasurement
    {
        public ushort SegmentId { get; private set; }
        public int ObservedVehicleCount { get; private set; }
        public int VehicleLaneCount { get; private set; }
        public byte VanillaTrafficDensityRaw { get; private set; }

        public ushort StartNodeId { get; private set; }
        public ushort EndNodeId { get; private set; }
        public ushort AdjacentJunctionNodeId { get; private set; }

        public TrafficSegmentMeasurement(
            ushort segmentId,
            int observedVehicleCount,
            int vehicleLaneCount,
            byte vanillaTrafficDensityRaw,
            ushort startNodeId,
            ushort endNodeId,
            ushort adjacentJunctionNodeId)
        {
            SegmentId = segmentId;
            ObservedVehicleCount = observedVehicleCount;
            VehicleLaneCount = vehicleLaneCount;
            VanillaTrafficDensityRaw = vanillaTrafficDensityRaw;
            StartNodeId = startNodeId;
            EndNodeId = endNodeId;
            AdjacentJunctionNodeId = adjacentJunctionNodeId;
        }
    }
}
