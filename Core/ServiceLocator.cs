using System;
using System.Collections.Generic;

namespace TrafficOptimizer.Core
{
    /// <summary>
    /// Глобальный доступ к сервисам.
    /// </summary>
    public static class ServiceLocator
    {

        private static readonly Dictionary<Type, object> _services =
            new Dictionary<Type, object>();



        public static void Register<T>(
            T service)
            where T : class
        {
            if (service == null)
                throw new ArgumentNullException("service");

            Type type = service.GetType();

            _services[type] = service;
        }

        public static T Get<T>()
            where T : class
        {
            object service;

            if (_services.TryGetValue(
                    typeof(T),
                    out service))
            {
                return service as T;
            }

            return null;
        }

        public static void Clear()
        {
            _services.Clear();
        }

    }
}