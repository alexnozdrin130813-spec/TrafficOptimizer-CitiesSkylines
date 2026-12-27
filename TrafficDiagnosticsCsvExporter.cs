using System;
using System.Globalization;
using System.IO;
using System.Text;
using TrafficOptimizer.Models;

namespace TrafficOptimizer.Services
{
    internal static class TrafficDiagnosticsCsvExporter
    {
        private const int MaximumExportRows = 200000;

        private static readonly string[] Header =
        {
            "record_type",
            "snapshot_frame",
            "measurement_time_utc",
            "tmpe_read_frame",
            "tmpe_read_time_utc",
            "network_revision",
            "analysis_mode",
            "segment_scan_complete",
            "segments_scanned",
            "segments_available",
            "vehicle_scan_complete",
            "tmpe_api_available",
            "tmpe_api_status",
            "lane_sample_age_known",
            "lane_storage_complete",
            "expected_car_lanes",
            "lane_reads_attempted",
            "lanes_with_samples",
            "lanes_without_recent_samples",
            "lane_read_failures",
            "invalid_lane_chains",
            "segments_unavailable",
            "segment_id",
            "related_segment_id",
            "lane_id",
            "related_lane_id",
            "lane_index",
            "direction",
            "raw_vanilla_density_0_255_not_percent",
            "tmpe_relative_mean_speed_per_10000_not_kmh",
            "tmpe_samples_last_measurement_aggregate",
            "tmpe_samples_last_measurement",
            "tmpe_samples_max_observed",
            "vehicle_records_not_occupancy",
            "vehicle_lane_count",
            "start_node_id",
            "end_node_id",
            "adjacent_junction_node_id",
            "candidate_id",
            "problem_type",
            "priority",
            "severity",
            "evidence_coverage_not_probability",
            "confidence_factors",
            "data_sources",
            "supporting_windows",
            "required_persistence_windows",
            "sample_support_count",
            "first_observation_utc",
            "last_observation_utc",
            "evidence",
            "recommendation",
            "recommendation_reason",
            "expected_effect",
            "potential_risk",
            "verification_steps"
        };

        public static string ExportHistory()
        {
            string localAppData =
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(localAppData))
                throw new IOException("The local application-data directory is unavailable.");

            string directory = GetExportDirectory(localAppData);
            Directory.CreateDirectory(directory);

