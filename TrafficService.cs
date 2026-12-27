using System;
using System.Collections.Generic;
using TrafficOptimizer.Core;
using TrafficOptimizer.Models;
using TrafficOptimizer.Patches;
using TrafficOptimizer.Utils;

namespace TrafficOptimizer.Services
{
    /// <summary>
    /// Основной сервис управления трафиком.
    /// Отвечает за анализ дорожной ситуации.
    /// </summary>
    public sealed class TrafficService : ServiceBase
    {

        public override string Name { get { return "Traffic Service"; } }


        private ulong _lastAnalysisFrame;

        private readonly List<LaneTrafficSample> _laneSamples =
            new List<LaneTrafficSample>(4096);



        protected override void OnInitialize()
        {
            Logger.Info(
                "TrafficService initialized.");

            _lastAnalysisFrame = 0;
        }



        /// <summary>
        /// Основной цикл анализа.
        /// </summary>
        protected override void OnUpdate()
        {
            if (!GameState.CityLoaded)
                return;

            if ((DateTime.Now - GameState.CityLoadedTime).TotalSeconds < Config.Data.StartupDelaySeconds)
                return;

            if (!Config.Data.EnableStatistics && !Config.Data.EnableBottleneckDetection)
                return;

            ulong analysisInterval = (ulong)GetAnalysisIntervalFrames();
            if (_lastAnalysisFrame != 0 &&
                GameState.SimulationFrame >= _lastAnalysisFrame &&
                GameState.SimulationFrame - _lastAnalysisFrame < analysisInterval)
                return;

            _lastAnalysisFrame = GameState.SimulationFrame;
            AnalyzeTraffic();
        }



