using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using TrafficOptimizer.Core;
using TrafficOptimizer.Models;
using TrafficOptimizer.Services;
using TrafficOptimizer.Utils;

internal static class Program
{
    private static int _assertions;

    private static int Main()
    {
        try
        {
            TestPersistentCongestionAndTrends();
            TestSpatialDensityDiscontinuityThreshold();
            TestNetworkRevisionMismatchIsInconclusive();
            TestComparisonRejectionReasons();
            TestInsufficientLaneSamplesAreNotFreeRoadEvidence();
            TestSameDirectionLaneImbalance();
            TestLaneImbalanceRequiresSameSlowerLane();
            TestOpposingDirectionsAreNotCompared();
            TestHistoryRoundTripAndBounds();
            TestLegacyHistoryVersionsAreSorted();
            TestCsvRowsHaveStableColumnsAndEscaping();
            TestHarmonyPatchRegistrationDoesNotDependOnReturnValue();
            TestLoggerFallbackFile();
            TestLegacyConfigurationDefaults();
            TestAssemblyVersionMetadata();
            TestServiceRegistrationAndSnapshotFlow();
            TestFailedServiceInitializationIsNotRegistered();
            TestGarbageVehicleClassification();
            TestOwnedConnectionRetryAndCitySwitch();
            TestSyntheticTmpeLaneBridge();
            Console.WriteLine("PASS: " + _assertions + " assertions.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void TestPersistentCongestionAndTrends()
    {
        TrafficSnapshot[] history =
        {
            CreateSnapshot(1, 150, 5, 6000, 7000),
            CreateSnapshot(2, 180, 8, 5000, 6800),
            CreateSnapshot(3, 200, 12, 4500, 6500)
        };

        TrafficAnalysisReport report = TrafficDiagnosticsAnalyzer.Analyze(
            history,
            new TrafficAnalysisOptions());

        TrafficProblem persistent = FindProblem(
            report,
            TrafficProblemType.PersistentCongestion);
        Assert(persistent != null, "Persistent congestion requires repeated density and speed evidence.");
        Assert(persistent.SegmentId == 10, "Persistent problem identifies the matching segment.");
        Assert(persistent.SupportingWindows == 3, "Persistence counts current and prior comparable windows.");
        Assert(persistent.Evidence.Contains("raw="), "Evidence keeps raw density separate.");
        Assert(persistent.Evidence.Contains("/10000"), "TM:PE speed retains its relative unit.");

        TrafficSegmentTrend trend = FindTrend(report, 10);
        Assert(trend != null, "Trend is retained for a matching segment.");
        Assert(trend.VanillaDensityTrend == TrafficTrendDirection.Rising,
            "Raw-density trend is computed from matching windows.");
        Assert(trend.HasTmpeSpeedTrend &&
               trend.TmpeRelativeSpeedTrend == TrafficTrendDirection.Falling,
            "TM:PE speed trend is computed independently.");
        Assert(trend.HasVehicleRecordTrend &&
               trend.VehicleRecordTrend == TrafficTrendDirection.Rising,
            "Vehicle-record trend requires complete, matching buffer scans.");
        Assert(report.ConfidenceMeaning.Contains("not a probability"),
            "Confidence meaning is explicit.");
        Assert(report.ComparisonSummary.ComparableSnapshots == 2 &&
               report.ComparisonSummary.MatchedSegments == 1 &&
               report.ComparisonSummary.MatchedLanes == 2 &&
               !report.ComparisonSummary.CausalEffectEstimated,
            "Comparison summary reports matched evidence without claiming causality.");
    }

    private static void TestNetworkRevisionMismatchIsInconclusive()
    {
        TrafficSnapshot prior = CreateSnapshot(1, 200, 10, 2500, 7500);
        TrafficSnapshot current = CreateSnapshot(2, 210, 12, 2400, 7400);
        current.NetworkRevision++;

        TrafficAnalysisReport report = TrafficDiagnosticsAnalyzer.Analyze(
            new[] { prior, current },
            new TrafficAnalysisOptions());

        Assert(report.ComparableHistoryWindows == 0,
            "Network revision changes exclude previous windows.");
        Assert(FindProblem(report, TrafficProblemType.InsufficientData) != null,
            "Unavailable comparisons are reported as insufficient.");
        TrafficSegmentTrend trend = FindTrend(report, 10);
        Assert(trend != null &&
               trend.VanillaDensityTrend == TrafficTrendDirection.Inconclusive,
            "No false trend is reported across network revisions.");
        Assert(report.ComparisonSummary.RejectedForNetworkRevision == 1,
            "Rejected network-revision comparisons are counted.");
    }

    private static void TestComparisonRejectionReasons()
    {
        TrafficSnapshot tooOld = CreateSnapshot(1, 200, 10, 2500, 7500);
        TrafficSnapshot modeMismatch = CreateSnapshot(2, 200, 10, 2500, 7500);
        modeMismatch.AnalysisMode = (int)TrafficAnalysisMode.Balanced;
        TrafficSnapshot networkMismatch = CreateSnapshot(3, 200, 10, 2500, 7500);
        networkMismatch.NetworkRevision++;
        TrafficSnapshot current = CreateSnapshot(4, 200, 10, 2500, 7500);

        TrafficAnalysisReport report = TrafficDiagnosticsAnalyzer.Analyze(
            new[] { tooOld, modeMismatch, networkMismatch, current },
            new TrafficAnalysisOptions { MaximumComparisonGapSeconds = 120 });

        Assert(report.ComparisonSummary.RejectedForNetworkRevision == 1 &&
               report.ComparisonSummary.RejectedForAnalysisMode == 1 &&
               report.ComparisonSummary.RejectedForTimeGap == 1,
            "Comparison exclusions identify revision, mode and time-gap mismatches separately.");
        Assert(report.ComparisonSummary.Status ==
               DiagnosticComparisonStatus.NoComparableSnapshots,
            "A report with only rejected baselines is explicitly inconclusive.");
    }

    private static void TestSpatialDensityDiscontinuityThreshold()
    {
        TrafficSnapshot snapshot = CreateSnapshot(1, 200, 10, 6000, 7000);
        snapshot.SegmentMeasurements = new[]
        {
            new TrafficSegmentMeasurement(10, 10, 2, 200, 1, 2, 2),
            new TrafficSegmentMeasurement(11, 0, 2, 100, 2, 3, 0)
        };

        TrafficAnalysisOptions options = new TrafficAnalysisOptions
        {
            MinimumRawDensityDifference = 32
        };
        TrafficAnalysisReport report = TrafficDiagnosticsAnalyzer.Analyze(
            new[] { snapshot },
            options);
        Assert(FindProblem(report, TrafficProblemType.PotentialBottleneck) != null,
            "Connected segments above the raw-density difference threshold are flagged for inspection.");

        options.MinimumRawDensityDifference = 120;
        report = TrafficDiagnosticsAnalyzer.Analyze(new[] { snapshot }, options);
        Assert(FindProblem(report, TrafficProblemType.PotentialBottleneck) == null,
            "Spatial candidates respect the configured raw-density difference threshold.");
    }

    private static void TestInsufficientLaneSamplesAreNotFreeRoadEvidence()
    {
        TrafficSnapshot current = CreateSnapshot(1, 220, 12, 1000, 9000);
        current.TmpeLaneSamples = new[]
        {
            CreateLane(10, 100, 0, 9000, 4),
            CreateLane(10, 101, 0, 9000, 4)
        };

        TrafficAnalysisReport report = TrafficDiagnosticsAnalyzer.Analyze(
            new[] { current },
            new TrafficAnalysisOptions());

        Assert(FindProblem(report, TrafficProblemType.HighRawDensitySignal) != null,
            "High raw density without enough lane observations remains a signal only.");
        Assert(FindProblem(report, TrafficProblemType.SevereCongestion) == null &&
               FindProblem(report, TrafficProblemType.PersistentCongestion) == null,
            "Insufficient samples do not produce a congestion classification.");
        Assert(!report.LaneSampleAgeKnown,
            "TM:PE sample freshness remains explicitly unknown.");
    }

    private static void TestSameDirectionLaneImbalance()
    {
        TrafficSnapshot[] history =
        {
            CreateSnapshot(1, 150, 10, 2000, 8000),
            CreateSnapshot(2, 170, 10, 2100, 8100),
            CreateSnapshot(3, 190, 10, 2200, 8200)
        };

        TrafficAnalysisReport report = TrafficDiagnosticsAnalyzer.Analyze(
            history,
            new TrafficAnalysisOptions());
        TrafficProblem imbalance = FindProblem(
            report,
            TrafficProblemType.PossibleLaneBottleneck);

        Assert(imbalance != null, "A sustained same-direction speed gap is recommended for inspection.");
        Assert(imbalance.LaneId == 100, "Lane recommendation identifies the slower lane ID.");
        Assert(imbalance.SupportingWindows == 3,
            "Lane imbalance requires support across comparable windows.");
        Assert(imbalance.ConfidenceCriteriaTotal == 8 &&
               imbalance.ConfidenceCriteriaMet == 7 &&
               imbalance.ConfidenceScore < 1f,
            "Unknown TM:PE sample age stays unmet; " +
            imbalance.ConfidenceCriteriaMet + "/" +
            imbalance.ConfidenceCriteriaTotal + " (" +
            imbalance.ConfidenceScore + ").");
        Assert(imbalance.RecommendationReason.Contains("not proof of vehicle counts"),
            "Speed differences are not misreported as lane vehicle counts.");
    }

    private static void TestOpposingDirectionsAreNotCompared()
    {
        TrafficSnapshot current = CreateSnapshot(1, 180, 10, 2000, 8000);
        current.TmpeLaneSamples = new[]
        {
            CreateLane(10, 100, 0, 2000, 10),
            CreateLane(10, 101, 1, 8000, 10)
        };

        TrafficAnalysisReport report = TrafficDiagnosticsAnalyzer.Analyze(
            new[] { current },
            new TrafficAnalysisOptions());

        Assert(FindProblem(report, TrafficProblemType.PossibleLaneImbalance) == null &&
               FindProblem(report, TrafficProblemType.PossibleLaneBottleneck) == null,
            "Opposing-direction lanes are not treated as a balancing pair.");
    }

    private static void TestLaneImbalanceRequiresSameSlowerLane()
    {
        TrafficSnapshot[] history =
        {
            CreateSnapshot(1, 150, 10, 8000, 2000),
            CreateSnapshot(2, 170, 10, 8100, 2100),
            CreateSnapshot(3, 190, 10, 2000, 8000)
        };

        TrafficAnalysisReport report = TrafficDiagnosticsAnalyzer.Analyze(
            history,
            new TrafficAnalysisOptions());
        TrafficProblem imbalance = FindProblem(
            report,
            TrafficProblemType.PossibleLaneBottleneck);

        Assert(imbalance != null && imbalance.SupportingWindows == 1,
            "A reversed lane-speed ordering does not count as persistent imbalance evidence.");
    }

    private static void TestHistoryRoundTripAndBounds()
    {
        Type store = typeof(TrafficDiagnosticsAnalyzer).Assembly.GetType(
            "TrafficOptimizer.Services.TrafficHistoryStore",
            true);
        Invoke(store, "Clear");

        TrafficSnapshot snapshot = CreateSnapshot(40, 190, 10, 2500, 7500);
        snapshot.TmpeLaneTelemetryStatus = "TM:PE API available";
        snapshot.TmpeTelemetryReadFrame = 39;
        snapshot.TmpeTelemetryReadTimeUtc = snapshot.MeasurementTimeUtc.AddSeconds(-1);
        snapshot.TmpeExpectedCarLaneCount = 2;
        snapshot.TmpeLaneReadsAttempted = 2;
        snapshot.TmpeLanesWithoutRecentSamples = 0;
        snapshot.TmpeLaneReadFailures = 0;
        snapshot.TmpeInvalidLaneChains = 0;
        snapshot.TmpeSegmentsUnavailable = 0;
        snapshot.SegmentMeasurements[0] = new TrafficSegmentMeasurement(
            10, 10, 2, 190, 1, 2, 2);
        TrafficAnalysisReport report = TrafficDiagnosticsAnalyzer.Analyze(
            new[] { CreateSnapshot(39, 190, 10, 2500, 7500), snapshot },
            new TrafficAnalysisOptions());
        Invoke(store, "Add", snapshot);
        Invoke(store, "AttachAnalysisReport", snapshot.Frame, report);
        byte[] serialized = (byte[])Invoke(store, "Serialize");

        Invoke(store, "Clear");
        Invoke(store, "Load", serialized);
        TrafficSnapshot[] loaded =
            (TrafficSnapshot[])Invoke(store, "GetRecentSnapshots");
        Assert(loaded.Length == 1, "History round-trips one snapshot.");
        Assert(loaded[0].SegmentMeasurements[0].StartNodeId == 1 &&
               loaded[0].SegmentMeasurements[0].AdjacentJunctionNodeId == 2,
            "Segment endpoints survive save serialization.");
        Assert(loaded[0].TmpeLaneSamples[0].LaneId == 100,
            "Actual TM:PE lane ID survives save serialization.");
        Assert(loaded[0].AnalysisReport != null &&
               loaded[0].AnalysisReport.Problems.Length ==
               loaded[0].Diagnostics.Length,
            "Diagnostic report and issue history survive save serialization.");
        Assert(loaded[0].AnalysisReport.ComparisonSummary != null &&
               loaded[0].AnalysisReport.ComparisonSummary.ComparableSnapshots == 1 &&
               loaded[0].AnalysisReport.ComparisonSummary.MatchedLanes == 2 &&
               loaded[0].TmpeTelemetryReadFrame == 39 &&
               loaded[0].TmpeExpectedCarLaneCount == 2 &&
               loaded[0].TmpeLaneTelemetryStatus == "TM:PE API available",
            "Versioned history preserves telemetry coverage and comparison metadata.");

        for (ulong frame = 1; frame <= 30; frame++)
        {
            TrafficSnapshot item = CreateSnapshot(frame, 10, 0, 9000, 9000);
            Invoke(store, "Add", item);
        }

        serialized = (byte[])Invoke(store, "Serialize");
        Invoke(store, "Clear");
        Invoke(store, "Load", serialized);
        loaded = (TrafficSnapshot[])Invoke(store, "GetRecentSnapshots");
        Assert(loaded.Length == 24 && loaded[0].Frame == 7 &&
               loaded[loaded.Length - 1].Frame == 30,
            "History retains the newest 24 snapshots in order.");

        Invoke(store, "Clear");
        serialized = (byte[])Invoke(store, "Serialize");
        Assert(serialized != null && serialized.Length > 0,
            "An empty history serializes a tombstone so clear persists on the next save.");
        Invoke(store, "Load", serialized);
        loaded = (TrafficSnapshot[])Invoke(store, "GetRecentSnapshots");
        Assert(loaded.Length == 0, "Empty history round-trips.");

        Invoke(store, "Add", CreateSnapshot(99, 10, 0, 9000, 9000));
        Invoke(store, "Load", new byte[] { 1, 2, 3 });
        loaded = (TrafficSnapshot[])Invoke(store, "GetRecentSnapshots");
        Assert(loaded.Length == 0, "Corrupt history is rejected and cleared.");
    }

    private static void TestLegacyHistoryVersionsAreSorted()
    {
        Type store = typeof(TrafficDiagnosticsAnalyzer).Assembly.GetType(
            "TrafficOptimizer.Services.TrafficHistoryStore",
            true);

        for (int version = 1; version <= 4; version++)
        {
            Invoke(store, "Load", CreateHistoryFixture(version));
            TrafficSnapshot[] loaded =
                (TrafficSnapshot[])Invoke(store, "GetRecentSnapshots");
            Assert(loaded.Length == 1,
                "Snapshot format v" + version + " loads.");

            TrafficSnapshot snapshot = loaded[0];
            Assert(snapshot.SegmentMeasurements[0].SegmentId == 10 &&
                   snapshot.SegmentMeasurements[1].SegmentId == 20,
                "Segment measurements from v" + version + " are sorted after loading.");

            TrafficSegmentMeasurement segment;
            Assert(TrafficDiagnosticsAnalyzer.TryFindSegment(
                    snapshot.SegmentMeasurements,
                    10,
                    out segment) &&
                   segment.ObservedVehicleCount == 10,
                "Binary segment lookup succeeds for v" + version + ".");

            Assert(snapshot.TmpeLaneSamples[0].SegmentId == 10 &&
                   snapshot.TmpeLaneSamples[1].SegmentId == 10 &&
                   snapshot.TmpeLaneSamples[2].SegmentId == 20,
                "Lane samples from v" + version + " are grouped by segment.");

            if (version == 1)
            {
                float speed;
                int sampleCount;
                Assert(snapshot.TmpeLaneSamples[0].LaneId == 0 &&
                       !TrafficDiagnosticsAnalyzer.TryGetSegmentSpeed(
                           snapshot.TmpeLaneSamples,
                           10,
                           1,
                           out speed,
                           out sampleCount),
                    "Version 1 lane IDs remain unknown and are not treated as lane identity.");
            }
            else
            {
                float speed;
                int sampleCount;
                Assert(snapshot.TmpeLaneSamples[0].LaneId == 101 &&
                       TrafficDiagnosticsAnalyzer.TryGetSegmentSpeed(
                           snapshot.TmpeLaneSamples,
                           10,
                           1,
                           out speed,
                           out sampleCount) &&
                       speed == 5000f &&
                       sampleCount == 4,
                    "Lane-range lookup returns sorted, actual samples for v" + version + ".");
            }
        }

        Invoke(store, "Clear");
    }

    private static byte[] CreateHistoryFixture(int version)
    {
        using (MemoryStream stream = new MemoryStream())
        using (BinaryWriter writer = new BinaryWriter(stream))
        {
            writer.Write(0x544F4853);
            writer.Write(version);
            writer.Write(1);

            writer.Write((ulong)100);
            writer.Write(new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc).Ticks);
            writer.Write(42);
            writer.Write(2);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(false);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0f);
            writer.Write(0f);
            writer.Write(2);
            writer.Write(false);
            writer.Write(false);
            writer.Write(0);
            writer.Write((long)0);
            writer.Write(0d);
            writer.Write(-1);

            if (version >= 2)
            {
                writer.Write(2);
                writer.Write(2);
                writer.Write(true);
                writer.Write(0);
            }

            if (version >= 3)
            {
                writer.Write(string.Empty);
                writer.Write((ulong)0);
                writer.Write(DateTime.MinValue.Ticks);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);
            }

            writer.Write(2);
            WriteFixtureSegment(writer, version, 20, 20);
            WriteFixtureSegment(writer, version, 10, 10);

            writer.Write(3);
            WriteFixtureLane(writer, version, 20, 201, 0, 9000);
            WriteFixtureLane(writer, version, 10, 102, 1, 6000);
            WriteFixtureLane(writer, version, 10, 101, 0, 4000);

            if (version >= 2)
            {
                writer.Write(0);
                writer.Write(false);
            }

            writer.Flush();
            return stream.ToArray();
        }
    }

