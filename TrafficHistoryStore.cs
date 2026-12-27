using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using TrafficOptimizer.Core;
using TrafficOptimizer.Models;

namespace TrafficOptimizer.Services
{
    internal static class TrafficHistoryStore
    {
        private const int DataMagic = 0x544F4853;
        private const int DataVersion = 4;
        private const int LegacyMaximumSnapshots = 3;
        private const int MaximumSnapshots = 24;
        private const int MaximumSegmentMeasurements = 65536;
        private const int MaximumLaneSamples = 20000;
        private const int MaximumProblems = 32;
        private const int MaximumSegmentTrends = 8192;
        private const int MaximumProblemTextLength = 512;
        private const int MaximumSerializedBytes = 16 * 1024 * 1024;
        private const int MaximumCount = 10000000;

        private static readonly object Sync = new object();
        private static readonly Queue<TrafficSnapshot> Snapshots =
            new Queue<TrafficSnapshot>(MaximumSnapshots);
        private static readonly Comparison<TrafficSegmentMeasurement> SegmentMeasurementOrder =
            delegate(TrafficSegmentMeasurement left, TrafficSegmentMeasurement right)
            {
                return left.SegmentId.CompareTo(right.SegmentId);
            };
        private static readonly Comparison<LaneTrafficSample> LaneTrafficSampleOrder =
            delegate(LaneTrafficSample left, LaneTrafficSample right)
            {
                int segmentComparison = left.SegmentId.CompareTo(right.SegmentId);
                if (segmentComparison != 0)
                    return segmentComparison;

                int laneComparison = left.LaneId.CompareTo(right.LaneId);
                if (laneComparison != 0)
                    return laneComparison;

                int directionComparison = left.LaneDirection.CompareTo(right.LaneDirection);
                return directionComparison != 0
                    ? directionComparison
                    : left.LaneIndex.CompareTo(right.LaneIndex);
            };

        public static int Count
        {
            get
            {
                Monitor.Enter(Sync);
                try
                {
                    return Snapshots.Count;
                }
                finally
                {
                    Monitor.Exit(Sync);
                }
            }
        }

        public static void Add(TrafficSnapshot snapshot)
        {
            if (snapshot == null)
                return;

            Monitor.Enter(Sync);
            try
            {
                Snapshots.Enqueue(snapshot);
                while (Snapshots.Count > MaximumSnapshots)
                    Snapshots.Dequeue();
            }
            finally
            {
                Monitor.Exit(Sync);
            }
        }

        public static void AttachAnalysisReport(
            ulong frame,
            TrafficAnalysisReport report)
        {
            if (report == null)
                return;

            Monitor.Enter(Sync);
            try
            {
                foreach (TrafficSnapshot snapshot in Snapshots)
                {
                    if (snapshot.Frame != frame)
                    {
                        if (snapshot.AnalysisReport != null)
                            snapshot.AnalysisReport.SegmentTrends =
                                new TrafficSegmentTrend[0];
                        continue;
                    }

                    snapshot.AnalysisReport = report;
                    snapshot.Diagnostics = report.Problems ??
                                           new TrafficProblem[0];
                    return;
                }
            }
            finally
            {
                Monitor.Exit(Sync);
            }
        }

        public static void Clear()
        {
            Monitor.Enter(Sync);
            try
            {
                Snapshots.Clear();
            }
            finally
            {
                Monitor.Exit(Sync);
            }
        }

        public static TrafficSnapshot[] GetRecentSnapshots()
        {
            Monitor.Enter(Sync);
            try
            {
                return Snapshots.ToArray();
            }
            finally
            {
                Monitor.Exit(Sync);
            }
        }

        public static byte[] Serialize()
        {
            Monitor.Enter(Sync);
            try
            {
                using (MemoryStream stream = new MemoryStream())
                using (BinaryWriter writer = new BinaryWriter(stream))
                {
                    writer.Write(DataMagic);
                    writer.Write(DataVersion);
                    writer.Write(Snapshots.Count);
                    foreach (TrafficSnapshot snapshot in Snapshots)
                        WriteSnapshot(writer, snapshot);

                    writer.Flush();
                    if (stream.Length > MaximumSerializedBytes)
                    {
                        Logger.Warning("Traffic history exceeds the save-data size limit and was not saved.");
                        return null;
                    }

                    return stream.ToArray();
                }
            }
            finally
            {
                Monitor.Exit(Sync);
            }
        }

