using System;
using System.IO;
using System.Reflection;
using System.Globalization;
using System.Xml;

namespace TrafficOptimizer.Core
{
    /// <summary>
    /// Загрузка и сохранение конфигурации TrafficOptimizer.
    /// Исправленная версия: теперь реально загружает/сохраняет XML.
    /// </summary>
    public static class Config
    {
        private static string _configFilePath;
        private static ConfigData _data;

        /// <summary>
        /// Текущие настройки мода.
        /// </summary>
        public static ConfigData Data
        {
            get
            {
                if (_data == null)
                    Load();
                return _data;
            }
        }

        /// <summary>
        /// Загрузка конфигурации из файла.
        /// </summary>
        public static void Load()
        {
            try
            {
                string userConfigPath = GetUserConfigPath();
                string legacyConfigPath = GetLegacyConfigPath();
                string readPath = null;

                if (!string.IsNullOrEmpty(userConfigPath) && File.Exists(userConfigPath))
                    readPath = userConfigPath;
                else if (!string.IsNullOrEmpty(legacyConfigPath) && File.Exists(legacyConfigPath))
                    readPath = legacyConfigPath;

                if (string.IsNullOrEmpty(userConfigPath) && string.IsNullOrEmpty(legacyConfigPath))
                {
                    Logger.Warning("Config: Could not determine a configuration path, using defaults.");
                    _data = new ConfigData();
                    return;
                }

                _configFilePath = !string.IsNullOrEmpty(userConfigPath)
                    ? userConfigPath
                    : legacyConfigPath;

                if (!string.IsNullOrEmpty(readPath))
                {
                    try
                    {
                        string xml = File.ReadAllText(readPath);
                        _data = DeserializeFromXml(xml);
                        Logger.Info("Config loaded successfully from " + readPath + ".");

                        if (!string.IsNullOrEmpty(userConfigPath) &&
                            !string.Equals(readPath, userConfigPath, StringComparison.OrdinalIgnoreCase))
                        {
                            Save();
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Warning("Config: Failed to parse config file: " + ex.Message + ". Using defaults.");
                        _data = new ConfigData();
                    }
                }
                else
                {
                    Logger.Info("Config: No config file found, using defaults.");
                    _data = new ConfigData();
                    Save();
                }
            }
            catch (Exception ex)
            {
                Logger.Warning("Config: Load error: " + ex.Message + ". Using defaults.");
                _data = new ConfigData();
            }
        }

        /// <summary>
        /// Сохранение конфигурации в файл.
        /// </summary>
        public static void Save()
        {
            if (_data == null)
                return;

            try
            {
                if (string.IsNullOrEmpty(_configFilePath))
                {
                    _configFilePath = GetUserConfigPath();
                    if (string.IsNullOrEmpty(_configFilePath))
                        _configFilePath = GetLegacyConfigPath();
                    if (string.IsNullOrEmpty(_configFilePath))
                    {
                        Logger.Warning("Config: Could not determine a writable configuration path.");
                        return;
                    }
                }

                string xml = SerializeToXml(_data);
                string directory = Path.GetDirectoryName(_configFilePath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);
                File.WriteAllText(_configFilePath, xml);
                Logger.Info("Config saved successfully.");
            }
            catch (Exception ex)
            {
                Logger.Warning("Config: Save error: " + ex.Message + "");
            }
        }

        private static string GetUserConfigPath()
        {
            try
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(localAppData))
                {
                    string colossalOrder = Path.Combine(localAppData, "Colossal Order");
                    string citiesSkylines = Path.Combine(colossalOrder, "Cities_Skylines");
                    string modConfig = Path.Combine(citiesSkylines, "TrafficOptimizer");
                    return Path.Combine(modConfig, "TrafficOptimizerConfig.xml");
                }
            }
            catch (Exception ex)
            {
                Logger.Warning("Config: Could not determine user configuration path: " + ex.Message);
            }

            return null;
        }

        private static string GetLegacyConfigPath()
        {
            try
            {
                string assemblyLocation = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(assemblyLocation))
                {
                    string assemblyDirectory = Path.GetDirectoryName(assemblyLocation);
                    if (!string.IsNullOrEmpty(assemblyDirectory))
                        return Path.Combine(assemblyDirectory, "TrafficOptimizerConfig.xml");
                }
            }
            catch (Exception ex)
            {
                Logger.Warning("Config: Could not determine legacy configuration path: " + ex.Message);
            }

