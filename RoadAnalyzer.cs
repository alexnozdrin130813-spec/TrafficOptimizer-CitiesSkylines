using System;
using System.Collections.Generic;
using ColossalFramework;
using TrafficOptimizer.Core;
using TrafficOptimizer.Models;
using TrafficOptimizer.Patches;

namespace TrafficOptimizer.Utils
{
    /// <summary>
    /// Анализатор дорожной сети.
    /// Получает реальные данные из NetManager.
    /// </summary>
    public static class RoadAnalyzer
    {
        private static readonly List<RoadData> _roads =
            new List<RoadData>(4096);

        private static readonly HashSet<ushort> _prioritySegments =
            new HashSet<ushort>();

        private static readonly HashSet<ushort> _junctionNodes =
            new HashSet<ushort>();

        private static readonly List<ushort> _allSegments =
            new List<ushort>(4096);

        private static readonly Comparison<RoadData> RoadIdComparison =
            delegate(RoadData left, RoadData right)
            {
                return left.SegmentId.CompareTo(right.SegmentId);
            };

        private static bool _cacheValid;
        private static bool _prioritySegmentsValid;
        private static int _prioritySegmentsRevision;
        private static int _segmentScanCursor;

        private static int _cachedRoadCount;
        private static int _scannedSegmentCount;
        private static int _availableSegmentCount;
        private static bool _networkScanComplete;


        /// <summary>
        /// Инициализация анализатора дорог.
        /// Вызывается один раз при запуске мода.
        /// </summary>
        public static void Initialize()
        {
            ClearCache();

            Logger.Info(
                "RoadAnalyzer initialized.");
        }


        public static List<RoadData> ScanRoads(
            bool forceRefresh = false,
            int maximumSegments = 4096)
        {
            if (!forceRefresh && _cacheValid)
                return _roads;

            if (forceRefresh && !GameState.HarmonyInitialized)
                _prioritySegmentsValid = false;

            _roads.Clear();

            NetManager manager = Singleton<NetManager>.instance;

            if (manager == null || manager.m_segments.m_buffer == null)
            {
                Logger.Warning("NetManager not found.");
                _cachedRoadCount = 0;
                _scannedSegmentCount = 0;
                _availableSegmentCount = 0;
                _networkScanComplete = false;
                _cacheValid = false;
                return _roads;
            }

            EnsureNetworkIndex(manager);
            Dictionary<ushort, int> vehiclesPerSegment =
                BuildVehicleCountPerSegment(forceRefresh);

            _availableSegmentCount = _allSegments.Count;
            int scanCount = Math.Min(
                Math.Max(1, maximumSegments),
                _availableSegmentCount);

            for (int i = 0; i < scanCount; i++)
            {
                if (_segmentScanCursor >= _allSegments.Count)
                    _segmentScanCursor = 0;

                ushort segmentId = _allSegments[_segmentScanCursor];
                _segmentScanCursor++;

                NetSegment segment = manager.m_segments.m_buffer[segmentId];

                if (!IsValidSegment(ref segment))
                    continue;

                RoadData road = CreateRoadData(
                    segmentId,
                    ref segment,
                    vehiclesPerSegment);

                _roads.Add(road);
            }

            _roads.Sort(RoadIdComparison);
            _cachedRoadCount = _roads.Count;
            _scannedSegmentCount = scanCount;
            _networkScanComplete = _availableSegmentCount > 0 &&
                                   scanCount >= _availableSegmentCount;
            _cacheValid = true;

            Logger.Debug(
                "Road scan finished. Segments: " + _cachedRoadCount);

            return _roads;
        }

        /// <summary>
        /// Считает количество машин на каждом сегменте.
        /// </summary>
        private static Dictionary<ushort, int> BuildVehicleCountPerSegment(
            bool forceRefresh)
        {
            List<VehicleData> vehicles =
                VehicleAnalyzer.ScanVehicles(forceRefresh);

            Dictionary<ushort, int> counts =
                new Dictionary<ushort, int>();

            foreach (VehicleData vehicle in vehicles)
            {
                if (vehicle.CurrentSegment == 0)
                    continue;

                int current;
                if (counts.TryGetValue(
                        vehicle.CurrentSegment,
                        out current))
                {
                    counts[vehicle.CurrentSegment] =
                        current + 1;
                }
                else
                {
                    counts[vehicle.CurrentSegment] = 1;
                }
            }

            return counts;
        }