    private static void WriteFixtureSegment(
        BinaryWriter writer,
        int version,
        ushort segmentId,
        int observedVehicles)
    {
        writer.Write(segmentId);
        writer.Write(observedVehicles);
        writer.Write(2);
        writer.Write((byte)100);
        if (version >= 2)
        {
            writer.Write((ushort)(segmentId + 1));
            writer.Write((ushort)(segmentId + 2));
            writer.Write((ushort)0);
        }
    }

    private static void WriteFixtureLane(
        BinaryWriter writer,
        int version,
        ushort segmentId,
        uint laneId,
        byte laneIndex,
        ushort speed)
    {
        writer.Write(segmentId);
        if (version >= 2)
            writer.Write(laneId);
        writer.Write(laneIndex);
        writer.Write(0);
        writer.Write((ushort)2);
        writer.Write((ushort)2);
        writer.Write((ushort)2);
        writer.Write(speed);
    }

    private static void TestCsvRowsHaveStableColumnsAndEscaping()
    {
        TrafficSnapshot snapshot = CreateSnapshot(1, 190, 10, 2500, 7500);
        snapshot.TmpeRecentVehicleSamples = 27;
        snapshot.Diagnostics = new[]
        {
            new TrafficProblem
            {
                CandidateId = "candidate, \"quoted\"",
                Type = TrafficProblemType.PotentialBottleneck,
                Priority = TrafficCandidatePriority.Low,
                Severity = TrafficProblemSeverity.Low,
                Evidence = "raw density, \"signal\"",
                RecommendedAction = "inspect"
            }
        };

        Type exporter = typeof(TrafficDiagnosticsAnalyzer).Assembly.GetType(
            "TrafficOptimizer.Services.TrafficDiagnosticsCsvExporter",
            true);
        MethodInfo writeCsv = exporter.GetMethod(
            "WriteCsv",
            BindingFlags.NonPublic | BindingFlags.Static);
        StringWriter writer = new StringWriter(CultureInfo.InvariantCulture);
        object[] args = { writer, new[] { snapshot }, 100, false };
        int rows = (int)writeCsv.Invoke(null, args);
        string[] lines = writer.ToString().Split(
            new[] { "\r\n", "\n" },
            StringSplitOptions.RemoveEmptyEntries);
        string[] header = ParseCsvRow(lines[0]);

        Assert(rows == 5 && lines.Length == 6,
            "CSV includes snapshot, segment, lane and candidate records.");
        for (int i = 1; i < lines.Length; i++)
            Assert(ParseCsvRow(lines[i]).Length == header.Length,
                "CSV record " + i + " has " +
                ParseCsvRow(lines[i]).Length + " fields; header has " +
                header.Length + ".");
        Assert(header[30] == "tmpe_samples_last_measurement_aggregate" &&
               ParseCsvRow(lines[1])[30] == "27",
            "Aggregate TM:PE samples are labeled as observations, not current lane samples.");
        Assert(ParseCsvRow(lines[5])[38] == "candidate, \"quoted\"" &&
               ParseCsvRow(lines[5])[50] == "raw density, \"signal\"",
            "CSV escaping preserves commas and embedded quotes; candidate=" +
            ParseCsvRow(lines[5])[38] + ", evidence=" +
            ParseCsvRow(lines[5])[50] + ".");

        writer = new StringWriter(CultureInfo.InvariantCulture);
        args = new object[] { writer, new[] { snapshot }, 1, false };
        rows = (int)writeCsv.Invoke(null, args);
        lines = writer.ToString().Split(
            new[] { "\r\n", "\n" },
            StringSplitOptions.RemoveEmptyEntries);
        Assert(rows == 1 && (bool)args[3] && lines.Length == 3 &&
               ParseCsvRow(lines[2])[0] == "TRUNCATED",
            "The export row limit is explicit and emits a valid truncation record.");
        Assert(ParseCsvRow(lines[2]).Length == header.Length,
            "The truncation record matches the CSV header width.");

        string temporaryRoot = Path.Combine(
            Path.GetTempPath(),
            "TrafficOptimizerCsv-" + Guid.NewGuid().ToString("N"));
        string expectedDirectory = Path.Combine(
            Path.Combine(
                Path.Combine(
                    Path.Combine(temporaryRoot, "Colossal Order"),
                    "Cities_Skylines"),
                "TrafficOptimizer"),
            "Exports");
        MethodInfo getExportDirectory = exporter.GetMethod(
            "GetExportDirectory",
            BindingFlags.NonPublic | BindingFlags.Static);
        string exportDirectory = (string)getExportDirectory.Invoke(
            null,
            new object[] { temporaryRoot });
        Assert(exportDirectory == expectedDirectory,
            "Export directory construction uses nested two-argument Path.Combine calls.");

        Directory.CreateDirectory(temporaryRoot);
        string filePath = Path.Combine(temporaryRoot, "diagnostics.csv");
        try
        {
            MethodInfo writeFile = exporter.GetMethod(
                "WriteExportFile",
                BindingFlags.NonPublic | BindingFlags.Static);
            args = new object[] { filePath, new[] { snapshot }, 100, false };
            rows = (int)writeFile.Invoke(null, args);
            byte[] fileBytes = File.ReadAllBytes(filePath);
            string fileText = File.ReadAllText(filePath, Encoding.UTF8);
            Assert(rows == 5 && fileBytes.Length > 3 &&
                   fileBytes[0] == 0xEF &&
                   fileBytes[1] == 0xBB &&
                   fileBytes[2] == 0xBF &&
                   fileText.Contains("record_type") &&
                   fileText.Contains("candidate, \"\"quoted\"\""),
                "CSV is created, UTF-8 encoded and fully written to disk.");
        }
        finally
        {
            if (File.Exists(filePath))
                File.Delete(filePath);
            if (Directory.Exists(temporaryRoot))
                Directory.Delete(temporaryRoot, true);
        }
    }

