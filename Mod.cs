using System;
using System.Globalization;
using System.Text;
using ICities;
using ColossalFramework.UI;
using TrafficOptimizer.Core;
using TrafficOptimizer.Models;
using TrafficOptimizer.Services;

namespace TrafficOptimizer
{
    public sealed class Mod : IUserMod
    {
        public string Name { get { return VersionInfo.FullName; } }

        public string Description
        {
            get
            {
                return "Collects traffic measurements and provides read-only diagnostics. Automatic TM:PE lane connections are disabled unless explicitly enabled.";
            }
        }

        public void OnEnabled()
        {
            Bootstrap.Initialize();
        }

        public void OnDisabled()
        {
            Bootstrap.Shutdown();
        }

        public void OnSettingsUI(UIHelperBase helper)
        {
            try
            {
                helper.AddSpace(10);
                UIHelperBase diagnosticsGroup =
                    helper.AddGroup("Traffic diagnostics");
                diagnosticsGroup.AddDropdown(
                    "Analysis mode",
                    new string[]
                    {
                        "Observation (sample 2,048 segments)",
                        "Balanced (sample 4,096 segments)",
                        "Intensive (sample 8,192 segments; 120-second interval)"
                    },
                    Math.Max(0, Math.Min(2, Config.Data.AnalysisMode)),
                    index =>
                    {
                        Config.Data.AnalysisMode = index;
                        Config.Save();
                    });

                diagnosticsGroup.AddSlider(
                    "Minimum TM:PE observations per lane",
                    1f,
                    100f,
                    1f,
                    Config.Data.MinimumLaneSamples,
                    value =>
                    {
                        Config.Data.MinimumLaneSamples = (int)value;
                        Config.Save();
                    });
                diagnosticsGroup.AddSlider(
                    "High raw vanilla-density threshold (0-255; not percent)",
                    1f,
                    255f,
                    1f,
                    Config.Data.HighRawDensityThreshold,
                    value =>
                    {
                        Config.Data.HighRawDensityThreshold = (int)value;
                        Config.Save();
                    });
                diagnosticsGroup.AddSlider(
                    "Minimum raw-density difference for adjacent-segment candidate",
                    1f,
                    255f,
                    1f,
                    Config.Data.MinimumRawDensityDifference,
                    value =>
                    {
                        Config.Data.MinimumRawDensityDifference = (int)value;
                        Config.Save();
                    });
                diagnosticsGroup.AddSlider(
                    "Slow TM:PE relative-speed threshold (0-10,000)",
                    1000f,
                    9500f,
                    100f,
                    Config.Data.SlowRelativeSpeedThresholdTenThousandths,
                    value =>
                    {
                        Config.Data.SlowRelativeSpeedThresholdTenThousandths = (int)value;
                        Config.Save();
                    });
                diagnosticsGroup.AddSlider(
                    "Severe TM:PE relative-speed threshold (0-10,000)",
                    500f,
                    6000f,
                    100f,
                    Config.Data.SevereRelativeSpeedThresholdTenThousandths,
                    value =>
                    {
                        Config.Data.SevereRelativeSpeedThresholdTenThousandths = (int)value;
                        Config.Save();
                    });
                diagnosticsGroup.AddSlider(
                    "Comparable windows for persistent issue",
                    2f,
                    12f,
                    1f,
                    Config.Data.MinimumPersistentWindows,
                    value =>
                    {
                        Config.Data.MinimumPersistentWindows = (int)value;
                        Config.Save();
                    });

                diagnosticsGroup.AddButton(
                    "View latest diagnostic report",
                    ShowLatestDiagnosticReport);
                diagnosticsGroup.AddButton(
                    "View recent analysis history",
                    ShowDiagnosticHistory);
                diagnosticsGroup.AddButton(
                    "Export diagnostics as CSV",
                    ExportDiagnosticHistory);
                diagnosticsGroup.AddButton(
                    "Clear diagnostic history only",
                    ClearDiagnosticHistory);

                UIHelperBase generalGroup =
                    helper.AddGroup("Performance & scan settings");
                generalGroup.AddDropdown(
                    "Vehicle-buffer scan mode",
                    new string[]
                    {
                        "Limited prefix (up to 10,000 slots)",
                        "Full vehicle buffer (up to 16,384 slots)"
                    },
                    Math.Max(0, Math.Min(1, Config.Data.ScanDepthMode - 1)),
                    index =>
                    {
                        Config.Data.ScanDepthMode = index + 1;
                        Config.Save();
                    });
                generalGroup.AddCheckbox(
                    "Reduce scan coverage below FPS target (metrics become incomplete)",
                    Config.Data.EnableAdaptiveScanning,
                    value =>
                    {
                        Config.Data.EnableAdaptiveScanning = value;
                        Config.Save();
                    });
                generalGroup.AddCheckbox(
                    "Master switch: allow automatic network interventions",
                    Config.Data.EnableAutomaticInterventions,
                    value =>
                    {
                        Config.Data.EnableAutomaticInterventions = value;
                        Config.Save();
                    });
                generalGroup.AddCheckbox(
                    "Legacy: automatically configure TM:PE lane connections (requires master switch)",
                    Config.Data.EnableAutomaticLaneConnections,
                    value =>
                    {
                        Config.Data.EnableAutomaticLaneConnections = value;
                        Config.Save();
                    });
                generalGroup.AddButton(
                    "Remove TrafficOptimizer-owned TM:PE connections",
                    JunctionConnectionService.ResetManagedConnections);
                generalGroup.AddSlider(
                    "FPS target",
                    30f,
                    120f,
                    1f,
                    Config.Data.MinFpsThreshold,
                    value =>
                    {
                        Config.Data.MinFpsThreshold = (int)value;
                        Config.Save();
                    });
                generalGroup.AddSlider(
                    "Startup delay (seconds)",
                    0f,
                    120f,
                    1f,
                    Config.Data.StartupDelaySeconds,
                    value =>
                    {
                        Config.Data.StartupDelaySeconds = (int)value;
                        Config.Save();
                    });
            }
            catch (Exception ex)
            {
                Logger.Exception(ex);
            }
        }