            string path = Path.Combine(
                directory,
                "TrafficOptimizer-Diagnostics-" +
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) +
                ".csv");
            TrafficSnapshot[] history = TrafficHistoryStore.GetRecentSnapshots();
            bool truncated;
            WriteExportFile(path, history, MaximumExportRows, out truncated);
            return path;
        }

        internal static string GetExportDirectory(string localAppData)
        {
            if (string.IsNullOrEmpty(localAppData))
                throw new ArgumentException(
                    "The local application-data directory is required.",
                    "localAppData");

            string directory = Path.Combine(localAppData, "Colossal Order");
            directory = Path.Combine(directory, "Cities_Skylines");
            directory = Path.Combine(directory, "TrafficOptimizer");
            return Path.Combine(directory, "Exports");
        }

        internal static int WriteExportFile(
            string path,
            TrafficSnapshot[] history,
            int maximumRows,
            out bool truncated)
        {
            if (string.IsNullOrEmpty(path))
                throw new ArgumentException("An export path is required.", "path");

            using (FileStream stream = new FileStream(
                       path,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.Read))
            using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(true)))
            {
                return WriteCsv(writer, history, maximumRows, out truncated);
            }
        }

        internal static int WriteCsv(
            TextWriter writer,
            TrafficSnapshot[] history,
            int maximumRows,
            out bool truncated)
        {
            if (writer == null)
                throw new ArgumentNullException("writer");

            maximumRows = Math.Max(1, maximumRows);
            CsvRow row = new CsvRow(writer);
            row.Start();
            for (int i = 0; i < Header.Length; i++)
                row.Field(Header[i]);
            row.End();

            int rows = 0;
            truncated = false;
            if (history == null)
                return rows;

            for (int snapshotIndex = history.Length - 1;
                 snapshotIndex >= 0;
                 snapshotIndex--)
            {
                TrafficSnapshot snapshot = history[snapshotIndex];
                if (snapshot == null)
                    continue;

                if (rows >= maximumRows)
                {
                    truncated = true;
                    break;
                }

                WriteSnapshotRow(row, snapshot);
                rows++;

                TrafficSegmentMeasurement[] segments =
                    snapshot.SegmentMeasurements ??
                    new TrafficSegmentMeasurement[0];
                for (int i = 0; i < segments.Length; i++)
                {
                    if (rows >= maximumRows)
                    {
                        truncated = true;
                        break;
                    }

                    WriteSegmentRow(row, snapshot, segments[i]);
                    rows++;
                }
                if (truncated)
                    break;

                LaneTrafficSample[] lanes =
                    snapshot.TmpeLaneSamples ?? new LaneTrafficSample[0];
                for (int i = 0; i < lanes.Length; i++)
                {
                    if (rows >= maximumRows)
                    {
                        truncated = true;
                        break;
                    }

                    WriteLaneRow(row, snapshot, lanes[i]);
                    rows++;
                }
                if (truncated)
                    break;

                TrafficProblem[] problems =
                    snapshot.Diagnostics ?? new TrafficProblem[0];
                for (int i = 0; i < problems.Length; i++)
                {
                    if (rows >= maximumRows)
                    {
                        truncated = true;
                        break;
                    }

                    WriteProblemRow(row, snapshot, problems[i]);
                    rows++;
                }
                if (truncated)
                    break;
            }

            if (truncated)
            {
                row.Start();
                row.Field("TRUNCATED");
                row.Field("Export row limit " +
                          maximumRows.ToString(CultureInfo.InvariantCulture) +
                          " reached; snapshots are ordered newest first.");
                for (int i = 0; i < Header.Length - 2; i++)
                    row.Field(string.Empty);
                row.End();
            }

            return rows;
        }

        private static void WriteSnapshotRow(CsvRow row, TrafficSnapshot snapshot)
        {
            row.Start();
            row.Field("snapshot");
            WriteCommon(row, snapshot);
            for (int i = 0; i < 6; i++)
                row.Field(string.Empty);
            row.Field(snapshot.AverageVanillaTrafficDensityRaw);
            row.Field(snapshot.TmpeSampleWeightedRelativeMeanSpeedTenThousandths);
            row.Field(snapshot.TmpeRecentVehicleSamples);
            row.Field(string.Empty);
            row.Field(string.Empty);
            row.Field(snapshot.VehicleCount);
            row.Field(string.Empty);
            for (int i = 0; i < 21; i++)
                row.Field(string.Empty);
            row.End();
        }

        private static void WriteSegmentRow(
            CsvRow row,
            TrafficSnapshot snapshot,
            TrafficSegmentMeasurement segment)
        {
            row.Start();
            row.Field("segment");
            WriteCommon(row, snapshot);
            row.Field(segment.SegmentId);
            row.Field(string.Empty);
            row.Field(string.Empty);
            row.Field(string.Empty);
            row.Field(string.Empty);
            row.Field(string.Empty);
            row.Field(segment.VanillaTrafficDensityRaw);
            row.Field(string.Empty);
            row.Field(string.Empty);
            row.Field(string.Empty);
            row.Field(string.Empty);
            row.Field(segment.ObservedVehicleCount);
            row.Field(segment.VehicleLaneCount);
            row.Field(segment.StartNodeId);
            row.Field(segment.EndNodeId);
            row.Field(segment.AdjacentJunctionNodeId);
            for (int i = 0; i < 18; i++)
                row.Field(string.Empty);
            row.End();
        }

        private static void WriteLaneRow(
            CsvRow row,
            TrafficSnapshot snapshot,
            LaneTrafficSample lane)
        {
            row.Start();
            row.Field("lane");
            WriteCommon(row, snapshot);
            row.Field(lane.SegmentId);
            row.Field(string.Empty);
            row.Field(lane.LaneId);
            row.Field(string.Empty);
            row.Field(lane.LaneIndex);
            row.Field(lane.LaneDirection);
            row.Field(string.Empty);
            row.Field(lane.RelativeMeanSpeedTenThousandths);
            row.Field(lane.SamplesInCurrentBuffer);
            row.Field(lane.SamplesInLastMeasurement);
            row.Field(lane.MaximumSamplesObserved);
            for (int i = 0; i < 5; i++)
                row.Field(string.Empty);
            for (int i = 0; i < 18; i++)
                row.Field(string.Empty);
            row.End();
        }

        private static void WriteProblemRow(
            CsvRow row,
            TrafficSnapshot snapshot,
            TrafficProblem problem)
        {
            row.Start();
            row.Field("candidate");
            WriteCommon(row, snapshot);
            row.Field(problem.SegmentId);
            row.Field(problem.RelatedSegmentId);
            row.Field(problem.LaneId);
            row.Field(problem.RelatedLaneId);
            row.Field(string.Empty);
            row.Field(problem.LaneDirection);
            for (int i = 0; i < 10; i++)
                row.Field(string.Empty);
            row.Field(problem.CandidateId);
            row.Field(problem.Type.ToString());
            row.Field(problem.Priority.ToString());
            row.Field(problem.Severity.ToString());
            row.Field(problem.ConfidenceScore);
            row.Field(problem.ConfidenceFactors);
            row.Field(problem.DataSources.ToString());
            row.Field(problem.SupportingWindows);
            row.Field(problem.RequiredPersistenceWindows);
            row.Field(problem.SampleSupportCount);
            row.Field(problem.FirstObservationUtc);
            row.Field(problem.LastObservationUtc);
            row.Field(problem.Evidence);
            row.Field(problem.RecommendedAction);
            row.Field(problem.RecommendationReason);
            row.Field(problem.ExpectedEffect);
            row.Field(problem.PotentialRisk);
            row.Field(problem.VerificationSteps);
            row.End();
        }

        private static void WriteCommon(CsvRow row, TrafficSnapshot snapshot)
        {
            row.Field(snapshot.Frame);
            row.Field(snapshot.MeasurementTimeUtc);
            row.Field(snapshot.TmpeTelemetryReadFrame);
            row.Field(snapshot.TmpeTelemetryReadTimeUtc);
            row.Field(snapshot.NetworkRevision);
            row.Field(snapshot.AnalysisMode);
            row.Field(snapshot.IsRoadScanComplete);
            row.Field(snapshot.RoadSegmentsScanned);
            row.Field(snapshot.RoadSegmentsAvailable);
            row.Field(snapshot.IsVehicleScanComplete);
            row.Field(snapshot.TmpeLaneTelemetryApiAvailable);
            row.Field(snapshot.TmpeLaneTelemetryStatus);
            row.Field(false);
            row.Field(snapshot.TmpeLaneSampleStorageComplete);
            row.Field(snapshot.TmpeExpectedCarLaneCount);
            row.Field(snapshot.TmpeLaneReadsAttempted);
            row.Field(snapshot.TmpeLanesWithRecentSamples);
            row.Field(snapshot.TmpeLanesWithoutRecentSamples);
            row.Field(snapshot.TmpeLaneReadFailures);
            row.Field(snapshot.TmpeInvalidLaneChains);
            row.Field(snapshot.TmpeSegmentsUnavailable);
        }

        private sealed class CsvRow
        {
            private readonly TextWriter _writer;
            private readonly StringBuilder _line = new StringBuilder(512);
            private bool _firstField;

            public CsvRow(TextWriter writer)
            {
                _writer = writer;
            }

            public void Start()
            {
                _line.Length = 0;
                _firstField = true;
            }

            public void Field(string value)
            {
                if (!_firstField)
                    _line.Append(',');
                _firstField = false;
                value = value ?? string.Empty;
                _line.Append('"');
                for (int i = 0; i < value.Length; i++)
                {
                    char character = value[i];
                    if (character == '"')
                        _line.Append("\"\"");
                    else
                        _line.Append(character);
                }
                _line.Append('"');
            }

            public void Field(bool value)
            {
                Field(value ? "true" : "false");
            }

            public void Field(ushort value) { Field(value.ToString(CultureInfo.InvariantCulture)); }
            public void Field(uint value) { Field(value.ToString(CultureInfo.InvariantCulture)); }
            public void Field(int value) { Field(value.ToString(CultureInfo.InvariantCulture)); }
            public void Field(long value) { Field(value.ToString(CultureInfo.InvariantCulture)); }
            public void Field(ulong value) { Field(value.ToString(CultureInfo.InvariantCulture)); }
            public void Field(float value) { Field(value.ToString("G9", CultureInfo.InvariantCulture)); }
            public void Field(double value) { Field(value.ToString("G17", CultureInfo.InvariantCulture)); }
            public void Field(DateTime value) { Field(value.ToString("o", CultureInfo.InvariantCulture)); }

            public void End()
            {
                _writer.WriteLine(_line.ToString());
            }
        }
    }
}