        public static void InvalidateCache()
        {
            _cacheValid = false;
            _prioritySegmentsValid = false;
            _segmentScanCursor = 0;
        }

        public static int GetRoadCount()
        {
            if (!_cacheValid)
                ScanRoads();

            return _cachedRoadCount;
        }

        public static RoadData GetRoad(ushort segmentId)
        {
            if (!_cacheValid)
                ScanRoads();

            for (int i = 0; i < _roads.Count; i++)
            {
                if (_roads[i].SegmentId == segmentId)
                    return _roads[i];
            }

            return null;
        }

        private static bool IsValidSegment(
            ref NetSegment segment)
        {
            if ((segment.m_flags &
                NetSegment.Flags.Created) == 0)
            {
                return false;
            }

            if (segment.Info == null)
                return false;

            return true;
        }

        private static RoadData CreateRoadData(
            ushort segmentId,
            ref NetSegment segment,
            Dictionary<ushort, int> vehiclesPerSegment)
        {
            RoadData road = new RoadData
            {
                SegmentId = segmentId,
                StartNodeId = segment.m_startNode,
                EndNodeId = segment.m_endNode,
                AdjacentJunctionNodeId = GetAdjacentJunctionNode(
                    segment.m_startNode,
                    segment.m_endNode),
                TouchesJunction = _junctionNodes.Contains(segment.m_startNode) ||
                                  _junctionNodes.Contains(segment.m_endNode),
                LaneCount = CountVehicleLanes(segment.Info),
                VehicleCount = 0,
                AverageSpeed = 0f,
                ObservedVehiclesPerVehicleLane = 0f,
                IsVehicleCountHotspotCandidate = false,
                VanillaTrafficDensityRaw = segment.m_trafficDensity
            };

            try
            {
                int vehicleCount;
                vehiclesPerSegment.TryGetValue(
                    segmentId,
                    out vehicleCount);

                road.VehicleCount = vehicleCount;

                road.ObservedVehiclesPerVehicleLane =
                    CalculateObservedVehiclesPerVehicleLane(
                        road.VehicleCount,
                        road.LaneCount);
            }
            catch (Exception ex)
            {
                Logger.Error(
                    "RoadAnalyzer: segment " + segmentId + ": " + ex.ToString());
            }

            return road;
        }

        private static int CountVehicleLanes(
            NetInfo info)
        {
            if (info == null)
                return 0;

            if (info.m_lanes == null)
                return 0;

            int lanes = 0;

            foreach (NetInfo.Lane lane in info.m_lanes)
            {
                if ((lane.m_laneType &
                    NetInfo.LaneType.Vehicle) != 0)
                {
                    lanes++;
                }
            }

            return lanes;
        }

        private static float CalculateObservedVehiclesPerVehicleLane(
            int vehicles,
            int lanes)
        {
            if (lanes <= 0)
                return 0f;

            return (float)vehicles / lanes;
        }

        public static void Refresh()
        {
            InvalidateCache();

            ScanRoads(true);
        }

        public static float GetAverageLaneCount()
        {
            if (!_cacheValid)
                ScanRoads();

            if (_roads.Count == 0)
                return 0f;

            int total = 0;

            foreach (RoadData road in _roads)
            {
                total += road.LaneCount;
            }

            return (float)total / _roads.Count;
        }

        public static int GetTotalVehicleCount()
        {
            if (!_cacheValid)
                ScanRoads();

            int total = 0;

            foreach (RoadData road in _roads)
            {
                total += road.VehicleCount;
            }

            return total;
        }

        public static void ClearCache()
        {
            _roads.Clear();
            _prioritySegments.Clear();
            _junctionNodes.Clear();
            _allSegments.Clear();

            _cachedRoadCount = 0;
            _scannedSegmentCount = 0;
            _availableSegmentCount = 0;
            _networkScanComplete = false;
            _segmentScanCursor = 0;

            _cacheValid = false;
            _prioritySegmentsValid = false;
        }

