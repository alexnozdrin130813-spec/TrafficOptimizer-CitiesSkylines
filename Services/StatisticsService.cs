using TrafficOptimizer.Core;
using TrafficOptimizer.Models;

namespace TrafficOptimizer.Services
{
    public sealed class StatisticsService : ServiceBase
    {
        private int _updateCounter;
        private static TrafficAnalysisReport _latestReport;

        public override string Name { get { return "Statistics Service"; } }

        public static int AnalysisCount { get; private set; }
        public static ulong LastAnalysisFrame { get; private set; }
        public static TrafficAnalysisReport LatestReport { get { return _latestReport; } }

        protected override void OnInitialize()
        {
            TrafficSnapshot[] history = TrafficHistoryStore.GetRecentSnapshots();
            _latestReport = history.Length > 0
                ? history[history.Length - 1].AnalysisReport
                : null;

            AnalysisCount = 0;
            LastAnalysisFrame = _latestReport == null
                ? 0
                : _latestReport.Frame;
            _updateCounter = 0;
            Logger.Info("StatisticsService initialized.");
        }

        public void RecordReport(TrafficAnalysisReport report)
        {
            if (report == null)
                return;

            _latestReport = report;
            AnalysisCount++;
            LastAnalysisFrame = report.Frame;
        }

        public static void ClearLatestReport()
        {
            _latestReport = null;
            AnalysisCount = 0;
            LastAnalysisFrame = 0;
        }

        public static void RestoreLatestReport(TrafficAnalysisReport report)
        {
            _latestReport = report;
            LastAnalysisFrame = report == null ? 0 : report.Frame;
        }

        protected override void OnUpdate()
        {
            _updateCounter++;
            if (_updateCounter < 300)
                return;

            _updateCounter = 0;
            if (!Config.Data.EnableStatistics || _latestReport == null)
                return;

            Logger.Debug(
                "Traffic diagnostics history: reports this session=" +
                AnalysisCount +
                ", latest problems=" + _latestReport.Problems.Length +
                ", analyzed segments=" + _latestReport.SegmentsAnalyzed +
                "/" + _latestReport.SegmentsAvailable +
                ", complete scan=" + _latestReport.SegmentScanComplete +
                ", evidence completeness=" +
                _latestReport.ConfidenceScore.ToString("F2") + ".");
        }

        protected override void OnShutdown()
        {
            Logger.Info("StatisticsService stopped.");
        }
    }
}