        public static void Load(byte[] serializedData)
        {
            Monitor.Enter(Sync);
            try
            {
                Snapshots.Clear();
                if (serializedData == null || serializedData.Length == 0)
                    return;

                if (serializedData.Length > MaximumSerializedBytes)
                {
                    Logger.Warning("Saved traffic history exceeds the size limit and was ignored.");
                    return;
                }

                try
                {
                    using (MemoryStream stream = new MemoryStream(serializedData, false))
                    using (BinaryReader reader = new BinaryReader(stream))
                    {
                        if (reader.ReadInt32() != DataMagic)
                            throw new InvalidDataException("Unknown traffic history format.");

                        int version = reader.ReadInt32();
                        if (version < 1 || version > DataVersion)
                            throw new InvalidDataException("Unsupported traffic history version.");

                        int snapshotCount = ReadBoundedCount(
                            reader,
                            version == 1
                                ? LegacyMaximumSnapshots
                                : MaximumSnapshots);
                        TrafficSnapshot[] loaded = new TrafficSnapshot[snapshotCount];
                        for (int i = 0; i < snapshotCount; i++)
                            loaded[i] = ReadSnapshot(reader, version);

                        if (stream.Position != stream.Length)
                            throw new InvalidDataException("Unexpected trailing traffic history data.");

                        for (int i = 0; i < loaded.Length; i++)
                            Snapshots.Enqueue(loaded[i]);
                    }
                }
                catch (Exception ex)
                {
                    Snapshots.Clear();
                    Logger.Warning("Saved traffic history was invalid and has been ignored: " + ex.Message);
                }
            }
            finally
            {
                Monitor.Exit(Sync);
            }
        }

        private static void WriteSnapshot(BinaryWriter writer, TrafficSnapshot snapshot)
        {
            TrafficSegmentMeasurement[] segments =
                snapshot.SegmentMeasurements ?? new TrafficSegmentMeasurement[0];
            LaneTrafficSample[] laneSamples =
                snapshot.TmpeLaneSamples ?? new LaneTrafficSample[0];

            if (segments.Length > MaximumSegmentMeasurements ||
                laneSamples.Length > MaximumLaneSamples)
                throw new InvalidDataException("Traffic history sample exceeds a record limit.");

            writer.Write(snapshot.Frame);
            writer.Write(snapshot.MeasurementTimeUtc.Ticks);
            writer.Write(snapshot.NetworkRevision);
            writer.Write(snapshot.RoadCount);
            writer.Write(snapshot.VehicleCount);
            writer.Write(snapshot.VehicleSlotsScanned);
            writer.Write(snapshot.VehicleSlotsAvailable);
            writer.Write(snapshot.VehicleReadFailures);
            writer.Write(snapshot.IsVehicleScanComplete);
            writer.Write(snapshot.CitizenCarCount);
            writer.Write(snapshot.CargoVehicleCount);
            writer.Write(snapshot.PublicTransportVehicleCount);
            writer.Write(snapshot.EmergencyVehicleCount);
            writer.Write(snapshot.ServiceVehicleCount);
            writer.Write(snapshot.UnknownVehicleCount);
            writer.Write(snapshot.VehicleCountHotspotCandidateCount);
            writer.Write(snapshot.AverageObservedVehiclesPerVehicleLane);
            writer.Write(snapshot.AverageVanillaTrafficDensityRaw);
            writer.Write(snapshot.VanillaTrafficDensitySegmentCount);
            writer.Write(snapshot.TmpeLaneTelemetryApiAvailable);
            writer.Write(snapshot.TmpeLaneSampleStorageComplete);
            writer.Write(snapshot.TmpeLanesWithRecentSamples);
            writer.Write(snapshot.TmpeRecentVehicleSamples);
            writer.Write(snapshot.TmpeSampleWeightedRelativeMeanSpeedTenThousandths);
            writer.Write(snapshot.CityPopulation);
            writer.Write(snapshot.RoadSegmentsScanned);
            writer.Write(snapshot.RoadSegmentsAvailable);
            writer.Write(snapshot.IsRoadScanComplete);
            writer.Write(snapshot.AnalysisMode);
            writer.Write(snapshot.TmpeLaneTelemetryStatus ?? string.Empty);
            writer.Write(snapshot.TmpeTelemetryReadFrame);
            writer.Write(snapshot.TmpeTelemetryReadTimeUtc.Ticks);
            writer.Write(snapshot.TmpeExpectedCarLaneCount);
            writer.Write(snapshot.TmpeLaneReadsAttempted);
            writer.Write(snapshot.TmpeLanesWithoutRecentSamples);
            writer.Write(snapshot.TmpeLaneReadFailures);
            writer.Write(snapshot.TmpeInvalidLaneChains);
            writer.Write(snapshot.TmpeSegmentsUnavailable);

            writer.Write(segments.Length);
            for (int i = 0; i < segments.Length; i++)
            {
                writer.Write(segments[i].SegmentId);
                writer.Write(segments[i].ObservedVehicleCount);
                writer.Write(segments[i].VehicleLaneCount);
                writer.Write(segments[i].VanillaTrafficDensityRaw);
                writer.Write(segments[i].StartNodeId);
                writer.Write(segments[i].EndNodeId);
                writer.Write(segments[i].AdjacentJunctionNodeId);
            }

            writer.Write(laneSamples.Length);
            for (int i = 0; i < laneSamples.Length; i++)
            {
                LaneTrafficSample sample = laneSamples[i];
                writer.Write(sample.SegmentId);
                writer.Write(sample.LaneId);
                writer.Write(sample.LaneIndex);
                writer.Write(sample.LaneDirection);
                writer.Write(sample.SamplesInCurrentBuffer);
                writer.Write(sample.SamplesInLastMeasurement);
                writer.Write(sample.MaximumSamplesObserved);
                writer.Write(sample.RelativeMeanSpeedTenThousandths);
            }

            TrafficProblem[] problems =
                snapshot.Diagnostics ?? new TrafficProblem[0];
            if (problems.Length > MaximumProblems)
                throw new InvalidDataException("Traffic history contains too many diagnostic results.");

            writer.Write(problems.Length);
            for (int i = 0; i < problems.Length; i++)
                WriteProblem(writer, problems[i]);
            WriteReport(writer, snapshot.AnalysisReport);
        }