    private static string[] ParseCsvRow(string line)
    {
        List<string> fields = new List<string>();
        StringBuilder field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char current = line[i];
            if (current == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    quoted = !quoted;
                }
            }
            else if (current == ',' && !quoted)
            {
                fields.Add(field.ToString());
                field.Length = 0;
            }
            else
            {
                field.Append(current);
            }
        }

        fields.Add(field.ToString());
        return fields.ToArray();
    }

    private static void TestHarmonyPatchRegistrationDoesNotDependOnReturnValue()
    {
        Type patchType = typeof(TrafficDiagnosticsAnalyzer).Assembly.GetType(
            "TrafficOptimizer.Patches.NetworkChangePatch",
            true);
        MethodInfo invokePatch = patchType.GetMethod(
            "InvokePatch",
            BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo patch = typeof(FakeHarmony).GetMethod("Patch");
        MethodInfo postfix = typeof(Program).GetMethod(
            "FakePostfix",
            BindingFlags.NonPublic | BindingFlags.Static);
        FakeHarmony harmony = new FakeHarmony(true);

        invokePatch.Invoke(
            null,
            new object[]
            {
                harmony,
                patch,
                typeof(FakeHarmonyMethod),
                typeof(Program).GetMethod("Main", BindingFlags.NonPublic | BindingFlags.Static),
                postfix
            });
        Assert(harmony.PatchCalled,
            "A null Harmony Patch return is accepted when patch owner metadata confirms registration.");

        harmony = new FakeHarmony(false);
        bool rejected = false;
        try
        {
            invokePatch.Invoke(
                null,
                new object[]
                {
                    harmony,
                    patch,
                    typeof(FakeHarmonyMethod),
                    typeof(Program).GetMethod("Main", BindingFlags.NonPublic | BindingFlags.Static),
                    postfix
                });
        }
        catch (TargetInvocationException ex)
        {
            rejected = ex.InnerException is InvalidOperationException;
        }

        Assert(rejected,
            "A null Harmony Patch return is rejected when owner metadata shows no registration.");
    }

    private static void FakePostfix()
    {
    }

    private sealed class FakeHarmony
    {
        private readonly FakePatchInfo _patchInfo;

        public bool PatchCalled { get; private set; }

        public FakeHarmony(bool registerOwner)
        {
            _patchInfo = new FakePatchInfo(
                registerOwner
                    ? new[] { VersionInfo.HarmonyId }
                    : new string[0]);
        }

        public object Patch(
            MethodBase original,
            FakeHarmonyMethod prefix,
            FakeHarmonyMethod postfix,
            FakeHarmonyMethod transpiler)
        {
            PatchCalled = true;
            return null;
        }

        public FakePatchInfo GetPatchInfo(MethodBase original)
        {
            return _patchInfo;
        }
    }

    private sealed class FakeHarmonyMethod
    {
        public FakeHarmonyMethod(MethodInfo method)
        {
        }
    }

    private sealed class FakePatchInfo
    {
        public FakePatchInfo(IEnumerable<string> owners)
        {
            Owners = owners;
        }

        public IEnumerable<string> Owners { get; private set; }
    }

    private static void TestLoggerFallbackFile()
    {
        string temporaryRoot = Path.Combine(
            Path.GetTempPath(),
            "TrafficOptimizerLog-" + Guid.NewGuid().ToString("N"));
        string expectedDirectory = Path.Combine(
            Path.Combine(
                Path.Combine(temporaryRoot, "Colossal Order"),
                "Cities_Skylines"),
            "TrafficOptimizer");
        string expectedPath = Path.Combine(
            expectedDirectory,
            "TrafficOptimizer.log");
        MethodInfo write = typeof(Logger).GetMethod(
            "Write",
            BindingFlags.NonPublic | BindingFlags.Static,
            null,
            new[] { typeof(string), typeof(string), typeof(string) },
            null);
        object[] args =
        {
            "EXCEPTION",
            "export failed" +
            Environment.NewLine +
            "System.MissingMethodException: Path.Combine",
            temporaryRoot
        };

        try
        {
            write.Invoke(null, args);
            Assert(File.Exists(expectedPath),
                "Exception logging writes a persistent file using Mono-compatible path joins.");
            string content = File.ReadAllText(expectedPath, Encoding.UTF8);
            Assert(content.Contains("[EXCEPTION] export failed") &&
                   content.Contains("System.MissingMethodException"),
                "The fallback log retains exception context and type.");
        }
        finally
        {
            if (Directory.Exists(temporaryRoot))
                Directory.Delete(temporaryRoot, true);
        }
    }

    private static void TestLegacyConfigurationDefaults()
    {
        ConfigData config = new ConfigData();
        Assert(config.AnalysisMode == 0, "Observation is the default analysis mode.");
        Assert(!config.EnableAutomaticInterventions,
            "The separate automatic-intervention master switch stays off.");
        Assert(config.MinimumRawDensityDifference == 32,
            "The spatial raw-density discontinuity threshold has a safe default.");

        config.MinimumRawDensityDifference = 73;
        string xml = (string)InvokePrivate(
            typeof(Config),
            "SerializeToXml",
            config);
        ConfigData roundTrip = (ConfigData)InvokePrivate(
            typeof(Config),
            "DeserializeFromXml",
            xml);
        Assert(roundTrip.MinimumRawDensityDifference == 73,
            "The raw-density discontinuity threshold survives XML round-trip.");

        ConfigData legacy = (ConfigData)InvokePrivate(
            typeof(Config),
            "DeserializeFromXml",
            "<TrafficOptimizerConfig />");
        Assert(legacy.MinimumRawDensityDifference == 32,
            "Older config XML defaults the new threshold safely.");

        bool dtdRejected = false;
        try
        {
            InvokePrivate(
                typeof(Config),
                "DeserializeFromXml",
                "<!DOCTYPE TrafficOptimizerConfig [<!ENTITY x 'unsafe'>]>" +
                "<TrafficOptimizerConfig><EnableStatistics>&x;</EnableStatistics></TrafficOptimizerConfig>");
        }
        catch (TargetInvocationException ex)
        {
            dtdRejected = ex.InnerException is System.Xml.XmlException;
        }
        Assert(dtdRejected,
            "Mono-compatible XML parsing still prohibits DTD declarations.");

        config.MinimumRawDensityDifference = 999;
        xml = (string)InvokePrivate(typeof(Config), "SerializeToXml", config);
        roundTrip = (ConfigData)InvokePrivate(
            typeof(Config),
            "DeserializeFromXml",
            xml);
        Assert(roundTrip.MinimumRawDensityDifference == 255,
            "The raw-density discontinuity threshold is clamped to its supported range.");
    }

    private static void TestSyntheticTmpeLaneBridge()
    {
        TrafficManager.API.Implementations.ManagerFactory =
            new TrafficManager.API.Manager.FakeManagerFactory();

        Type bridge = typeof(TrafficDiagnosticsAnalyzer).Assembly.GetType(
            "TrafficOptimizer.Services.TMPEBridge",
            true);
        Invoke(bridge, "ResetCache");
        Assert((bool)Invoke(bridge, "IsLaneTrafficApiAvailable"),
            "The bridge resolves the synthetic public TM:PE lane-data API.");

        MethodInfo method = bridge.GetMethod(
            "TryReadLaneTrafficSample",
            BindingFlags.Public | BindingFlags.Static);
        object[] args =
            { (ushort)12, (uint)456, (byte)3, 7, null, LaneTrafficReadStatus.ApiUnavailable };
        bool success = (bool)method.Invoke(null, args);
        LaneTrafficSample sample = (LaneTrafficSample)args[4];
        LaneTrafficReadStatus status = (LaneTrafficReadStatus)args[5];
        Assert(success && sample.LaneId == 456 && sample.SegmentId == 12 &&
               sample.LaneIndex == 3 && sample.LaneDirection == 7 &&
               status == LaneTrafficReadStatus.Available,
            "The bridge preserves actual lane ID and movement metadata in its sample.");
        Assert(sample.SamplesInLastMeasurement == 6 &&
               sample.RelativeMeanSpeedTenThousandths == 7400,
            "The bridge copies synthetic TM:PE fields without unit conversion.");

        args = new object[]
            { (ushort)12, (uint)456, (byte)2, 7, null, LaneTrafficReadStatus.Available };
        success = (bool)method.Invoke(null, args);
        Assert(!success &&
               (LaneTrafficReadStatus)args[5] ==
               LaneTrafficReadStatus.NoRecentSample,
            "A lane with no TM:PE sample remains distinct from an available zero-value sample.");

        TrafficManager.API.Implementations.ManagerFactory = null;
        Invoke(bridge, "ResetCache");
        Assert(!(bool)Invoke(bridge, "IsLaneTrafficApiAvailable"),
            "A missing TM:PE manager is reported as API unavailable.");
        TrafficManager.API.Implementations.ManagerFactory =
            new TrafficManager.API.Manager.FakeManagerFactory();
        Invoke(bridge, "ResetCache");
    }

    private static void TestAssemblyVersionMetadata()
    {
        Assembly assembly = typeof(VersionInfo).Assembly;
        AssemblyFileVersionAttribute fileVersion =
            (AssemblyFileVersionAttribute)Attribute.GetCustomAttribute(
                assembly,
                typeof(AssemblyFileVersionAttribute));
        AssemblyInformationalVersionAttribute informationalVersion =
            (AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                assembly,
                typeof(AssemblyInformationalVersionAttribute));

        Assert(VersionInfo.Version == "1.4.8 Stable" &&
               VersionInfo.FullName == "TrafficOptimizer v1.4.8 Stable",
            "The displayed mod version is 1.4.8 Stable.");
        Assert(assembly.GetName().Version.ToString() ==
                   VersionInfo.AssemblyVersionNumber &&
               VersionInfo.AssemblyVersion == VersionInfo.AssemblyVersionNumber,
            "AssemblyVersion matches the declared 1.4.8.0 version.");
        Assert(fileVersion != null &&
               fileVersion.Version == VersionInfo.AssemblyFileVersionNumber &&
               VersionInfo.AssemblyFileVersion == fileVersion.Version,
            "AssemblyFileVersion matches the declared 1.4.8.0 version.");
        Assert(informationalVersion != null &&
               informationalVersion.InformationalVersion == VersionInfo.Version &&
               VersionInfo.InformationalVersion == informationalVersion.InformationalVersion,
            "InformationalVersion preserves the 1.4.8 Stable label.");
    }

    private static void TestServiceRegistrationAndSnapshotFlow()
    {
        Logger.Initialize();
        GameState.Initialize();
        typeof(Config).GetField(
            "_data",
            BindingFlags.NonPublic | BindingFlags.Static).SetValue(
                null,
                new ConfigData());

        Type store = typeof(TrafficDiagnosticsAnalyzer).Assembly.GetType(
            "TrafficOptimizer.Services.TrafficHistoryStore",
            true);
        Invoke(store, "Clear");
        ServiceLocator.Clear();
        ServiceManager.Initialize();

        TrafficService trafficService = ServiceLocator.Get<TrafficService>();
        DecisionEngine decisionEngine = ServiceLocator.Get<DecisionEngine>();
        StatisticsService statisticsService = ServiceLocator.Get<StatisticsService>();
        JunctionConnectionService junctionService =
            ServiceLocator.Get<JunctionConnectionService>();
        Assert(trafficService != null &&
               decisionEngine != null &&
               statisticsService != null &&
               junctionService != null,
            "Every initialized service is registered under its concrete type.");
        Assert(ServiceLocator.Get<ServiceBase>() == null,
            "Services are not collapsed under the ServiceBase key.");

        TrafficSnapshot snapshot = CreateSnapshot(700, 190, 10, 2500, 7500);
        Invoke(store, "Add", snapshot);
        int previousAnalysisCount = StatisticsService.AnalysisCount;
        trafficService.PublishSnapshot(snapshot);
        Assert(DecisionEngine.LatestReport != null &&
               DecisionEngine.LatestReport.Frame == snapshot.Frame,
            "TrafficService passes the current snapshot to DecisionEngine.");
        Assert(StatisticsService.LatestReport == DecisionEngine.LatestReport &&
               StatisticsService.AnalysisCount == previousAnalysisCount + 1 &&
               StatisticsService.LastAnalysisFrame == snapshot.Frame,
            "DecisionEngine attaches the report and records it in StatisticsService.");

        ServiceManager.Shutdown();
        Assert(ServiceLocator.Get<TrafficService>() == null &&
               ServiceLocator.Get<DecisionEngine>() == null &&
               ServiceLocator.Get<StatisticsService>() == null &&
               ServiceLocator.Get<JunctionConnectionService>() == null,
            "Shutdown clears every service reference from ServiceLocator.");

        ServiceManager.Initialize();
        Assert(!object.ReferenceEquals(
                   trafficService,
                   ServiceLocator.Get<TrafficService>()) &&
               !object.ReferenceEquals(
                   decisionEngine,
                   ServiceLocator.Get<DecisionEngine>()),
            "Reinitialization registers fresh service instances.");
        ServiceManager.Shutdown();
        Invoke(store, "Clear");
    }

    private static void TestFailedServiceInitializationIsNotRegistered()
    {
        ServiceLocator.Clear();
        FailingTestService failingService = new FailingTestService();
        Assert(!ServiceManager.InitializeAndRegisterService(failingService) &&
               !failingService.IsInitialized &&
               ServiceLocator.Get<FailingTestService>() == null,
            "A service whose initialization throws is not registered.");

        TestService service = new TestService();
        Assert(ServiceManager.InitializeAndRegisterService(service) &&
               ServiceLocator.Get<TestService>() == service,
            "A successfully initialized service is registered by concrete type.");
        service.Shutdown();
        ServiceLocator.Clear();
    }

    private static void TestGarbageVehicleClassification()
    {
        Assert(GetVehicleTypeForService("Garbage") == VehicleType.Service,
            "Garbage vehicles are classified as service vehicles.");
        Assert(GetVehicleTypeForService("FireDepartment") == VehicleType.Emergency &&
               GetVehicleTypeForService("PoliceDepartment") == VehicleType.Emergency &&
               GetVehicleTypeForService("HealthCare") == VehicleType.Emergency,
            "Fire, police and healthcare vehicles remain emergency vehicles.");
        Assert(GetVehicleTypeForService("PublicTransport") == VehicleType.PublicTransport &&
               GetVehicleTypeForService("Industrial") == VehicleType.Cargo &&
               GetVehicleTypeForService("Residential") == VehicleType.CitizenCar,
            "Other major vehicle service categories retain their classifications.");
    }

    private static VehicleType GetVehicleTypeForService(string serviceName)
    {
        MethodInfo method = null;
        MethodInfo[] methods = typeof(VehicleAnalyzer).GetMethods(
            BindingFlags.NonPublic | BindingFlags.Static);
        for (int i = 0; i < methods.Length; i++)
        {
            ParameterInfo[] parameters = methods[i].GetParameters();
            if (methods[i].Name == "GetVehicleType" &&
                parameters.Length == 1 &&
                parameters[0].ParameterType.IsEnum)
            {
                method = methods[i];
                break;
            }
        }

        if (method == null)
            throw new InvalidOperationException("Missing service classification method.");

        Type serviceType = method.GetParameters()[0].ParameterType;
        object service = Enum.Parse(serviceType, serviceName);
        return (VehicleType)method.Invoke(null, new[] { service });
    }

    private static void TestOwnedConnectionRetryAndCitySwitch()
    {
        Type bridge = typeof(TrafficDiagnosticsAnalyzer).Assembly.GetType(
            "TrafficOptimizer.Services.TMPEBridge",
            true);
        TrafficManager.API.Manager.FakeLaneConnectionManager manager =
            new TrafficManager.API.Manager.FakeLaneConnectionManager();
        TrafficManager.API.Implementations.ManagerFactory =
            new TrafficManager.API.Manager.FakeManagerFactory(manager);
        Invoke(bridge, "ResetCache");

        JunctionConnectionService service = new JunctionConnectionService();
        service.Initialize();
        manager.AddExistingConnection(101, 102, true);
        manager.AddExistingConnection(201, 202, false);
        service.TrackOwnedConnections(
            5,
            new List<JunctionConnectionService.Connection>
            {
                new JunctionConnectionService.Connection(101, 102, true)
            });

        manager.AllowRemoval = false;
        Assert(service.RemoveOwnedConnections() == 0 &&
               service.OwnedConnectionCount == 1 &&
               manager.ContainsConnection(101, 102, true),
            "A rejected TM:PE removal keeps ownership for retry in the same city.");

        manager.AllowRemoval = true;
        Assert(service.RemoveOwnedConnections() == 1 &&
               service.OwnedConnectionCount == 0 &&
               !manager.ContainsConnection(101, 102, true) &&
               manager.ContainsConnection(201, 202, false),
            "A retry removes only the tracked connection and preserves unrelated settings.");

        TrafficManager.API.Manager.FakeLaneConnectionManager unloadingManager =
            new TrafficManager.API.Manager.FakeLaneConnectionManager();
        TrafficManager.API.Implementations.ManagerFactory =
            new TrafficManager.API.Manager.FakeManagerFactory(unloadingManager);
        Invoke(bridge, "ResetCache");
        unloadingManager.AddExistingConnection(301, 302, true);
        unloadingManager.AllowRemoval = false;
        service.TrackOwnedConnections(
            6,
            new List<JunctionConnectionService.Connection>
            {
                new JunctionConnectionService.Connection(301, 302, true)
            });

        JunctionConnectionService.OnCityUnloading();
        Assert(service.OwnedConnectionCount == 0 &&
               unloadingManager.RemoveAttempts == 1,
            "Failed cleanup is logged and detached when its city unloads.");

        TrafficManager.API.Manager.FakeLaneConnectionManager nextCityManager =
            new TrafficManager.API.Manager.FakeLaneConnectionManager();
        nextCityManager.AddExistingConnection(301, 302, true);
        TrafficManager.API.Implementations.ManagerFactory =
            new TrafficManager.API.Manager.FakeManagerFactory(nextCityManager);
        Invoke(bridge, "ResetCache");
        Assert(service.RemoveOwnedConnections() == 0 &&
               nextCityManager.RemoveAttempts == 0 &&
               nextCityManager.ContainsConnection(301, 302, true),
            "A new city never retries old lane IDs that happen to match.");

        service.Shutdown();
        TrafficManager.API.Implementations.ManagerFactory = null;
        Invoke(bridge, "ResetCache");
    }

    private sealed class TestService : ServiceBase
    {
        public override string Name { get { return "Test service"; } }

        protected override void OnInitialize()
        {
        }

        protected override void OnUpdate()
        {
        }

        protected override void OnShutdown()
        {
        }
    }

    private sealed class FailingTestService : ServiceBase
    {
        public override string Name { get { return "Failing test service"; } }

        protected override void OnInitialize()
        {
            throw new InvalidOperationException("Expected initialization failure.");
        }

        protected override void OnUpdate()
        {
        }

        protected override void OnShutdown()
        {
        }
    }

    private static TrafficSnapshot CreateSnapshot(
        ulong frame,
        byte density,
        int vehicleRecords,
        ushort slowSpeed,
        ushort fastSpeed)
    {
        DateTime time = new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc)
            .AddMinutes(frame);
        TrafficSnapshot snapshot = new TrafficSnapshot
        {
            Frame = frame,
            MeasurementTimeUtc = time,
            NetworkRevision = 42,
            AnalysisMode = (int)TrafficAnalysisMode.Observation,
            RoadCount = 1,
            RoadSegmentsScanned = 1,
            RoadSegmentsAvailable = 1,
            IsRoadScanComplete = true,
            VehicleCount = vehicleRecords,
            VehicleSlotsScanned = 16384,
            VehicleSlotsAvailable = 16384,
            IsVehicleScanComplete = true,
            AverageVanillaTrafficDensityRaw = density,
            VanillaTrafficDensitySegmentCount = 1,
            TmpeLaneTelemetryApiAvailable = true,
            TmpeLaneSampleStorageComplete = true,
            TmpeLanesWithRecentSamples = 2,
            TmpeRecentVehicleSamples = 20,
            SegmentMeasurements = new[]
            {
                new TrafficSegmentMeasurement(10, vehicleRecords, 2, density, 1, 2, 2)
            },
            TmpeLaneSamples = new[]
            {
                CreateLane(10, 100, 0, slowSpeed, 10),
                CreateLane(10, 101, 0, fastSpeed, 10)
            }
        };
        return snapshot;
    }

    private static LaneTrafficSample CreateLane(
        ushort segmentId,
        uint laneId,
        int direction,
        ushort speed,
        ushort sampleCount)
    {
        return new LaneTrafficSample(
            segmentId,
            laneId,
            (byte)(laneId - 100),
            direction,
            sampleCount,
            sampleCount,
            sampleCount,
            speed);
    }

    private static TrafficProblem FindProblem(
        TrafficAnalysisReport report,
        TrafficProblemType type)
    {
        for (int i = 0; i < report.Problems.Length; i++)
        {
            if (report.Problems[i].Type == type)
                return report.Problems[i];
        }
        return null;
    }

    private static TrafficSegmentTrend FindTrend(
        TrafficAnalysisReport report,
        ushort segmentId)
    {
        for (int i = 0; i < report.SegmentTrends.Length; i++)
        {
            if (report.SegmentTrends[i].SegmentId == segmentId)
                return report.SegmentTrends[i];
        }
        return null;
    }

    private static object Invoke(Type type, string methodName, params object[] args)
    {
        MethodInfo method = type.GetMethod(
            methodName,
            BindingFlags.Public | BindingFlags.Static);
        if (method == null)
            throw new InvalidOperationException("Missing history method: " + methodName);
        return method.Invoke(null, args);
    }

    private static object InvokePrivate(Type type, string methodName, params object[] args)
    {
        MethodInfo method = type.GetMethod(
            methodName,
            BindingFlags.NonPublic | BindingFlags.Static);
        if (method == null)
            throw new InvalidOperationException("Missing private method: " + methodName);
        return method.Invoke(null, args);
    }

    private static void Assert(bool condition, string message)
    {
        _assertions++;
        if (!condition)
            throw new InvalidOperationException("Assertion failed: " + message);
    }
}