        /// <summary>
        /// Анализ состояния трафика.
        /// </summary>
        private void AnalyzeTraffic()
        {
            ulong measurementFrame = GameState.SimulationFrame;
            DateTime measurementReadTimeUtc = DateTime.UtcNow;
            int analysisMode = Math.Max(0, Math.Min(2, Config.Data.AnalysisMode));
            int segmentBudget = analysisMode == 2 ? 8192 :
                                analysisMode == 1 ? 4096 : 2048;
            var roads = RoadAnalyzer.ScanRoads(true, segmentBudget);

            LaneLoadAnalyzer.Analyze(roads);
            _laneSamples.Clear();
            LaneTrafficSummary laneTelemetry =
                LaneLoadAnalyzer.CollectTmpeLaneTelemetry(roads, _laneSamples);
            TrafficSnapshot snapshot = new TrafficSnapshot();

            snapshot.RoadCount = roads.Count;
            snapshot.RoadSegmentsScanned = RoadAnalyzer.ScannedSegmentCount;
            snapshot.RoadSegmentsAvailable = RoadAnalyzer.AvailableSegmentCount;
            snapshot.IsRoadScanComplete = RoadAnalyzer.IsNetworkScanComplete;
            snapshot.AnalysisMode = analysisMode;

            snapshot.VehicleCount =
                VehicleAnalyzer.GetVehicleCount();
            snapshot.VehicleSlotsScanned =
                VehicleAnalyzer.ScannedSlotCount;
            snapshot.VehicleSlotsAvailable =
                VehicleAnalyzer.AvailableSlotCount;
            snapshot.VehicleReadFailures =
                VehicleAnalyzer.ReadFailureCount;
            snapshot.IsVehicleScanComplete =
                VehicleAnalyzer.IsFullBufferScanComplete;

            snapshot.VehicleCountHotspotCandidateCount =
                RoadAnalyzer.GetVehicleCountHotspotCandidateCount();

            snapshot.AverageObservedVehiclesPerVehicleLane =
                RoadAnalyzer.GetAverageObservedVehiclesPerVehicleLane();

            List<VehicleData> vehicles = VehicleAnalyzer.ScanVehicles();
            CountVehicleTypes(vehicles, snapshot);

            int rawDensityTotal = 0;
            TrafficSegmentMeasurement[] segmentMeasurements =
                new TrafficSegmentMeasurement[roads.Count];
            for (int i = 0; i < roads.Count; i++)
            {
                rawDensityTotal += roads[i].VanillaTrafficDensityRaw;
                segmentMeasurements[i] = new TrafficSegmentMeasurement(
                    roads[i].SegmentId,
                    roads[i].VehicleCount,
                    roads[i].LaneCount,
                    roads[i].VanillaTrafficDensityRaw,
                    roads[i].StartNodeId,
                    roads[i].EndNodeId,
                    roads[i].AdjacentJunctionNodeId);
            }
            snapshot.SegmentMeasurements = segmentMeasurements;
            snapshot.VanillaTrafficDensitySegmentCount = roads.Count;
            snapshot.AverageVanillaTrafficDensityRaw = roads.Count > 0
                ? (float)rawDensityTotal / roads.Count
                : 0f;

            snapshot.TmpeLaneTelemetryApiAvailable = laneTelemetry.ApiAvailable;
            snapshot.TmpeLaneSampleStorageComplete = laneTelemetry.LaneSampleStorageComplete;
            snapshot.TmpeLaneTelemetryStatus = laneTelemetry.ApiStatus;
            snapshot.TmpeTelemetryReadFrame = laneTelemetry.ReadFrame;
            snapshot.TmpeTelemetryReadTimeUtc = laneTelemetry.ReadTimeUtc;
            snapshot.TmpeExpectedCarLaneCount = laneTelemetry.ExpectedCarLaneCount;
            snapshot.TmpeLaneReadsAttempted = laneTelemetry.LaneReadsAttempted;
            snapshot.TmpeLanesWithoutRecentSamples = laneTelemetry.LanesWithoutRecentSamples;
            snapshot.TmpeLaneReadFailures = laneTelemetry.LaneReadFailures;
            snapshot.TmpeInvalidLaneChains = laneTelemetry.InvalidLaneChains;
            snapshot.TmpeSegmentsUnavailable = laneTelemetry.InvalidSegments;
            snapshot.TmpeLanesWithRecentSamples = laneTelemetry.LanesWithRecentSamples;
            snapshot.TmpeRecentVehicleSamples = laneTelemetry.RecentVehicleSamples;
            snapshot.TmpeSampleWeightedRelativeMeanSpeedTenThousandths =
                laneTelemetry.SampleWeightedRelativeMeanSpeedTenThousandths;
            snapshot.TmpeLaneSamples = _laneSamples.ToArray();

            snapshot.Frame = measurementFrame;
            snapshot.NetworkRevision =
                NetworkChangePatch.Revision;
            snapshot.MeasurementTimeUtc = measurementReadTimeUtc;

            TrafficHistoryStore.Add(snapshot);

            Logger.Info(
                "Traffic metrics: sampled segments=" + snapshot.RoadSegmentsScanned +
                "/" + snapshot.RoadSegmentsAvailable +
                ", complete network scan=" + snapshot.IsRoadScanComplete +
                ", vehicle records found=" + snapshot.VehicleCount +
                ", buffer slots scanned/available=" + snapshot.VehicleSlotsScanned +
                "/" + snapshot.VehicleSlotsAvailable +
                ", vehicle read failures=" + snapshot.VehicleReadFailures +
                ", full vehicle scan=" + snapshot.IsVehicleScanComplete +
                ", observed vehicles per vehicle lane=" +
                snapshot.AverageObservedVehiclesPerVehicleLane.ToString("F2") +
                ", vanilla density raw mean=" +
                snapshot.AverageVanillaTrafficDensityRaw.ToString("F1") +
                ", TM:PE lane samples stored=" + snapshot.TmpeLaneSamples.Length +
                ", TM:PE lane storage complete=" + snapshot.TmpeLaneSampleStorageComplete +
                ", TM:PE eligible/attempted/observed lanes=" +
                snapshot.TmpeExpectedCarLaneCount + "/" +
                snapshot.TmpeLaneReadsAttempted + "/" +
                snapshot.TmpeLanesWithRecentSamples +
                ", no-sample lanes=" + snapshot.TmpeLanesWithoutRecentSamples +
                ", lane read failures=" + snapshot.TmpeLaneReadFailures +
                ", invalid lane chains=" + snapshot.TmpeInvalidLaneChains +
                ", telemetry status=" + snapshot.TmpeLaneTelemetryStatus +
                ", TM:PE observations=" + snapshot.TmpeRecentVehicleSamples +
                ", TM:PE relative mean speed=" +
                snapshot.TmpeSampleWeightedRelativeMeanSpeedTenThousandths.ToString("F0") +
                "/10000, TM:PE lane API available=" + snapshot.TmpeLaneTelemetryApiAvailable +
                ", history snapshots=" + TrafficHistoryStore.Count +
                ", network revision=" + snapshot.NetworkRevision);


            GameState.MarkTrafficScan();


            PublishSnapshot(snapshot);
        }

        internal void PublishSnapshot(TrafficSnapshot snapshot)
        {
            DecisionEngine decisionEngine =
                ServiceLocator.Get<DecisionEngine>();
            if (decisionEngine != null)
                decisionEngine.UpdateSnapshot(snapshot);
        }

        private static void CountVehicleTypes(
            List<VehicleData> vehicles,
            TrafficSnapshot snapshot)
        {
            for (int i = 0; i < vehicles.Count; i++)
            {
                switch (vehicles[i].Type)
                {
                    case VehicleType.CitizenCar:
                        snapshot.CitizenCarCount++;
                        break;
                    case VehicleType.Cargo:
                        snapshot.CargoVehicleCount++;
                        break;
                    case VehicleType.PublicTransport:
                        snapshot.PublicTransportVehicleCount++;
                        break;
                    case VehicleType.Emergency:
                        snapshot.EmergencyVehicleCount++;
                        break;
                    case VehicleType.Service:
                        snapshot.ServiceVehicleCount++;
                        break;
                    default:
                        snapshot.UnknownVehicleCount++;
                        break;
                }
            }
        }



        /// <summary>
        /// Остановка сервиса.
        /// </summary>
        protected override void OnShutdown()
        {
            Logger.Info(
                "TrafficService stopped.");
        }

        private int GetAnalysisIntervalFrames()
        {
            int intervalSeconds = Math.Max(120, Math.Min(600, Config.Data.ScanInterval));
            if (Config.Data.AnalysisMode == 2)
                intervalSeconds = 120;
            return intervalSeconds * 120;
        }
    }
}