        private static TrafficSnapshot ReadSnapshot(
            BinaryReader reader,
            int version)
        {
            TrafficSnapshot snapshot = new TrafficSnapshot();
            snapshot.Frame = reader.ReadUInt64();
            snapshot.MeasurementTimeUtc = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
            snapshot.NetworkRevision = reader.ReadInt32();
            snapshot.RoadCount = ReadBoundedCount(reader, MaximumCount);
            snapshot.VehicleCount = ReadBoundedCount(reader, MaximumCount);
            snapshot.VehicleSlotsScanned = ReadBoundedCount(reader, MaximumCount);
            snapshot.VehicleSlotsAvailable = ReadBoundedCount(reader, MaximumCount);
            snapshot.VehicleReadFailures = ReadBoundedCount(reader, MaximumCount);
            snapshot.IsVehicleScanComplete = reader.ReadBoolean();
            snapshot.CitizenCarCount = ReadBoundedCount(reader, MaximumCount);
            snapshot.CargoVehicleCount = ReadBoundedCount(reader, MaximumCount);
            snapshot.PublicTransportVehicleCount = ReadBoundedCount(reader, MaximumCount);
            snapshot.EmergencyVehicleCount = ReadBoundedCount(reader, MaximumCount);
            snapshot.ServiceVehicleCount = ReadBoundedCount(reader, MaximumCount);
            snapshot.UnknownVehicleCount = ReadBoundedCount(reader, MaximumCount);
            snapshot.VehicleCountHotspotCandidateCount = ReadBoundedCount(reader, MaximumCount);
            snapshot.AverageObservedVehiclesPerVehicleLane = ReadFiniteNonNegativeSingle(reader);
            snapshot.AverageVanillaTrafficDensityRaw = ReadFiniteNonNegativeSingle(reader);
            snapshot.VanillaTrafficDensitySegmentCount = ReadBoundedCount(reader, MaximumCount);
            snapshot.TmpeLaneTelemetryApiAvailable = reader.ReadBoolean();
            snapshot.TmpeLaneSampleStorageComplete = reader.ReadBoolean();
            snapshot.TmpeLanesWithRecentSamples = ReadBoundedCount(reader, MaximumCount);
            snapshot.TmpeRecentVehicleSamples = ReadBoundedCount(reader, long.MaxValue);
            snapshot.TmpeSampleWeightedRelativeMeanSpeedTenThousandths =
                ReadFiniteNonNegativeDouble(reader);
            snapshot.CityPopulation = reader.ReadInt32();
            if (snapshot.CityPopulation < -1)
                throw new InvalidDataException("Invalid city population value.");

            if (version >= 2)
            {
                snapshot.RoadSegmentsScanned = ReadBoundedCount(reader, MaximumCount);
                snapshot.RoadSegmentsAvailable = ReadBoundedCount(reader, MaximumCount);
                snapshot.IsRoadScanComplete = reader.ReadBoolean();
                snapshot.AnalysisMode = ReadBoundedCount(reader, 2);
            }
            if (version >= 3)
            {
                snapshot.TmpeLaneTelemetryStatus = ReadBoundedString(reader);
                snapshot.TmpeTelemetryReadFrame = reader.ReadUInt64();
                snapshot.TmpeTelemetryReadTimeUtc =
                    new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
                snapshot.TmpeExpectedCarLaneCount =
                    ReadBoundedCount(reader, MaximumCount);
                snapshot.TmpeLaneReadsAttempted =
                    ReadBoundedCount(reader, MaximumCount);
                snapshot.TmpeLanesWithoutRecentSamples =
                    ReadBoundedCount(reader, MaximumCount);
                snapshot.TmpeLaneReadFailures =
                    ReadBoundedCount(reader, MaximumCount);
                snapshot.TmpeInvalidLaneChains =
                    ReadBoundedCount(reader, MaximumCount);
                snapshot.TmpeSegmentsUnavailable =
                    ReadBoundedCount(reader, MaximumCount);
            }

            int segmentCount = ReadBoundedCount(reader, MaximumSegmentMeasurements);
            snapshot.SegmentMeasurements = new TrafficSegmentMeasurement[segmentCount];
            for (int i = 0; i < segmentCount; i++)
            {
                ushort segmentId = reader.ReadUInt16();
                int observedVehicles = ReadBoundedCount(reader, MaximumCount);
                int vehicleLanes = ReadBoundedCount(reader, MaximumCount);
                byte density = reader.ReadByte();
                ushort startNode = version >= 2 ? reader.ReadUInt16() : (ushort)0;
                ushort endNode = version >= 2 ? reader.ReadUInt16() : (ushort)0;
                ushort junctionNode = version >= 2 ? reader.ReadUInt16() : (ushort)0;
                snapshot.SegmentMeasurements[i] = new TrafficSegmentMeasurement(
                    segmentId,
                    observedVehicles,
                    vehicleLanes,
                    density,
                    startNode,
                    endNode,
                    junctionNode);
            }

            int laneSampleCount = ReadBoundedCount(
                reader,
                version == 1 ? 100000 : MaximumLaneSamples);
            snapshot.TmpeLaneSamples = new LaneTrafficSample[laneSampleCount];
            for (int i = 0; i < laneSampleCount; i++)
            {
                ushort segmentId = reader.ReadUInt16();
                uint laneId = version >= 2 ? reader.ReadUInt32() : 0;
                byte laneIndex = reader.ReadByte();
                int laneDirection = reader.ReadInt32();
                ushort currentSamples = reader.ReadUInt16();
                ushort lastSamples = reader.ReadUInt16();
                ushort maximumSamples = reader.ReadUInt16();
                ushort relativeSpeed = reader.ReadUInt16();
                snapshot.TmpeLaneSamples[i] = new LaneTrafficSample(
                    segmentId,
                    laneId,
                    laneIndex,
                    laneDirection,
                    currentSamples,
                    lastSamples,
                    maximumSamples,
                    relativeSpeed);
            }

            if (version >= 2)
            {
                int problemCount = ReadBoundedCount(reader, MaximumProblems);
                snapshot.Diagnostics = new TrafficProblem[problemCount];
                for (int i = 0; i < problemCount; i++)
                    snapshot.Diagnostics[i] = ReadProblem(reader, version);
                snapshot.AnalysisReport = ReadReport(
                    reader,
                    snapshot.Diagnostics,
                    version);
            }

            Array.Sort(snapshot.SegmentMeasurements, SegmentMeasurementOrder);
            Array.Sort(snapshot.TmpeLaneSamples, LaneTrafficSampleOrder);
            return snapshot;
        }