namespace TrafficManager.API
{
    public static class Implementations
    {
        public static Manager.IManagerFactory ManagerFactory { get; set; }
    }
}

namespace TrafficManager.API.Manager
{
    public enum LaneEndTransitionGroup
    {
        Road
    }

    public interface IManagerFactory
    {
        object LaneConnectionManager { get; }
        object LaneArrowManager { get; }
        ITrafficMeasurementManager TrafficMeasurementManager { get; }
    }

    public interface ILaneConnectionManager
    {
        bool HasNodeConnections(ushort nodeId);
        bool AddLaneConnection(
            uint sourceLaneId,
            uint targetLaneId,
            bool sourceStartNode,
            LaneEndTransitionGroup transitionGroup);
        bool RemoveLaneConnection(
            uint sourceLaneId,
            uint targetLaneId,
            bool sourceStartNode,
            LaneEndTransitionGroup transitionGroup);
    }

    public interface ITrafficMeasurementManager
    {
        bool GetLaneTrafficData(
            ushort segmentId,
            byte laneIndex,
            out Traffic.Data.LaneTrafficData data);
    }

    public sealed class FakeManagerFactory : IManagerFactory
    {
        private readonly object _laneConnectionManager;

        public FakeManagerFactory()
            : this(null)
        {
        }