        private static void ShowLatestDiagnosticReport()
        {
            try
            {
                TrafficAnalysisReport report = DecisionEngine.LatestReport ??
                                               StatisticsService.LatestReport;
                UIView.library.ShowModal<ExceptionPanel>("ExceptionPanel")
                    .SetMessage(
                        "TrafficOptimizer diagnostics",
                        FormatLatestReport(report),
                        false);
            }
            catch (Exception ex)
            {
                Logger.Exception(ex);
            }
        }

        private static string FormatLatestReport(TrafficAnalysisReport report)
        {
            if (report == null)
                return "No diagnostic report is available yet. Load a city and wait for the next analysis interval.";

            StringBuilder text = new StringBuilder(2048);
            text.Append("Measured: ")
                .Append(report.MeasurementTimeUtc.ToLocalTime().ToString(
                    "g",
                    CultureInfo.CurrentCulture))
                .AppendLine()
                .Append("Segments sampled: ")
                .Append(report.SegmentsAnalyzed)
                .Append('/')
                .Append(report.SegmentsAvailable)
                .Append("; full segment scan: ")
                .Append(report.SegmentScanComplete)
                .AppendLine()
                .Append("Vehicle buffer complete: ")
                .Append(report.VehicleScanComplete)
                .Append("; valid TM:PE lanes: ")
                .Append(report.LanesWithRecentSamples)
                .Append('/')
                .Append(report.ExpectedCarLanes)
                .Append("; reads attempted/no sample/failure: ")
                .Append(report.LaneReadsAttempted)
                .Append('/')
                .Append(report.LanesWithoutRecentSamples)
                .Append('/')
                .Append(report.LaneReadFailures)
                .Append("; invalid chains/unavailable segments: ")
                .Append(report.InvalidLaneChains)
                .Append('/')
                .Append(report.LaneSegmentsUnavailable)
                .Append("; comparable prior windows: ")
                .Append(report.ComparableHistoryWindows)
                .AppendLine()
                .Append("History matching: ")
                .Append(report.ComparisonSummary == null
                    ? "unavailable"
                    : report.ComparisonSummary.Status.ToString())
                .Append("; matched segments/lanes: ")
                .Append(report.ComparisonSummary == null
                    ? 0
                    : report.ComparisonSummary.MatchedSegments)
                .Append('/')
                .Append(report.ComparisonSummary == null
                    ? 0
                    : report.ComparisonSummary.MatchedLanes)
                .Append("; rejected revision/mode/time-gap: ")
                .Append(report.ComparisonSummary == null
                    ? 0
                    : report.ComparisonSummary.RejectedForNetworkRevision)
                .Append('/')
                .Append(report.ComparisonSummary == null
                    ? 0
                    : report.ComparisonSummary.RejectedForAnalysisMode)
                .Append('/')
                .Append(report.ComparisonSummary == null
                    ? 0
                    : report.ComparisonSummary.RejectedForTimeGap)
                .AppendLine()
                .Append("Evidence completeness: ")
                .Append(report.ConfidenceScore.ToString(
                    "P0",
                    CultureInfo.CurrentCulture))
                .Append(" (not probability); network revision: ")
                .Append(report.NetworkRevision)
                .Append("; lane sample age known: ")
                .Append(report.LaneSampleAgeKnown)
                .AppendLine()
                .Append("TM:PE status: ")
                .Append(report.LaneTelemetryStatus ?? "unknown")
                .Append("; telemetry read frame/time: ")
                .Append(report.LaneTelemetryReadFrame)
                .Append('/')
                .Append(report.LaneTelemetryReadTimeUtc.ToString(
                    "o",
                    CultureInfo.InvariantCulture))
                .Append("; lane storage complete: ")
                .Append(report.LaneSampleStorageComplete)
                .AppendLine()
                .Append(report.ComparisonSummary == null
                    ? "Comparison limitations unavailable."
                    : report.ComparisonSummary.Limitations)
                .AppendLine()
                .AppendLine()
                .Append(report.ConfidenceMeaning)
                .AppendLine();

            TrafficProblem[] problems = report.Problems ??
                                        new TrafficProblem[0];
            if (problems.Length == 0)
            {
                text.AppendLine()
                    .Append("No supported problem candidate was detected in the sampled data. This does not prove that the entire city is congestion-free.");
            }

            int shownProblems = Math.Min(10, problems.Length);
            for (int i = 0; i < shownProblems; i++)
            {
                TrafficProblem problem = problems[i];
                text.AppendLine()
                    .Append(problem.Priority)
                    .Append(" / ")
                    .Append(problem.Type)
                    .Append(" (severity ")
                    .Append(problem.Severity)
                    .Append("), evidence coverage ")
                    .Append(problem.ConfidenceScore.ToString(
                        "P0",
                        CultureInfo.CurrentCulture))
                    .Append(", windows ")
                    .Append(problem.SupportingWindows)
                    .Append(", candidate ")
                    .Append(problem.CandidateId)
                    .Append(": ");
                if (problem.SegmentId != 0)
                    text.Append("segment ").Append(problem.SegmentId);
                else
                    text.Append("network");
                if (problem.NodeId != 0)
                    text.Append(", node ").Append(problem.NodeId);
                if (problem.LaneId != 0)
                {
                    text.Append(", lane ").Append(problem.LaneId);
                    if (problem.RelatedLaneId != 0)
                        text.Append(" vs ").Append(problem.RelatedLaneId);
                }
                if (problem.RelatedSegmentId != 0)
                    text.Append(", related segment ")
                        .Append(problem.RelatedSegmentId);
                if (problem.LaneDirection >= 0)
                    text.Append(", direction ").Append(problem.LaneDirection);
                text.AppendLine()
                    .Append("Evidence: ")
                    .Append(problem.Evidence)
                    .AppendLine()
                    .Append("Recommendation: ")
                    .Append(problem.RecommendedAction)
                    .AppendLine()
                    .Append("Reason: ")
                    .Append(problem.RecommendationReason)
                    .AppendLine()
                    .Append("Sources: ")
                    .Append(problem.DataSources)
                    .Append("; sample support: ")
                    .Append(problem.SampleSupportCount)
                    .Append("; observed UTC: ")
                    .Append(problem.FirstObservationUtc.ToString(
                        "o",
                        CultureInfo.InvariantCulture))
                    .Append(" - ")
                    .Append(problem.LastObservationUtc.ToString(
                        "o",
                        CultureInfo.InvariantCulture))
                    .AppendLine()
                    .Append("Confidence factors: ")
                    .Append(problem.ConfidenceFactors)
                    .AppendLine()
                    .Append("Expected effect: ")
                    .Append(problem.ExpectedEffect)
                    .AppendLine()
                    .Append("Risk: ")
                    .Append(problem.PotentialRisk)
                    .AppendLine()
                    .Append("Verify: ")
                    .Append(problem.VerificationSteps);
            }

            TrafficSegmentTrend[] trends = report.SegmentTrends ??
                                           new TrafficSegmentTrend[0];
            if (trends.Length > 0)
            {
                text.AppendLine()
                    .AppendLine()
                    .Append("Segment trend records: ")
                    .Append(trends.Length)
                    .AppendLine();
                int shownTrends = Math.Min(8, trends.Length);
                for (int i = 0; i < shownTrends; i++)
                {
                    TrafficSegmentTrend trend = trends[i];
                    text.Append("Segment ")
                        .Append(trend.SegmentId)
                        .Append(": raw vanilla density ")
                        .Append(trend.CurrentVanillaDensityRaw.ToString(
                            "F0",
                            CultureInfo.CurrentCulture))
                        .Append(" vs baseline ")
                        .Append(trend.BaselineVanillaDensityRaw.ToString(
                            "F1",
                            CultureInfo.CurrentCulture))
                        .Append(" (")
                        .Append(trend.VanillaDensityTrend)
                        .Append(')');
                    if (trend.HasTmpeSpeedTrend)
                    {
                        text.Append("; TM:PE relative speed ")
                            .Append(trend.CurrentTmpeRelativeSpeedTenThousandths.ToString(
                                "F0",
                                CultureInfo.CurrentCulture))
                            .Append("/10000 vs baseline ")
                            .Append(trend.BaselineTmpeRelativeSpeedTenThousandths.ToString(
                                "F0",
                                CultureInfo.CurrentCulture))
                            .Append("/10000 (")
                            .Append(trend.TmpeRelativeSpeedTrend)
                            .Append(')');
                    }
                    text.AppendLine();
                }
            }

            text.AppendLine()
                .Append("Automatic network interventions are not part of this diagnostics stage.");
            return text.ToString();
        }

