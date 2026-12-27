using System;
using System.Collections.Generic;
using TrafficOptimizer.Core;

namespace TrafficOptimizer.Services
{
    /// <summary>
    /// Управляет всеми сервисами TrafficOptimizer.
    /// </summary>
    public static class ServiceManager
    {
        private static readonly List<ServiceBase> _services =
            new List<ServiceBase>();


        private static bool _initialized;


        /// <summary>
        /// Регистрация сервисов.
        /// </summary>
        public static void Initialize()
        {
            if (_initialized)
                return;

            Logger.Info("Initializing services...");
            ServiceLocator.Clear();
            _services.Clear();

            try
            {
                RegisterServices();

                int initializedCount = 0;
                foreach (ServiceBase service in _services)
                {
                    if (InitializeAndRegisterService(service))
                        initializedCount++;
                }

                _initialized = true;
                Logger.Info("Services initialized: " + initializedCount);
            }
            catch
            {
                ShutdownServices();
                _services.Clear();
                ServiceLocator.Clear();
                _initialized = false;
                throw;
            }
        }

        internal static bool InitializeAndRegisterService(ServiceBase service)
        {
            if (service == null)
                throw new ArgumentNullException("service");

            service.Initialize();
            if (!service.IsInitialized)
            {
                Logger.Warning(
                    "Service was not registered because initialization failed: " +
                    service.Name);
                return false;
            }

            ServiceLocator.Register(service);
            return true;
        }

        private static void RegisterServices()
        {
            _services.Clear();


            _services.Add(
                new TrafficService());


            _services.Add(
                new DecisionEngine());


            _services.Add(
                new StatisticsService());

            _services.Add(
                new JunctionConnectionService());
        }



        /// <summary>
        /// Обновление всех сервисов.
        /// </summary>
        public static void UpdateAll()
        {
            if (!_initialized)
                return;


            foreach (var service in _services)
            {
                service.Update();
            }
        }



        /// <summary>
        /// Остановка всех сервисов.
        /// </summary>
        public static void Shutdown()
        {
            if (_initialized)
                Logger.Info("Shutting down services...");

            try
            {
                ShutdownServices();
            }
            finally
            {
                _services.Clear();
                ServiceLocator.Clear();
                _initialized = false;
            }
        }

        private static void ShutdownServices()
        {
            foreach (ServiceBase service in _services)
                service.Shutdown();
        }
    }
}