        public static bool IsCacheValid
        {
            get
            {
                return _cacheValid;
            }
        }

        public static List<RoadData> Roads
        {
            get
            {
                if (!_cacheValid)
                    ScanRoads();

                return _roads;
            }
        }

        public static HashSet<ushort> GetPrioritySegments()
        {
            NetManager manager = Singleton<NetManager>.instance;
            if (manager != null)
                EnsureNetworkIndex(manager);
            return _prioritySegments;
        }

        private static void EnsureNetworkIndex(NetManager manager)
        {
            int revision = NetworkChangePatch.Revision;
            if (_prioritySegmentsValid &&
                _prioritySegmentsRevision == revision)
                return;

            _prioritySegments.Clear();
            _junctionNodes.Clear();
            _allSegments.Clear();

            if (manager.m_nodes.m_buffer != null)
            {
                int maxNodes = Math.Min(
                    (int)manager.m_nodes.m_size,
                    manager.m_nodes.m_buffer.Length);
                for (int index = 0; index < maxNodes; index++)
                {
                    NetNode node = manager.m_nodes.m_buffer[index];
                    if ((node.m_flags & NetNode.Flags.Created) != 0 &&
                        CountConnectedSegments(node) >= 3)
                        _junctionNodes.Add((ushort)index);
                }
            }

            if (manager.m_segments.m_buffer != null)
            {
                int maxSegments = Math.Min(
                    (int)manager.m_segments.m_size,
                    manager.m_segments.m_buffer.Length);
                for (int index = 0; index < maxSegments; index++)
                {
                    NetSegment segment = manager.m_segments.m_buffer[index];
                    if (!IsValidSegment(ref segment))
                        continue;

                    ushort segmentId = (ushort)index;
                    _allSegments.Add(segmentId);
                    if (_junctionNodes.Contains(segment.m_startNode) ||
                        _junctionNodes.Contains(segment.m_endNode))
                        _prioritySegments.Add(segmentId);
                }
            }

            _segmentScanCursor = 0;
            _prioritySegmentsRevision = revision;
            _prioritySegmentsValid = true;
        }

        private static int CountConnectedSegments(NetNode node)
        {
            int count = 0;
            if (node.m_segment0 != 0) count++;
            if (node.m_segment1 != 0) count++;
            if (node.m_segment2 != 0) count++;
            if (node.m_segment3 != 0) count++;
            if (node.m_segment4 != 0) count++;
            if (node.m_segment5 != 0) count++;
            if (node.m_segment6 != 0) count++;
            if (node.m_segment7 != 0) count++;
            return count;
        }

        private static ushort GetAdjacentJunctionNode(
            ushort startNodeId,
            ushort endNodeId)
        {
            if (_junctionNodes.Contains(startNodeId))
                return startNodeId;
            if (_junctionNodes.Contains(endNodeId))
                return endNodeId;
            return 0;
        }

        public static int ScannedSegmentCount
        {
            get { return _scannedSegmentCount; }
        }

        public static int AvailableSegmentCount
        {
            get { return _availableSegmentCount; }
        }

        public static bool IsNetworkScanComplete
        {
            get { return _networkScanComplete; }
        }

        public static bool IsJunctionNode(ushort nodeId)
        {
            return _junctionNodes.Contains(nodeId);
        }

        public static float GetAverageObservedVehiclesPerVehicleLane()
        {
            if (!_cacheValid)
                ScanRoads();

            if (_roads.Count == 0)
                return 0f;

            float total = 0f;

            foreach (RoadData road in _roads)
            {
                total += road.ObservedVehiclesPerVehicleLane;
            }

            return total / _roads.Count;
        }

        public static int GetVehicleCountHotspotCandidateCount()
        {
            if (!_cacheValid)
                ScanRoads();

            int count = 0;

            foreach (RoadData road in _roads)
            {
                if (road.IsVehicleCountHotspotCandidate)
                    count++;
            }

            return count;
        }


        /// <summary>
        /// Остановка анализатора дорог.
        /// Вызывается при выгрузке мода.
        /// </summary>
        public static void Shutdown()
        {
            ClearCache();

            Logger.Info(
                "RoadAnalyzer shutdown.");
        }
    }
}
