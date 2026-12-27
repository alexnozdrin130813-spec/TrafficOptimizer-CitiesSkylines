using System.Reflection;

namespace TrafficOptimizer.Core
{
    /// <summary>
    /// Информация о версии TrafficOptimizer.
    /// </summary>
    public static class VersionInfo
    {
        /// <summary>
        /// Название мода.
        /// </summary>
        public const string ModName = "TrafficOptimizer";

        /// <summary>
        /// Текущая версия.
        /// </summary>
        public const string Version = "1.4.8 Stable";
        public const string AssemblyVersionNumber = "1.4.8.0";
        public const string AssemblyFileVersionNumber = "1.4.8.0";

        /// <summary>
        /// Автор.
        /// </summary>
        public const string Author = "Alexey Nozdrin";

        /// <summary>
        /// Harmony ID.
        /// </summary>
        public const string HarmonyId = "com.trafficoptimizer.mod";

        /// <summary>
        /// Полное название.
        /// </summary>
        public static string FullName
        {
            get
            {
                return ModName + " v" + Version;
            }
        }

        /// <summary>
        /// Версия сборки.
        /// </summary>
        public static string AssemblyVersion
        {
            get
            {
                try
                {
                    System.Version v = Assembly.GetExecutingAssembly().GetName().Version;
                    if (v != null)
                    {
                        return v.ToString();
                    }
                }
                catch
                {
                    // Игнорируем
                }
                return AssemblyVersionNumber;
            }
        }

        public static string AssemblyFileVersion
        {
            get
            {
                try
                {
                    AssemblyFileVersionAttribute attribute =
                        (AssemblyFileVersionAttribute)System.Attribute.GetCustomAttribute(
                            Assembly.GetExecutingAssembly(),
                            typeof(AssemblyFileVersionAttribute));
                    if (attribute != null)
                        return attribute.Version;
                }
                catch
                {
                    // Игнорируем
                }

                return AssemblyFileVersionNumber;
            }
        }

        public static string InformationalVersion
        {
            get { return Version; }
        }
    }
}