        public FakeManagerFactory(FakeLaneConnectionManager laneConnectionManager)
        {
            _laneConnectionManager = laneConnectionManager;
        }

        public object LaneConnectionManager
        {
            get { return _laneConnectionManager; }
        }

        public object LaneArrowManager { get { return null; } }
        public ITrafficMeasurementManager TrafficMeasurementManager
        {
            get { return new FakeTrafficMeasurementManager(); }
        }
    }

    public sealed class FakeLaneConnectionManager : ILaneConnectionManager
    {
        private readonly HashSet<string> _connections =
            new HashSet<string>();

        public bool AllowRemoval { get; set; }
        public int RemoveAttempts { get; private set; }

        public bool HasNodeConnections(ushort nodeId)
        {
            return false;
        }

        public bool AddLaneConnection(
            uint sourceLaneId,
            uint targetLaneId,
            bool sourceStartNode,
            LaneEndTransitionGroup transitionGroup)
        {
            return _connections.Add(
                GetConnectionKey(sourceLaneId, targetLaneId, sourceStartNode));
        }

        public bool RemoveLaneConnection(
            uint sourceLaneId,
            uint targetLaneId,
            bool sourceStartNode,
            LaneEndTransitionGroup transitionGroup)
        {
            RemoveAttempts++;
            return AllowRemoval &&
                   _connections.Remove(
                       GetConnectionKey(
                           sourceLaneId,
                           targetLaneId,
                           sourceStartNode));
        }