        private static void WriteProblem(BinaryWriter writer, TrafficProblem problem)
        {
            if (problem == null)
                throw new InvalidDataException("Traffic history contains an empty diagnostic result.");

            writer.Write((int)problem.Type);
            writer.Write((int)problem.Severity);
            writer.Write(problem.SegmentId);
            writer.Write(problem.NodeId);
            writer.Write(problem.LaneId);
            writer.Write(problem.LaneDirection);
            writer.Write(problem.ConfidenceScore);
            writer.Write(problem.SupportingWindows);
            WriteBoundedString(writer, problem.Evidence);
            WriteBoundedString(writer, problem.RecommendedAction);
            WriteBoundedString(writer, problem.RecommendationReason);
            WriteBoundedString(writer, problem.CandidateId);
            writer.Write((int)problem.Priority);
            writer.Write(problem.RelatedSegmentId);
            writer.Write(problem.RelatedLaneId);
            writer.Write(problem.SampleSupportCount);
            writer.Write(problem.RequiredPersistenceWindows);
            writer.Write((int)problem.DataSources);
            writer.Write(problem.FirstObservationUtc.Ticks);
            writer.Write(problem.LastObservationUtc.Ticks);
            writer.Write(problem.ConfidenceCriteriaMet);
            writer.Write(problem.ConfidenceCriteriaTotal);
            WriteBoundedString(writer, problem.ConfidenceFactors);
            WriteBoundedString(writer, problem.ExpectedEffect);
            WriteBoundedString(writer, problem.PotentialRisk);
            WriteBoundedString(writer, problem.VerificationSteps);
        }

