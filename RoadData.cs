namespace TrafficOptimizer.Models
{
    /// <summary>
    /// Данные дорожного сегмента.
    /// </summary>
    public class RoadData
    {

        /// <summary>
        /// ID сегмента в игре.
        /// </summary>
        public ushort SegmentId
        {
            get;
            set;
        }

        public ushort StartNodeId { get; set; }

        public ushort EndNodeId { get; set; }

        public ushort AdjacentJunctionNodeId { get; set; }

        public bool TouchesJunction { get; set; }


        /// <summary>
        /// Количество полос.
        /// </summary>
        public int LaneCount
        {
            get;
            set;
        }


        /// <summary>
        /// Created vehicle records found for this segment within the scanned vehicle-buffer prefix.
        /// </summary>
        public int VehicleCount
        {
            get;
            set;
        }


        /// <summary>
        /// Средняя скорость.
        /// </summary>
        public float AverageSpeed
        {
            get;
            set;
        }


        /// <summary>
        /// Point-in-time observed vehicles per vehicle lane; not a percentage or occupancy.
        /// </summary>
        public float ObservedVehiclesPerVehicleLane
        {
            get;
            set;
        }

        /// <summary>
        /// Candidate based only on the observed vehicle-count-per-lane proxy.
        /// </summary>
        public bool IsVehicleCountHotspotCandidate
        {
            get;
            set;
        }

        public byte VanillaTrafficDensityRaw
        {
            get;
            set;
        }

    }
}