            return null;
        }

        /// <summary>
        /// Простая XML-сериализация вручную (без зависимостей).
        /// </summary>
        private static string SerializeToXml(ConfigData data)
        {
            Normalize(data);
            return "<?xml version=\"1.0\" encoding=\"utf-8\"?>" + Environment.NewLine +
                   "<TrafficOptimizerConfig>" + Environment.NewLine +
                   "  <EnableStatistics>" + data.EnableStatistics + "</EnableStatistics>" + Environment.NewLine +
                   "  <EnableBottleneckDetection>" + data.EnableBottleneckDetection + "</EnableBottleneckDetection>" + Environment.NewLine +
                   "  <DebugMode>" + data.DebugMode + "</DebugMode>" + Environment.NewLine +
                   "  <ScanInterval>" + data.ScanInterval.ToString(CultureInfo.InvariantCulture) + "</ScanInterval>" + Environment.NewLine +
                   "  <ScanDepthMode>" + data.ScanDepthMode.ToString(CultureInfo.InvariantCulture) + "</ScanDepthMode>" + Environment.NewLine +
                   "  <EnableAdaptiveScanning>" + data.EnableAdaptiveScanning + "</EnableAdaptiveScanning>" + Environment.NewLine +
                   "  <MinFpsThreshold>" + data.MinFpsThreshold.ToString(CultureInfo.InvariantCulture) + "</MinFpsThreshold>" + Environment.NewLine +
                   "  <StartupDelaySeconds>" + data.StartupDelaySeconds.ToString(CultureInfo.InvariantCulture) + "</StartupDelaySeconds>" + Environment.NewLine +
                   "  <EnableAutomaticLaneConnections>" + data.EnableAutomaticLaneConnections + "</EnableAutomaticLaneConnections>" + Environment.NewLine +
                   "  <EnableAutomaticInterventions>" + data.EnableAutomaticInterventions + "</EnableAutomaticInterventions>" + Environment.NewLine +
                   "  <AnalysisMode>" + data.AnalysisMode.ToString(CultureInfo.InvariantCulture) + "</AnalysisMode>" + Environment.NewLine +
                   "  <MinimumLaneSamples>" + data.MinimumLaneSamples.ToString(CultureInfo.InvariantCulture) + "</MinimumLaneSamples>" + Environment.NewLine +
                   "  <HighRawDensityThreshold>" + data.HighRawDensityThreshold.ToString(CultureInfo.InvariantCulture) + "</HighRawDensityThreshold>" + Environment.NewLine +
                   "  <MinimumRawDensityDifference>" + data.MinimumRawDensityDifference.ToString(CultureInfo.InvariantCulture) + "</MinimumRawDensityDifference>" + Environment.NewLine +
                   "  <SlowRelativeSpeedThresholdTenThousandths>" + data.SlowRelativeSpeedThresholdTenThousandths.ToString(CultureInfo.InvariantCulture) + "</SlowRelativeSpeedThresholdTenThousandths>" + Environment.NewLine +
                   "  <SevereRelativeSpeedThresholdTenThousandths>" + data.SevereRelativeSpeedThresholdTenThousandths.ToString(CultureInfo.InvariantCulture) + "</SevereRelativeSpeedThresholdTenThousandths>" + Environment.NewLine +
                   "  <LaneSpeedDifferenceThresholdTenThousandths>" + data.LaneSpeedDifferenceThresholdTenThousandths.ToString(CultureInfo.InvariantCulture) + "</LaneSpeedDifferenceThresholdTenThousandths>" + Environment.NewLine +
                   "  <MinimumPersistentWindows>" + data.MinimumPersistentWindows.ToString(CultureInfo.InvariantCulture) + "</MinimumPersistentWindows>" + Environment.NewLine +
                   "</TrafficOptimizerConfig>";
        }

        /// <summary>
        /// Простая XML-десериализация вручную.
        /// </summary>
        private static ConfigData DeserializeFromXml(string xml)
        {
            var data = new ConfigData();

            if (string.IsNullOrEmpty(xml))
                return data;

            XmlDocument document = new XmlDocument();
            document.XmlResolver = null;
            using (StringReader stringReader = new StringReader(xml))
            using (XmlTextReader reader = new XmlTextReader(stringReader))
            {
#pragma warning disable 0618
                reader.ProhibitDtd = true;
#pragma warning restore 0618
                document.Load(reader);
            }

            if (document.DocumentElement == null ||
                document.DocumentElement.Name != "TrafficOptimizerConfig")
                throw new InvalidDataException("Unexpected configuration root element.");

            data.EnableStatistics = ParseXmlBool(document, "EnableStatistics", data.EnableStatistics);
            data.EnableBottleneckDetection = ParseXmlBool(document, "EnableBottleneckDetection", data.EnableBottleneckDetection);
            data.DebugMode = ParseXmlBool(document, "DebugMode", data.DebugMode);
            data.ScanInterval = ParseXmlInt(document, "ScanInterval", data.ScanInterval);
            data.ScanDepthMode = ParseXmlInt(document, "ScanDepthMode", data.ScanDepthMode);
            data.EnableAdaptiveScanning = ParseXmlBool(document, "EnableAdaptiveScanning", data.EnableAdaptiveScanning);
            data.MinFpsThreshold = ParseXmlInt(document, "MinFpsThreshold", data.MinFpsThreshold);
            data.StartupDelaySeconds = ParseXmlInt(document, "StartupDelaySeconds", data.StartupDelaySeconds);
            data.EnableAutomaticLaneConnections = ParseXmlBool(document, "EnableAutomaticLaneConnections", data.EnableAutomaticLaneConnections);
            data.EnableAutomaticInterventions = ParseXmlBool(document, "EnableAutomaticInterventions", data.EnableAutomaticInterventions);
            data.AnalysisMode = ParseXmlInt(document, "AnalysisMode", data.AnalysisMode);
            data.MinimumLaneSamples = ParseXmlInt(document, "MinimumLaneSamples", data.MinimumLaneSamples);
            data.HighRawDensityThreshold = ParseXmlInt(document, "HighRawDensityThreshold", data.HighRawDensityThreshold);
            data.MinimumRawDensityDifference = ParseXmlInt(document, "MinimumRawDensityDifference", data.MinimumRawDensityDifference);
            data.SlowRelativeSpeedThresholdTenThousandths = ParseXmlInt(document, "SlowRelativeSpeedThresholdTenThousandths", data.SlowRelativeSpeedThresholdTenThousandths);
            data.SevereRelativeSpeedThresholdTenThousandths = ParseXmlInt(document, "SevereRelativeSpeedThresholdTenThousandths", data.SevereRelativeSpeedThresholdTenThousandths);
            data.LaneSpeedDifferenceThresholdTenThousandths = ParseXmlInt(document, "LaneSpeedDifferenceThresholdTenThousandths", data.LaneSpeedDifferenceThresholdTenThousandths);
            data.MinimumPersistentWindows = ParseXmlInt(document, "MinimumPersistentWindows", data.MinimumPersistentWindows);

            Normalize(data);

            return data;
        }

        private static bool ParseXmlBool(XmlDocument document, string tag, bool defaultValue)
        {
            XmlNode node = document.SelectSingleNode("/TrafficOptimizerConfig/" + tag);
            if (node == null)
                return defaultValue;

            bool result;
            if (bool.TryParse(node.InnerText.Trim(), out result))
                return result;

            Logger.Warning("Config: Invalid boolean value for " + tag + "; using the default.");
            return defaultValue;
        }

        private static int ParseXmlInt(XmlDocument document, string tag, int defaultValue)
        {
            XmlNode node = document.SelectSingleNode("/TrafficOptimizerConfig/" + tag);
            if (node == null)
                return defaultValue;

            int result;
            if (int.TryParse(node.InnerText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
                return result;

            Logger.Warning("Config: Invalid integer value for " + tag + "; using the default.");
            return defaultValue;
        }

        private static void Normalize(ConfigData data)
        {
            data.ScanInterval = Math.Max(120, Math.Min(600, data.ScanInterval));
            data.ScanDepthMode = Math.Max(1, Math.Min(2, data.ScanDepthMode));
            data.MinFpsThreshold = Math.Max(30, Math.Min(120, data.MinFpsThreshold));
            data.StartupDelaySeconds = Math.Max(0, Math.Min(120, data.StartupDelaySeconds));
            data.AnalysisMode = Math.Max(0, Math.Min(2, data.AnalysisMode));
            data.MinimumLaneSamples = Math.Max(1, Math.Min(100, data.MinimumLaneSamples));
            data.HighRawDensityThreshold = Math.Max(1, Math.Min(255, data.HighRawDensityThreshold));
            data.MinimumRawDensityDifference =
                Math.Max(1, Math.Min(255, data.MinimumRawDensityDifference));
            data.SlowRelativeSpeedThresholdTenThousandths =
                Math.Max(1000, Math.Min(9500, data.SlowRelativeSpeedThresholdTenThousandths));
            data.SevereRelativeSpeedThresholdTenThousandths =
                Math.Max(500, Math.Min(data.SlowRelativeSpeedThresholdTenThousandths - 1,
                    data.SevereRelativeSpeedThresholdTenThousandths));
            data.LaneSpeedDifferenceThresholdTenThousandths =
                Math.Max(250, Math.Min(8000, data.LaneSpeedDifferenceThresholdTenThousandths));
            data.MinimumPersistentWindows =
                Math.Max(2, Math.Min(12, data.MinimumPersistentWindows));
        }
    }
}

