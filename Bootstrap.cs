using System;
using TrafficOptimizer.Services;
using TrafficOptimizer.Utils;
using TrafficOptimizer.Patches;

namespace TrafficOptimizer.Core
{
    /// <summary>
    /// Центральный запуск TrafficOptimizer.
    /// Отвечает за правильный порядок инициализации компонентов.
    /// Исправленная версия: добавлена загрузка Config, улучшен порядок.
    /// </summary>
    public static class Bootstrap
    {
        private delegate void ShutdownAction();

        private static bool _initialized;


        /// <summary>
        /// Запуск всех систем мода.
        /// </summary>
        public static void Initialize()
        {
            if (_initialized)
            {
                Logger.Warning("Bootstrap already initialized.");
                return;
            }

            try
            {
                // 1. Сначала логгер (чтобы все остальные могли писать логи)
                Logger.Initialize();

                Logger.Info(
                    VersionInfo.FullName + " starting...");


                // 2. Загрузка конфигурации
                Config.Load();

                Logger.Info(
                    "Config loaded.");

                // 3. Инициализация состояния
                GameState.Initialize();
                GameState.DebugMode = Config.Data.DebugMode;


                Logger.Info(
                    "Core systems initialized.");


                // 4. Harmony — патчи для изменения поведения игры
                HarmonyBootstrap.Initialize();
                

                
                if (GameState.HarmonyInitialized)
                {
                    Logger.Info(
                        "Harmony system initialized.");
                }



                // 5. Утилиты анализа
                RoadAnalyzer.Initialize();

                VehicleAnalyzer.Initialize();



                // 6. Сервисы
                ServiceManager.Initialize();


                _initialized = true;


                Logger.Info(
                    "TrafficOptimizer startup completed.");
            }
            catch (Exception ex)
            {
                Logger.Exception(ex);

                CleanupAfterFailedInitialization();
                _initialized = false;
                Logger.Error("TrafficOptimizer failed to initialize, but game will continue.");
            }
        }


        /// <summary>
        /// Корректное завершение работы мода.
        /// </summary>
        public static void Shutdown()
        {
            if (!_initialized)
                return;


            Logger.Info("Stopping TrafficOptimizer...");
            RunShutdownStep("services", ServiceManager.Shutdown);
            RunShutdownStep("road analyzer", RoadAnalyzer.Shutdown);
            RunShutdownStep("vehicle analyzer", VehicleAnalyzer.Shutdown);
            RunShutdownStep("Harmony", HarmonyBootstrap.Shutdown);
            RunShutdownStep("configuration", Config.Save);
            _initialized = false;
            Logger.Shutdown();
        }

        private static void CleanupAfterFailedInitialization()
        {
            RunShutdownStep("services after failed initialization", ServiceManager.Shutdown);
            RunShutdownStep("road analyzer after failed initialization", RoadAnalyzer.Shutdown);
            RunShutdownStep("vehicle analyzer after failed initialization", VehicleAnalyzer.Shutdown);
            RunShutdownStep("Harmony after failed initialization", HarmonyBootstrap.Shutdown);
            RunShutdownStep("configuration after failed initialization", Config.Save);
        }

        private static void RunShutdownStep(string name, ShutdownAction action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to shut down " + name + ".");
                Logger.Exception(ex);
            }
        }
    }
}