        private static void WriteReport(
            BinaryWriter writer,
            TrafficAnalysisReport report)
        {
            writer.Write(report != null);
            if (report == null)
                return;

            writer.Write(report.Frame);
            writer.Write(report.MeasurementTimeUtc.Ticks);
            writer.Write(report.NetworkRevision);
            writer.Write(report.SegmentsAnalyzed);
            writer.Write(report.SegmentsAvailable);
            writer.Write(report.SegmentScanComplete);
            writer.Write(report.VehicleScanComplete);
            writer.Write(report.LaneTelemetryApiAvailable);
            writer.Write(report.LanesWithRecentSamples);
            writer.Write(report.LaneSampleAgeKnown);
            writer.Write(report.LaneSampleStorageComplete);
            WriteBoundedString(writer, report.LaneTelemetryStatus);
            writer.Write(report.LaneTelemetryReadFrame);
            writer.Write(report.LaneTelemetryReadTimeUtc.Ticks);
            writer.Write(report.ExpectedCarLanes);
            writer.Write(report.LaneReadsAttempted);
            writer.Write(report.LanesWithoutRecentSamples);
            writer.Write(report.LaneReadFailures);
            writer.Write(report.InvalidLaneChains);
            writer.Write(report.LaneSegmentsUnavailable);
            writer.Write(report.ComparableHistoryWindows);
            writer.Write(report.MinimumPersistenceWindows);
            writer.Write(report.PersistentCongestionCount);
            writer.Write(report.PotentialBottleneckCount);
            writer.Write(report.LaneImbalanceCount);
            writer.Write(report.ConfidenceScore);
            WriteBoundedString(writer, report.ConfidenceMeaning);

            TrafficSegmentTrend[] trends =
                report.SegmentTrends ?? new TrafficSegmentTrend[0];
            if (trends.Length > MaximumSegmentTrends)
                throw new InvalidDataException("Traffic history contains too many segment trends.");
            writer.Write(trends.Length);
            for (int i = 0; i < trends.Length; i++)
                WriteTrend(writer, trends[i]);
            WriteComparisonSummary(
                writer,
                report.ComparisonSummary ??
                new DiagnosticComparisonSummary());
        }

        private static TrafficAnalysisReport ReadReport(
            BinaryReader reader,
            TrafficProblem[] problems,
            int version)
        {
            if (!reader.ReadBoolean())
                return null;

            ulong frame = reader.ReadUInt64();
            DateTime measurementTime =
                new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
            int networkRevision = reader.ReadInt32();
            int segmentsAnalyzed = ReadBoundedCount(reader, MaximumCount);
            int segmentsAvailable = ReadBoundedCount(reader, MaximumCount);
            bool segmentScanComplete = reader.ReadBoolean();
            bool vehicleScanComplete = reader.ReadBoolean();
            bool laneApiAvailable = reader.ReadBoolean();
            int lanesWithSamples = ReadBoundedCount(reader, MaximumCount);
            bool laneSampleAgeKnown = reader.ReadBoolean();
            bool laneSampleStorageComplete = false;
            string laneTelemetryStatus = null;
            ulong laneTelemetryReadFrame = 0;
            DateTime laneTelemetryReadTimeUtc = DateTime.MinValue;
            int expectedCarLanes = 0;
            int laneReadsAttempted = 0;
            int lanesWithoutSamples = 0;
            int laneReadFailures = 0;
            int invalidLaneChains = 0;
            int laneSegmentsUnavailable = 0;
            if (version >= 3)
            {
                laneSampleStorageComplete = reader.ReadBoolean();
                laneTelemetryStatus = ReadBoundedString(reader);
                laneTelemetryReadFrame = reader.ReadUInt64();
                laneTelemetryReadTimeUtc =
                    new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
                expectedCarLanes = ReadBoundedCount(reader, MaximumCount);
                laneReadsAttempted = ReadBoundedCount(reader, MaximumCount);
                lanesWithoutSamples = ReadBoundedCount(reader, MaximumCount);
                laneReadFailures = ReadBoundedCount(reader, MaximumCount);
                invalidLaneChains = ReadBoundedCount(reader, MaximumCount);
                laneSegmentsUnavailable = ReadBoundedCount(reader, MaximumCount);
            }
            int comparableWindows = ReadBoundedCount(reader, MaximumSnapshots);
            int minimumPersistenceWindows = version >= 3
                ? ReadBoundedCount(reader, 12)
                : 0;
            int persistentCount = ReadBoundedCount(reader, MaximumProblems);
            int bottleneckCount = ReadBoundedCount(reader, MaximumProblems);
            int laneImbalanceCount = ReadBoundedCount(reader, MaximumProblems);
            float confidence = reader.ReadSingle();
            if (float.IsNaN(confidence) || float.IsInfinity(confidence) ||
                confidence < 0f || confidence > 1f)
                throw new InvalidDataException("Traffic history contains an invalid report confidence.");
            string confidenceMeaning = ReadBoundedString(reader);
            int trendCount = ReadBoundedCount(reader, MaximumSegmentTrends);
            TrafficSegmentTrend[] trends = new TrafficSegmentTrend[trendCount];
            for (int i = 0; i < trendCount; i++)
                trends[i] = ReadTrend(reader);
            DiagnosticComparisonSummary comparison =
                version >= 4
                    ? ReadComparisonSummary(reader)
                    : new DiagnosticComparisonSummary();
            TrafficAnalysisReport report = new TrafficAnalysisReport
            {
                Frame = frame,
                MeasurementTimeUtc = measurementTime,
                NetworkRevision = networkRevision,
                SegmentsAnalyzed = segmentsAnalyzed,
                SegmentsAvailable = segmentsAvailable,
                SegmentScanComplete = segmentScanComplete,
                VehicleScanComplete = vehicleScanComplete,
                LaneTelemetryApiAvailable = laneApiAvailable,
                LaneSampleAgeKnown = laneSampleAgeKnown,
                LaneSampleStorageComplete = laneSampleStorageComplete,
                LaneTelemetryStatus = laneTelemetryStatus,
                LaneTelemetryReadFrame = laneTelemetryReadFrame,
                LaneTelemetryReadTimeUtc = laneTelemetryReadTimeUtc,
                ExpectedCarLanes = expectedCarLanes,
                LaneReadsAttempted = laneReadsAttempted,
                LanesWithoutRecentSamples = lanesWithoutSamples,
                LaneReadFailures = laneReadFailures,
                InvalidLaneChains = invalidLaneChains,
                LaneSegmentsUnavailable = laneSegmentsUnavailable,
                LanesWithRecentSamples = lanesWithSamples,
                ComparableHistoryWindows = comparableWindows,
                MinimumPersistenceWindows = minimumPersistenceWindows,
                PersistentCongestionCount = persistentCount,
                PotentialBottleneckCount = bottleneckCount,
                LaneImbalanceCount = laneImbalanceCount,
                ConfidenceScore = confidence,
                ConfidenceMeaning = confidenceMeaning,
                Problems = problems ?? new TrafficProblem[0],
                SegmentTrends = trends,
                ComparisonSummary = comparison
            };
            return report;
        }

