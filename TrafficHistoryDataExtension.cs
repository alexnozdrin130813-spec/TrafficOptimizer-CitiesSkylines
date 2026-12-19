using System;
using ICities;
using TrafficOptimizer.Core;
using TrafficOptimizer.Models;
using TrafficOptimizer.Services;

namespace TrafficOptimizer.Loading
{
    public sealed class TrafficHistoryDataExtension : SerializableDataExtensionBase
    {
        private const string DataKey = "TrafficOptimizer.MeasurementHistory.v2";
        private const string LegacyDataKey = "TrafficOptimizer.MeasurementHistory.v1";

        public override void OnLoadData()
        {
            try
            {
                if (serializableDataManager == null)
                {
                    TrafficHistoryStore.Load(null);
                    DecisionEngine.RestoreLatestReport(null);
                    StatisticsService.RestoreLatestReport(null);
                    Logger.Warning("Traffic history save-data service is unavailable.");
                    return;
                }

                byte[] data = serializableDataManager.LoadData(DataKey);
                if (data == null || data.Length == 0)
                    data = serializableDataManager.LoadData(LegacyDataKey);
                TrafficHistoryStore.Load(data);
                RestoreLatestReport();
            }
            catch (Exception ex)
            {
                TrafficHistoryStore.Load(null);
                DecisionEngine.RestoreLatestReport(null);
                StatisticsService.RestoreLatestReport(null);
                Logger.Warning("Traffic history could not be loaded: " + ex.Message);
            }
        }

        public override void OnSaveData()
        {
            try
            {
                if (serializableDataManager == null)
                {
                    Logger.Warning("Traffic history was not saved because the save-data service is unavailable.");
                    return;
                }

                byte[] data = TrafficHistoryStore.Serialize();
                if (data != null)
                    serializableDataManager.SaveData(DataKey, data);
            }
            catch (Exception ex)
            {
                Logger.Warning("Traffic history could not be saved: " + ex.Message);
            }
        }

        private static void RestoreLatestReport()
        {
            TrafficSnapshot[] history = TrafficHistoryStore.GetRecentSnapshots();
            TrafficAnalysisReport report = history.Length == 0
                ? null
                : history[history.Length - 1].AnalysisReport;
            DecisionEngine.RestoreLatestReport(report);
            StatisticsService.RestoreLatestReport(report);
        }
    }
}