        private static void ExportDiagnosticHistory()
        {
            try
            {
                string path = TrafficDiagnosticsCsvExporter.ExportHistory();
                UIView.library.ShowModal<ExceptionPanel>("ExceptionPanel")
                    .SetMessage(
                        "TrafficOptimizer CSV export",
                        "Diagnostic history exported to:\n" + path +
                        "\n\nThe CSV labels TM:PE speed per 10,000, raw density as a raw byte, and vehicle records as non-occupancy.",
                        false);
            }
            catch (Exception ex)
            {
                Logger.Exception("CSV diagnostics export failed.", ex);
                UIView.library.ShowModal<ExceptionPanel>("ExceptionPanel")
                    .SetMessage(
                        "TrafficOptimizer CSV export failed",
                        ex.Message,
                        false);
            }
        }

        private static void ShowDiagnosticHistory()
        {
            try
            {
                TrafficSnapshot[] history = TrafficHistoryStore.GetRecentSnapshots();
                StringBuilder text = new StringBuilder(2048);
                if (history.Length == 0)
                {
                    text.Append("No diagnostic history is stored.");
                }
                else
                {
                    int first = Math.Max(0, history.Length - 12);
                    for (int i = first; i < history.Length; i++)
                    {
                        TrafficSnapshot snapshot = history[i];
                        text.Append("Frame ")
                            .Append(snapshot.Frame)
                            .Append(" (")
                            .Append(snapshot.MeasurementTimeUtc.ToLocalTime().ToString(
                                "g",
                                CultureInfo.CurrentCulture))
                            .Append("), segments ")
                            .Append(snapshot.RoadSegmentsScanned)
                            .Append('/')
                            .Append(snapshot.RoadSegmentsAvailable)
                            .Append(", raw density mean ")
                            .Append(snapshot.AverageVanillaTrafficDensityRaw.ToString(
                                "F1",
                                CultureInfo.CurrentCulture))
                            .Append(" (raw byte), TM:PE observations ")
                            .Append(snapshot.TmpeRecentVehicleSamples)
                            .Append(", network revision ")
                            .Append(snapshot.NetworkRevision)
                            .AppendLine();

                        TrafficProblem[] problems = snapshot.Diagnostics ??
                                                    new TrafficProblem[0];
                        int shown = Math.Min(3, problems.Length);
                        for (int j = 0; j < shown; j++)
                        {
                            text.Append("  - ")
                                .Append(problems[j].Type)
                                .Append(' ')
                                .Append(problems[j].Severity)
                                .Append(" at segment ")
                                .Append(problems[j].SegmentId)
                                .AppendLine();
                        }
                    }
                }

                UIView.library.ShowModal<ExceptionPanel>("ExceptionPanel")
                    .SetMessage(
                        "TrafficOptimizer analysis history",
                        text.ToString(),
                        false);
            }
            catch (Exception ex)
            {
                Logger.Exception(ex);
            }
        }

        private static void ClearDiagnosticHistory()
        {
            TrafficHistoryStore.Clear();
            DecisionEngine.ClearLatestReport();
            StatisticsService.ClearLatestReport();
            Logger.Info("Diagnostic history cleared; settings and TM:PE data were not changed.");
        }
    }
}