        private static void WriteComparisonSummary(
            BinaryWriter writer,
            DiagnosticComparisonSummary summary)
        {
            writer.Write((int)summary.Status);
            writer.Write(summary.PriorSnapshotsConsidered);
            writer.Write(summary.ComparableSnapshots);
            writer.Write(summary.RejectedForNetworkRevision);
            writer.Write(summary.RejectedForAnalysisMode);
            writer.Write(summary.RejectedForMissingTime);
            writer.Write(summary.RejectedForTimeGap);
            writer.Write(summary.RejectedForNonPositiveGap);
            writer.Write(summary.MatchedSegments);
            writer.Write(summary.MatchedLanes);
            writer.Write(summary.FirstComparableTimeUtc.Ticks);
            writer.Write(summary.LastComparableTimeUtc.Ticks);
            writer.Write(summary.PopulationKnown);
            writer.Write(summary.SimulationAccuracyKnown);
            writer.Write(summary.ControlSegmentsUsed);
            writer.Write(summary.CausalEffectEstimated);
            WriteBoundedString(writer, summary.Limitations);
        }

        private static DiagnosticComparisonSummary ReadComparisonSummary(
            BinaryReader reader)
        {
            int status = reader.ReadInt32();
            if (!Enum.IsDefined(typeof(DiagnosticComparisonStatus), status))
                throw new InvalidDataException("Traffic history contains an unknown comparison status.");

            return new DiagnosticComparisonSummary
            {
                Status = (DiagnosticComparisonStatus)status,
                PriorSnapshotsConsidered = ReadBoundedCount(reader, MaximumSnapshots),
                ComparableSnapshots = ReadBoundedCount(reader, MaximumSnapshots),
                RejectedForNetworkRevision = ReadBoundedCount(reader, MaximumSnapshots),
                RejectedForAnalysisMode = ReadBoundedCount(reader, MaximumSnapshots),
                RejectedForMissingTime = ReadBoundedCount(reader, MaximumSnapshots),
                RejectedForTimeGap = ReadBoundedCount(reader, MaximumSnapshots),
                RejectedForNonPositiveGap = ReadBoundedCount(reader, MaximumSnapshots),
                MatchedSegments = ReadBoundedCount(reader, MaximumSegmentMeasurements),
                MatchedLanes = ReadBoundedCount(reader, MaximumLaneSamples),
                FirstComparableTimeUtc =
                    new DateTime(reader.ReadInt64(), DateTimeKind.Utc),
                LastComparableTimeUtc =
                    new DateTime(reader.ReadInt64(), DateTimeKind.Utc),
                PopulationKnown = reader.ReadBoolean(),
                SimulationAccuracyKnown = reader.ReadBoolean(),
                ControlSegmentsUsed = reader.ReadBoolean(),
                CausalEffectEstimated = reader.ReadBoolean(),
                Limitations = ReadBoundedString(reader)
            };
        }