        public void AddExistingConnection(
            uint sourceLaneId,
            uint targetLaneId,
            bool sourceStartNode)
        {
            _connections.Add(
                GetConnectionKey(sourceLaneId, targetLaneId, sourceStartNode));
        }

        public bool ContainsConnection(
            uint sourceLaneId,
            uint targetLaneId,
            bool sourceStartNode)
        {
            return _connections.Contains(
                GetConnectionKey(sourceLaneId, targetLaneId, sourceStartNode));
        }

        private static string GetConnectionKey(
            uint sourceLaneId,
            uint targetLaneId,
            bool sourceStartNode)
        {
            return sourceLaneId + ":" + targetLaneId + ":" + sourceStartNode;
        }
    }

    public sealed class FakeTrafficMeasurementManager : ITrafficMeasurementManager
    {
        public bool GetLaneTrafficData(
            ushort segmentId,
            byte laneIndex,
            out Traffic.Data.LaneTrafficData data)
        {
            data = new Traffic.Data.LaneTrafficData
            {
                trafficBuffer = 9,
                lastTrafficBuffer = 6,
                maxTrafficBuffer = 20,
                meanSpeed = 7400
            };
            return segmentId == 12 && laneIndex == 3;
        }
    }
}

namespace TrafficManager.API.Traffic.Data
{
    public struct LaneTrafficData
    {
        public ushort trafficBuffer;
        public ushort lastTrafficBuffer;
        public ushort maxTrafficBuffer;
        public ushort meanSpeed;
    }
}
