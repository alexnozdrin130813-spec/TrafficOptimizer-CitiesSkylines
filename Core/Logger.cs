using System;
using System.IO;
using System.Text;
using System.Threading;

namespace TrafficOptimizer.Core
{
    /// <summary>
    /// Центральная система логирования TrafficOptimizer.
    /// Все сообщения мода проходят только через этот класс.
    /// Исправленная версия: добавлен fallback-логгер в файл игры
    /// и защита от NullReferenceException.
    /// </summary>
    public static class Logger
    {
        private static bool _initialized;
        private static readonly object FallbackLogLock = new object();

        /// <summary>
        /// Инициализация логгера.
        /// Вызывать один раз при загрузке мода.
        /// </summary>
        public static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
        }

        /// <summary>
        /// Информационное сообщение.
        /// </summary>
        public static void Info(string message)
        {
            Write("INFO", message);
        }

        /// <summary>
        /// Предупреждение.
        /// </summary>
        public static void Warning(string message)
        {
            Write("WARNING", message);
        }

        /// <summary>
        /// Сообщение об ошибке.
        /// </summary>
        public static void Error(string message)
        {
            Write("ERROR", message);
        }

        /// <summary>
        /// Запись исключения.
        /// </summary>
        public static void Exception(Exception ex)
        {
            if (ex == null)
                return;

            Write("EXCEPTION", ex.ToString());
        }

        public static void Exception(string context, Exception ex)
        {
            if (ex == null)
                return;

            Write(
                "EXCEPTION",
                (context ?? "Unhandled operation failure") +
                Environment.NewLine +
                ex);
        }

        /// <summary>
        /// Debug сообщение.
        /// Записывается, когда включён DebugMode, в том числе в Release-сборке.
        /// </summary>
        public static void Debug(string message)
        {
            if (GameState.DebugMode)
                Write("DEBUG", message);
        }

        /// <summary>
        /// Основной метод записи.
        /// </summary>
        private static void Write(string level, string message)
        {
            Write(
                level,
                message,
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData));
        }

        internal static void Write(
            string level,
            string message,
            string localAppDataRoot)
        {
            string entry =
                "[TrafficOptimizer] [" + level + "] " +
                (message ?? string.Empty);
            bool isError =
                string.Equals(level, "ERROR", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(level, "EXCEPTION", StringComparison.OrdinalIgnoreCase);
            Exception unityLogFailure = null;

            try
            {
                if (string.Equals(level, "WARNING", StringComparison.OrdinalIgnoreCase))
                {
                    UnityEngine.Debug.LogWarning(entry);
                }
                else if (isError)
                {
                    UnityEngine.Debug.LogError(entry);
                }
                else
                {
                    UnityEngine.Debug.Log(entry);
                }
            }
            catch (Exception ex)
            {
                unityLogFailure = ex;
            }

            if (isError || unityLogFailure != null)
            {
                string fallbackEntry = unityLogFailure == null
                    ? entry
                    : entry + Environment.NewLine +
                      "Unity Debug log sink failed: " + unityLogFailure;
                string fallbackFailure;
                if (!TryWriteFallback(
                        fallbackEntry,
                        localAppDataRoot,
                        out fallbackFailure))
                {
                    ReportLoggingFailure(entry, fallbackFailure);
                }
            }
        }

        internal static bool TryWriteFallback(
            string entry,
            string localAppDataRoot,
            out string failure)
        {
            failure = null;
            try
            {
                if (string.IsNullOrEmpty(localAppDataRoot))
                    throw new IOException("Local application-data directory is unavailable.");

                string directory = Path.Combine(localAppDataRoot, "Colossal Order");
                directory = Path.Combine(directory, "Cities_Skylines");
                directory = Path.Combine(directory, "TrafficOptimizer");
                Directory.CreateDirectory(directory);

                string path = Path.Combine(directory, "TrafficOptimizer.log");
                Monitor.Enter(FallbackLogLock);
                try
                {
                    using (StreamWriter writer = new StreamWriter(
                               path,
                               true,
                               new UTF8Encoding(false)))
                    {
                        writer.WriteLine(entry ?? string.Empty);
                    }
                }
                finally
                {
                    Monitor.Exit(FallbackLogLock);
                }

                return true;
            }
            catch (Exception ex)
            {
                failure = ex.ToString();
                return false;
            }
        }

        private static void ReportLoggingFailure(string entry, string failure)
        {
            string message =
                "[TrafficOptimizer] Could not write an exception to the fallback log. " +
                (failure ?? "Unknown fallback logging error.") +
                Environment.NewLine +
                (entry ?? string.Empty);
            try
            {
                UnityEngine.Debug.LogError(message);
            }
            catch (Exception)
            {
                try
                {
                    Console.Error.WriteLine(message);
                }
                catch (Exception)
                {
                }
            }
        }

        /// <summary>
        /// Очистка ресурсов.
        /// </summary>
        public static void Shutdown()
        {
            _initialized = false;
        }
    }
}
