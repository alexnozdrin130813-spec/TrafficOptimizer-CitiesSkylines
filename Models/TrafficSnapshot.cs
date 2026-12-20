using System;

namespace TrafficOptimizer.Models
{
    /// <summary>
    /// Снимок состояния трафика города.
    /// Создается во время анализа.
    /// </summary>
    public class TrafficSnapshot
    {
        public TrafficSnapshot()
        {
            CityPopulation = -1;
            SegmentMeasurements = new TrafficSegmentMeasurement[0];
            TmpeLaneSamples = new LaneTrafficSample[0];
            Diagnostics = new TrafficProblem[0];
        }

        /// <summary>
        /// Количество дорог.
        /// </summary>
        public int RoadCount
        {
            get;
            set;
        }

        public int RoadSegmentsScanned { get; set; }
        public int RoadSegmentsAvailable { get; set; }
        public bool IsRoadScanComplete { get; set; }
        public int AnalysisMode { get; set; }


        /// <summary>
        /// Created vehicle records found in the scanned buffer slots; not necessarily the city total.
        /// </summary>
        public int VehicleCount
        {
            get;
            set;
        }

        public int CitizenCarCount { get; set; }
        public int CargoVehicleCount { get; set; }
        public int PublicTransportVehicleCount { get; set; }
        public int EmergencyVehicleCount { get; set; }
        public int ServiceVehicleCount { get; set; }
        public int UnknownVehicleCount { get; set; }

        public int VehicleSlotsScanned
        {
            get;
            set;
        }

        public int VehicleSlotsAvailable
        {
            get;
            set;
        }

        public int VehicleReadFailures
        {
            get;
            set;
        }

        public bool IsVehicleScanComplete
        {
            get;
            set;
        }


        /// <summary>
        /// Count of candidate segments based on the vehicle-count-per-lane proxy.
        /// </summary>
        public int VehicleCountHotspotCandidateCount
        {
            get;
            set;
        }


        /// <summary>
        /// Средняя скорость транспорта.
        /// </summary>
        public float AverageSpeed
        {
            get;
            set;
        }


        /// <summary>
        /// Average point-in-time observed vehicles per vehicle lane.
        /// This is not a physical congestion percentage.
        /// </summary>
        public float AverageObservedVehiclesPerVehicleLane
        {
            get;
            set;
        }


        /// <summary>
        /// Время создания снимка.
        /// </summary>
        public ulong Frame
        {
            get;
            set;
        }

        public int NetworkRevision
        {
            get;
            set;
        }

        public DateTime MeasurementTimeUtc
        {
            get;
            set;
        }

        public int CityPopulation
        {
            get;
            set;
        }

        public TrafficSegmentMeasurement[] SegmentMeasurements
        {
            get;
            set;
        }

        public LaneTrafficSample[] TmpeLaneSamples
        {
            get;
            set;
        }

        public TrafficProblem[] Diagnostics { get; set; }

        public TrafficAnalysisReport AnalysisReport { get; set; }

        public bool TmpeLaneSampleStorageComplete
        {
            get;
            set;
        }

        public float AverageVanillaTrafficDensityRaw
        {
            get;
            set;
        }

        public int VanillaTrafficDensitySegmentCount
        {
            get;
            set;
        }

        public bool TmpeLaneTelemetryApiAvailable
        {
            get;
            set;
        }

        public string TmpeLaneTelemetryStatus { get; set; }
        public ulong TmpeTelemetryReadFrame { get; set; }
        public DateTime TmpeTelemetryReadTimeUtc { get; set; }
        public int TmpeExpectedCarLaneCount { get; set; }
        public int TmpeLaneReadsAttempted { get; set; }
        public int TmpeLanesWithoutRecentSamples { get; set; }
        public int TmpeLaneReadFailures { get; set; }
        public int TmpeInvalidLaneChains { get; set; }
        public int TmpeSegmentsUnavailable { get; set; }

        public int TmpeLanesWithRecentSamples
        {
            get;
            set;
        }

        public long TmpeRecentVehicleSamples
        {
            get;
            set;
        }

        public double TmpeSampleWeightedRelativeMeanSpeedTenThousandths
        {
            get;
            set;
        }

    }

}