        private static void WriteTrend(
            BinaryWriter writer,
            TrafficSegmentTrend trend)
        {
            writer.Write(trend.SegmentId);
            writer.Write(trend.AdjacentJunctionNodeId);
            writer.Write(trend.MatchedWindows);
            writer.Write(trend.CurrentVanillaDensityRaw);
            writer.Write(trend.BaselineVanillaDensityRaw);
            writer.Write(trend.VanillaDensityChangeRaw);
            writer.Write((int)trend.VanillaDensityTrend);
            writer.Write(trend.HasTmpeSpeedTrend);
            writer.Write(trend.CurrentTmpeRelativeSpeedTenThousandths);
            writer.Write(trend.BaselineTmpeRelativeSpeedTenThousandths);
            writer.Write(trend.TmpeRelativeSpeedChangeTenThousandths);
            writer.Write((int)trend.TmpeRelativeSpeedTrend);
            writer.Write(trend.HasVehicleRecordTrend);
            writer.Write(trend.CurrentObservedVehicleRecords);
            writer.Write(trend.BaselineObservedVehicleRecords);
            writer.Write((int)trend.VehicleRecordTrend);
            writer.Write(trend.ConfidenceScore);
        }

        private static TrafficSegmentTrend ReadTrend(BinaryReader reader)
        {
            ushort segmentId = reader.ReadUInt16();
            ushort nodeId = reader.ReadUInt16();
            int matchedWindows = ReadBoundedCount(reader, MaximumSnapshots);
            float currentDensity = ReadBoundedMetric(reader, 0f, 255f);
            float baselineDensity = ReadBoundedMetric(reader, 0f, 255f);
            float densityChange = ReadBoundedMetric(reader, -255f, 255f);
            int densityTrend = ReadBoundedEnum<TrafficTrendDirection>(reader);
            bool hasSpeedTrend = reader.ReadBoolean();
            float currentSpeed = ReadBoundedMetric(reader, 0f, 10000f);
            float baselineSpeed = ReadBoundedMetric(reader, 0f, 10000f);
            float speedChange = ReadBoundedMetric(reader, -10000f, 10000f);
            int speedTrend = ReadBoundedEnum<TrafficTrendDirection>(reader);
            bool hasVehicleTrend = reader.ReadBoolean();
            float currentRecords = ReadBoundedMetric(reader, 0f, MaximumCount);
            float baselineRecords = ReadBoundedMetric(reader, 0f, MaximumCount);
            int vehicleTrend = ReadBoundedEnum<TrafficTrendDirection>(reader);
            float confidence = ReadBoundedMetric(reader, 0f, 1f);

            return new TrafficSegmentTrend
            {
                SegmentId = segmentId,
                AdjacentJunctionNodeId = nodeId,
                MatchedWindows = matchedWindows,
                CurrentVanillaDensityRaw = currentDensity,
                BaselineVanillaDensityRaw = baselineDensity,
                VanillaDensityChangeRaw = densityChange,
                VanillaDensityTrend = (TrafficTrendDirection)densityTrend,
                HasTmpeSpeedTrend = hasSpeedTrend,
                CurrentTmpeRelativeSpeedTenThousandths = currentSpeed,
                BaselineTmpeRelativeSpeedTenThousandths = baselineSpeed,
                TmpeRelativeSpeedChangeTenThousandths = speedChange,
                TmpeRelativeSpeedTrend = (TrafficTrendDirection)speedTrend,
                HasVehicleRecordTrend = hasVehicleTrend,
                CurrentObservedVehicleRecords = currentRecords,
                BaselineObservedVehicleRecords = baselineRecords,
                VehicleRecordTrend = (TrafficTrendDirection)vehicleTrend,
                ConfidenceScore = confidence
            };
        }

        private static int ReadBoundedEnum<TEnum>(BinaryReader reader)
        {
            int value = reader.ReadInt32();
            if (!Enum.IsDefined(typeof(TEnum), value))
                throw new InvalidDataException("Traffic history contains an unknown trend value.");
            return value;
        }

