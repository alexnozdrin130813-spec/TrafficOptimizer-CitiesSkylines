using System;
using TrafficOptimizer.Core;
using TrafficOptimizer.Models;
using TrafficOptimizer.Utils;

namespace TrafficOptimizer.Services
{
    public sealed class DecisionEngine : ServiceBase
    {
        private TrafficSnapshot _snapshot;
        private ulong _lastAnalyzedFrame;

        public override string Name { get { return "Decision Engine"; } }

        public static TrafficAnalysisReport LatestReport { get; private set; }

        protected override void OnInitialize()
        {
            TrafficSnapshot[] history = TrafficHistoryStore.GetRecentSnapshots();
            LatestReport = history.Length > 0
                ? history[history.Length - 1].AnalysisReport
                : null;

            _snapshot = null;
            _lastAnalyzedFrame = 0;
            Logger.Info("DecisionEngine initialized.");
        }

        protected override void OnUpdate()
        {
            if (_snapshot != null && _snapshot.Frame != _lastAnalyzedFrame)
                Analyze();
        }

        public void UpdateSnapshot(TrafficSnapshot snapshot)
        {
            if (snapshot == null)
                return;

            _snapshot = snapshot;
            Analyze();
        }

        public static void ClearLatestReport()
        {
            LatestReport = null;
        }

        public static void RestoreLatestReport(TrafficAnalysisReport report)
        {
            LatestReport = report;
        }

        private void Analyze()
        {
            if (_snapshot == null)
                return;

            ConfigData config = Config.Data;
            TrafficAnalysisOptions options = new TrafficAnalysisOptions
            {
                Mode = (TrafficAnalysisMode)Math.Max(0, Math.Min(2, config.AnalysisMode)),
                MinimumLaneSamples = config.MinimumLaneSamples,
                HighRawDensityThreshold = config.HighRawDensityThreshold,
                MinimumRawDensityDifference = config.MinimumRawDensityDifference,
                SlowRelativeSpeedThresholdTenThousandths =
                    config.SlowRelativeSpeedThresholdTenThousandths,
                SevereRelativeSpeedThresholdTenThousandths =
                    config.SevereRelativeSpeedThresholdTenThousandths,
                LaneSpeedDifferenceThresholdTenThousandths =
                    config.LaneSpeedDifferenceThresholdTenThousandths,
                MinimumPersistentWindows = config.MinimumPersistentWindows
            };

            TrafficSnapshot[] history = TrafficHistoryStore.GetRecentSnapshots();
            LatestReport = TrafficDiagnosticsAnalyzer.Analyze(history, options);
            TrafficHistoryStore.AttachAnalysisReport(
                _snapshot.Frame,
                LatestReport);

            StatisticsService statistics =
                ServiceLocator.Get<StatisticsService>();
            if (statistics != null)
                statistics.RecordReport(LatestReport);

            _lastAnalyzedFrame = _snapshot.Frame;
            Logger.Debug(
                "Diagnostic report: problems=" + LatestReport.Problems.Length +
                ", persistent=" + LatestReport.PersistentCongestionCount +
                ", potential bottlenecks=" + LatestReport.PotentialBottleneckCount +
                ", lane imbalance candidates=" + LatestReport.LaneImbalanceCount +
                ", evidence completeness=" +
                LatestReport.ConfidenceScore.ToString("F2") +
                ", interventions=none.");
        }

        protected override void OnShutdown()
        {
            _snapshot = null;
            _lastAnalyzedFrame = 0;
            Logger.Info("DecisionEngine stopped.");
        }
    }
}
