namespace TrafficOptimizer.Core
{
    /// <summary>
    /// Настройки TrafficOptimizer.
    /// Все значения автоматически сохраняются в XML.
    /// </summary>
    public class ConfigData
    {
        /// <summary>
        /// Включить статистику.
        /// </summary>
        public bool EnableStatistics { get; set; }

        /// <summary>
        /// Включить обнаружение узких мест.
        /// </summary>
        public bool EnableBottleneckDetection { get; set; }

        /// <summary>
        /// Режим разработчика.
        /// </summary>
        public bool DebugMode { get; set; }

        /// <summary>
        /// Интервал анализа трафика (секунды).
        /// </summary>
        public int ScanInterval { get; set; }

        /// <summary>
        /// Vehicle-buffer scan mode: 1 scans at most 10,000 prefix slots,
        /// 2 scans the available buffer (at most 16,384 slots in the verified game build).
        /// </summary>
        public int ScanDepthMode { get; set; }

        /// <summary>
        /// Включить адаптивное снижение глубины скана при низком FPS.
        /// </summary>
        public bool EnableAdaptiveScanning { get; set; }

        /// <summary>
        /// Целевой FPS для адаптивного режима.
        /// </summary>
        public int MinFpsThreshold { get; set; }

        /// <summary>
        /// Задержка перед началом тяжёлых сканов после запуска мода (секунды).
        /// Полезно для сокращения времени загрузки игры.
        /// </summary>
        public int StartupDelaySeconds { get; set; }

        public bool EnableAutomaticLaneConnections { get; set; }

        /// <summary>
        /// Master consent for automatic traffic-network interventions.
        /// </summary>
        public bool EnableAutomaticInterventions { get; set; }

        public int AnalysisMode { get; set; }
        public int MinimumLaneSamples { get; set; }
        public int HighRawDensityThreshold { get; set; }
        public int MinimumRawDensityDifference { get; set; }
        public int SlowRelativeSpeedThresholdTenThousandths { get; set; }
        public int SevereRelativeSpeedThresholdTenThousandths { get; set; }
        public int LaneSpeedDifferenceThresholdTenThousandths { get; set; }
        public int MinimumPersistentWindows { get; set; }

        public bool CanAutomaticallyConfigureLaneConnections
        {
            get
            {
                return EnableAutomaticInterventions &&
                       EnableAutomaticLaneConnections;
            }
        }

        /// <summary>
        /// Конструктор со значениями по умолчанию.
        /// </summary>
        public ConfigData()
        {
            EnableStatistics = true;
            EnableBottleneckDetection = true;
            DebugMode = false;
            ScanInterval = 120;
            ScanDepthMode = 2;
            EnableAdaptiveScanning = false;
            MinFpsThreshold = 45;
            StartupDelaySeconds = 90;
            EnableAutomaticLaneConnections = true;
            EnableAutomaticInterventions = false;
            AnalysisMode = 0;
            MinimumLaneSamples = 5;
            HighRawDensityThreshold = 128;
            MinimumRawDensityDifference = 32;
            SlowRelativeSpeedThresholdTenThousandths = 6500;
            SevereRelativeSpeedThresholdTenThousandths = 3500;
            LaneSpeedDifferenceThresholdTenThousandths = 1500;
            MinimumPersistentWindows = 3;
        }
    }
}