        private static float ReadBoundedMetric(
            BinaryReader reader,
            float minimum,
            float maximum)
        {
            float value = reader.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value) ||
                value < minimum || value > maximum)
                throw new InvalidDataException("Traffic history contains an invalid trend metric.");
            return value;
        }

        private static TrafficProblem ReadProblem(
            BinaryReader reader,
            int version)
        {
            int type = reader.ReadInt32();
            int severity = reader.ReadInt32();
            if (!Enum.IsDefined(typeof(TrafficProblemType), type) ||
                !Enum.IsDefined(typeof(TrafficProblemSeverity), severity))
                throw new InvalidDataException("Traffic history contains an unknown diagnostic type.");

            ushort segmentId = reader.ReadUInt16();
            ushort nodeId = reader.ReadUInt16();
            uint laneId = reader.ReadUInt32();
            int laneDirection = reader.ReadInt32();
            float confidence = reader.ReadSingle();
            if (float.IsNaN(confidence) || float.IsInfinity(confidence) ||
                confidence < 0f || confidence > 1f)
                throw new InvalidDataException("Traffic history contains an invalid confidence score.");

            int supportingWindows = ReadBoundedCount(reader, MaximumSnapshots);
            TrafficProblem problem = new TrafficProblem
            {
                Type = (TrafficProblemType)type,
                Severity = (TrafficProblemSeverity)severity,
                SegmentId = segmentId,
                NodeId = nodeId,
                LaneId = laneId,
                ConfidenceScore = confidence,
                LaneDirection = laneDirection,
                SupportingWindows = supportingWindows,
                Evidence = ReadBoundedString(reader),
                RecommendedAction = ReadBoundedString(reader),
                RecommendationReason = ReadBoundedString(reader)
            };

            if (version >= 3)
            {
                string candidateId = ReadBoundedString(reader);
                int priority = reader.ReadInt32();
                if (!Enum.IsDefined(typeof(TrafficCandidatePriority), priority))
                    throw new InvalidDataException("Traffic history contains an unknown candidate priority.");

                problem.CandidateId = candidateId;
                problem.Priority = (TrafficCandidatePriority)priority;
                problem.RelatedSegmentId = reader.ReadUInt16();
                problem.RelatedLaneId = reader.ReadUInt32();
                problem.SampleSupportCount = ReadBoundedCount(reader, MaximumCount);
                problem.RequiredPersistenceWindows = ReadBoundedCount(reader, 12);
                int dataSources = reader.ReadInt32();
                const int allSources = (int)(
                    TrafficDataSource.VanillaRawDensity |
                    TrafficDataSource.TmpeLaneSpeed |
                    TrafficDataSource.TmpeObservationCount |
                    TrafficDataSource.VehicleBuffer |
                    TrafficDataSource.SegmentTopology |
                    TrafficDataSource.HistoricalComparison);
                if ((dataSources & ~allSources) != 0)
                    throw new InvalidDataException("Traffic history contains unknown diagnostic data sources.");
                problem.DataSources = (TrafficDataSource)dataSources;
                problem.FirstObservationUtc =
                    new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
                problem.LastObservationUtc =
                    new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
                problem.ConfidenceCriteriaMet = ReadBoundedCount(reader, 12);
                problem.ConfidenceCriteriaTotal = ReadBoundedCount(reader, 12);
                if (problem.ConfidenceCriteriaMet >
                    problem.ConfidenceCriteriaTotal)
                    throw new InvalidDataException("Traffic history contains invalid confidence criteria.");
                problem.ConfidenceFactors = ReadBoundedString(reader);
                problem.ExpectedEffect = ReadBoundedString(reader);
                problem.PotentialRisk = ReadBoundedString(reader);
                problem.VerificationSteps = ReadBoundedString(reader);
            }

            return problem;
        }

        private static void WriteBoundedString(BinaryWriter writer, string value)
        {
            value = value ?? string.Empty;
            if (value.Length > MaximumProblemTextLength)
                throw new InvalidDataException("Diagnostic text exceeds its size limit.");
            writer.Write(value);
        }

        private static string ReadBoundedString(BinaryReader reader)
        {
            string value = reader.ReadString();
            if (value.Length > MaximumProblemTextLength)
                throw new InvalidDataException("Saved diagnostic text exceeds its size limit.");
            return value;
        }

        private static int ReadBoundedCount(BinaryReader reader, int maximum)
        {
            int value = reader.ReadInt32();
            if (value < 0 || value > maximum)
                throw new InvalidDataException("Traffic history contains an invalid count.");

            return value;
        }

        private static long ReadBoundedCount(BinaryReader reader, long maximum)
        {
            long value = reader.ReadInt64();
            if (value < 0 || value > maximum)
                throw new InvalidDataException("Traffic history contains an invalid count.");

            return value;
        }

        private static float ReadFiniteNonNegativeSingle(BinaryReader reader)
        {
            float value = reader.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                throw new InvalidDataException("Traffic history contains an invalid metric.");

            return value;
        }

        private static double ReadFiniteNonNegativeDouble(BinaryReader reader)
        {
            double value = reader.ReadDouble();
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0d)
                throw new InvalidDataException("Traffic history contains an invalid metric.");

            return value;
        }
    }
}
