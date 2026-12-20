using System.Collections.Generic;
using ColossalFramework;
using TrafficOptimizer.Core;
using TrafficOptimizer.Models;
using TrafficOptimizer.Services;

namespace TrafficOptimizer.Utils
{
    public static class LaneLoadAnalyzer
    {
        private const int MaximumStoredLaneSamples = 20000;

        public static void Analyze(List<RoadData> roads)
        {
            if (roads == null)
                return;

            foreach (RoadData road in roads)
            {
                if (road == null)
                    continue;

                if (road.LaneCount <= 0)
                    continue;

                float load =
                    (float)road.VehicleCount /
                    road.LaneCount;

                road.ObservedVehiclesPerVehicleLane = load;

                road.IsVehicleCountHotspotCandidate = load >= 0.85f;
            }
        }

        public static LaneTrafficSummary CollectTmpeLaneTelemetry(
            List<RoadData> roads,
            List<LaneTrafficSample> laneSamples)
        {
            LaneTrafficSummary summary = new LaneTrafficSummary
            {
                ApiAvailable = TMPEBridge.IsLaneTrafficApiAvailable(),
                ApiStatus = TMPEBridge.GetLaneTrafficApiStatus(),
                ReadFrame = GameState.SimulationFrame,
                ReadTimeUtc = System.DateTime.UtcNow
            };
            if (roads == null || laneSamples == null)
                return summary;

            NetManager manager = Singleton<NetManager>.instance;
            if (manager == null ||
                manager.m_segments.m_buffer == null ||
                manager.m_lanes.m_buffer == null)
            {
                summary.LaneSampleStorageComplete = false;
                summary.InvalidSegments++;
                summary.ApiStatus =
                    (summary.ApiStatus ?? "TM:PE status unknown") +
                    "; game network lane/segment buffers are unavailable.";
                return summary;
            }

            summary.LaneSampleStorageComplete = summary.ApiAvailable;
            double weightedRelativeSpeed = 0d;
            for (int roadIndex = 0; roadIndex < roads.Count; roadIndex++)
            {
                RoadData road = roads[roadIndex];
                if (road == null ||
                    road.SegmentId >= manager.m_segments.m_buffer.Length)
                {
                    summary.InvalidSegments++;
                    summary.LaneSampleStorageComplete = false;
                    continue;
                }

                NetSegment segment = manager.m_segments.m_buffer[road.SegmentId];
                if ((segment.m_flags & NetSegment.Flags.Created) == 0 ||
                    segment.Info == null ||
                    segment.Info.m_lanes == null)
                {
                    summary.InvalidSegments++;
                    summary.LaneSampleStorageComplete = false;
                    continue;
                }

                NetInfo.Lane[] lanes = segment.Info.m_lanes;
                if (lanes.Length > byte.MaxValue + 1)
                    summary.LaneSampleStorageComplete = false;
                int laneCount = System.Math.Min(lanes.Length, byte.MaxValue + 1);
                NetInfo.LaneType measuredLaneTypes =
                    NetInfo.LaneType.Vehicle | NetInfo.LaneType.TransportVehicle;
                for (int laneIndex = 0; laneIndex < lanes.Length; laneIndex++)
                {
                    if ((lanes[laneIndex].m_laneType & measuredLaneTypes) != NetInfo.LaneType.None &&
                        (lanes[laneIndex].m_vehicleType & VehicleInfo.VehicleType.Car) != VehicleInfo.VehicleType.None)
                        summary.ExpectedCarLaneCount++;
                }

                uint laneId = segment.m_lanes;
                for (int laneIndex = 0; laneIndex < laneCount; laneIndex++)
                {
                    if (laneId == 0 || laneId >= manager.m_lanes.m_buffer.Length)
                    {
                        summary.LaneSampleStorageComplete = false;
                        summary.InvalidLaneChains++;
                        break;
                    }

                    NetLane laneRecord = manager.m_lanes.m_buffer[laneId];
                    if (laneRecord.m_segment != road.SegmentId)
                    {
                        summary.LaneSampleStorageComplete = false;
                        summary.InvalidLaneChains++;
                        break;
                    }

                    NetInfo.Lane lane = lanes[laneIndex];
                    if ((lane.m_laneType & measuredLaneTypes) != NetInfo.LaneType.None &&
                        (lane.m_vehicleType & VehicleInfo.VehicleType.Car) != VehicleInfo.VehicleType.None)
                    {
                        if (summary.ApiAvailable)
                        {
                            summary.LaneReadsAttempted++;
                            LaneTrafficSample sample;
                            LaneTrafficReadStatus readStatus;
                            if (TMPEBridge.TryReadLaneTrafficSample(
                                    road.SegmentId,
                                    laneId,
                                    (byte)laneIndex,
                                    (int)lane.m_finalDirection,
                                    out sample,
                                    out readStatus))
                            {
                                if (laneSamples.Count < MaximumStoredLaneSamples)
                                    laneSamples.Add(sample);
                                else
                                    summary.LaneSampleStorageComplete = false;
                                summary.LanesWithRecentSamples++;
                                summary.RecentVehicleSamples += sample.SamplesInLastMeasurement;
                                weightedRelativeSpeed +=
                                    (double)sample.RelativeMeanSpeedTenThousandths *
                                    sample.SamplesInLastMeasurement;
                            }
                            else if (readStatus == LaneTrafficReadStatus.ReadFailed)
                            {
                                summary.LaneReadFailures++;
                            }
                            else if (readStatus == LaneTrafficReadStatus.NoRecentSample)
                            {
                                summary.LanesWithoutRecentSamples++;
                            }
                        }
                    }

                    laneId = laneRecord.m_nextLane;
                }
            }

            if (summary.RecentVehicleSamples > 0)
            {
                summary.SampleWeightedRelativeMeanSpeedTenThousandths =
                    weightedRelativeSpeed / summary.RecentVehicleSamples;
            }

            return summary;
        }
    }
}
