using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using TrafficOptimizer.Core;
using TrafficOptimizer.Models;

namespace TrafficOptimizer.Services
{
    internal static class TMPEBridge
    {
        private const string ImplementationsTypeName = "TrafficManager.API.Implementations";
        private const string ManagerFactoryTypeName = "TrafficManager.API.Manager.IManagerFactory";
        private const string LaneConnectionManagerTypeName = "TrafficManager.API.Manager.ILaneConnectionManager";
        private const string LaneArrowManagerTypeName = "TrafficManager.API.Manager.ILaneArrowManager";
        private const string LaneArrowTypeName = "TrafficManager.API.Traffic.Enums.LaneArrows";
        private const string TrafficMeasurementManagerTypeName = "TrafficManager.API.Manager.ITrafficMeasurementManager";
        private const string LaneTrafficDataTypeName = "TrafficManager.API.Traffic.Data.LaneTrafficData";

        private static bool _resolutionAttempted;
        private static object _managerFactory;
        private static object _laneConnectionManager;
        private static object _laneArrowManager;
        private static object _trafficMeasurementManager;
        private static MethodInfo _hasNodeConnections;
        private static MethodInfo _addLaneConnection;
        private static MethodInfo _removeLaneConnection;
        private static MethodInfo _getFinalLaneArrows;
        private static MethodInfo _getLaneTrafficData;
        private static object[] _laneTrafficGetterArguments;
        private static readonly object _laneTrafficReadLock = new object();
        private static FieldInfo _trafficBufferField;
        private static FieldInfo _lastTrafficBufferField;
        private static FieldInfo _maxTrafficBufferField;
        private static FieldInfo _meanSpeedField;
        private static object _roadTransitionGroup;
        private static int _leftArrowValue;
        private static int _forwardArrowValue;
        private static int _rightArrowValue;
        private static bool _connectionApiAvailable;
        private static bool _arrowReadApiAvailable;
        private static bool _laneTrafficApiAvailable;
        private static string _laneTrafficApiStatus;
        private static readonly HashSet<string> _loggedWarnings = new HashSet<string>();

        public static void ResetCache()
        {
            _resolutionAttempted = false;
            _managerFactory = null;
            _laneConnectionManager = null;
            _laneArrowManager = null;
            _trafficMeasurementManager = null;
            _hasNodeConnections = null;
            _addLaneConnection = null;
            _removeLaneConnection = null;
            _getFinalLaneArrows = null;
            _getLaneTrafficData = null;
            _laneTrafficGetterArguments = null;
            _trafficBufferField = null;
            _lastTrafficBufferField = null;
            _maxTrafficBufferField = null;
            _meanSpeedField = null;
            _roadTransitionGroup = null;
            _leftArrowValue = 0;
            _forwardArrowValue = 0;
            _rightArrowValue = 0;
            _connectionApiAvailable = false;
            _arrowReadApiAvailable = false;
            _laneTrafficApiAvailable = false;
            _laneTrafficApiStatus = "TM:PE API resolution has not run.";
            _loggedWarnings.Clear();
        }

        public static bool IsLaneTrafficApiAvailable()
        {
            ResolveApi();
            return _laneTrafficApiAvailable && _trafficMeasurementManager != null;
        }

        public static string GetLaneTrafficApiStatus()
        {
            ResolveApi();
            return _laneTrafficApiStatus ??
                   "TM:PE lane measurement status is unavailable.";
        }

        public static bool TryReadLaneTrafficSample(
            ushort segmentId,
            uint laneId,
            byte laneIndex,
            int laneDirection,
            out LaneTrafficSample sample,
            out LaneTrafficReadStatus readStatus)
        {
            sample = default(LaneTrafficSample);
            readStatus = LaneTrafficReadStatus.ApiUnavailable;
            if (laneId == 0)
            {
                readStatus = LaneTrafficReadStatus.InvalidLane;
                return false;
            }

            if (!_laneTrafficApiAvailable ||
                _trafficMeasurementManager == null ||
                _getLaneTrafficData == null ||
                _laneTrafficGetterArguments == null)
                return false;

            try
            {
                object value;
                Monitor.Enter(_laneTrafficReadLock);
                try
                {
                    _laneTrafficGetterArguments[0] = segmentId;
                    _laneTrafficGetterArguments[1] = laneIndex;
                    _laneTrafficGetterArguments[2] = null;
                    object result = _getLaneTrafficData.Invoke(
                        _trafficMeasurementManager,
                        _laneTrafficGetterArguments);
                    if (!(result is bool) || !(bool)result)
                    {
                        readStatus = LaneTrafficReadStatus.NoRecentSample;
                        return false;
                    }

                    value = _laneTrafficGetterArguments[2];
                }
                finally
                {
                    Monitor.Exit(_laneTrafficReadLock);
                }

                if (value == null)
                {
                    readStatus = LaneTrafficReadStatus.NoRecentSample;
                    return false;
                }

                ushort recentSamples =
                    (ushort)_lastTrafficBufferField.GetValue(value);
                if (recentSamples == 0)
                {
                    readStatus = LaneTrafficReadStatus.NoRecentSample;
                    return false;
                }

                sample = new LaneTrafficSample(
                    segmentId,
                    laneId,
                    laneIndex,
                    laneDirection,
                    (ushort)_trafficBufferField.GetValue(value),
                    recentSamples,
                    (ushort)_maxTrafficBufferField.GetValue(value),
                    (ushort)_meanSpeedField.GetValue(value));
                readStatus = LaneTrafficReadStatus.Available;
                return true;
            }
            catch (Exception ex)
            {
                readStatus = LaneTrafficReadStatus.ReadFailed;
                WarnOnce("lane-traffic-sample-read-failed", "TM:PE lane traffic sample could not be read: " + ex.Message);
                return false;
            }
        }

        public static bool TryGetLaneConnectionApi(
            out object manager,
            out MethodInfo hasNodeConnections,
            out MethodInfo addLaneConnection,
            out MethodInfo removeLaneConnection,
            out object transitionGroup)
        {
            ResolveApi();
            manager = _laneConnectionManager;
            hasNodeConnections = _hasNodeConnections;
            addLaneConnection = _addLaneConnection;
            removeLaneConnection = _removeLaneConnection;
            transitionGroup = _roadTransitionGroup;
            return _connectionApiAvailable;
        }

        public static bool TryReadFinalLaneArrows(uint laneId, out int arrowMask)
        {
            arrowMask = 0;
            ResolveApi();
            if (!_arrowReadApiAvailable)
                return false;

            try
            {
                object arrows = _getFinalLaneArrows.Invoke(
                    _laneArrowManager,
                    new object[] { laneId });
                if (arrows == null || !arrows.GetType().IsEnum)
                {
                    WarnOnce("invalid-arrow-value", "TM:PE returned an invalid lane-arrow value; automatic lane connections are skipped.");
                    return false;
                }

                return TryNormalizeArrowMask(arrows, out arrowMask);
            }
            catch (Exception ex)
            {
                WarnOnce("arrow-query-failed", "TM:PE lane-arrow query failed; automatic lane connections are skipped: " + ex.Message);
                return false;
            }
        }

        public static bool TryAddLaneConnection(
            object manager,
            MethodInfo method,
            uint sourceLaneId,
            uint targetLaneId,
            bool sourceStartNode,
            object transitionGroup)
        {
            return InvokeConnectionMethod(
                manager,
                method,
                sourceLaneId,
                targetLaneId,
                sourceStartNode,
                transitionGroup);
        }

        public static bool TryRemoveLaneConnection(
            object manager,
            MethodInfo method,
            uint sourceLaneId,
            uint targetLaneId,
            bool sourceStartNode,
            object transitionGroup)
        {
            return InvokeConnectionMethod(
                manager,
                method,
                sourceLaneId,
                targetLaneId,
                sourceStartNode,
                transitionGroup);
        }

        private static bool InvokeConnectionMethod(
            object manager,
            MethodInfo method,
            uint sourceLaneId,
            uint targetLaneId,
            bool sourceStartNode,
            object transitionGroup)
        {
            if (manager == null || method == null || transitionGroup == null)
                return false;

            try
            {
                object result = method.Invoke(
                    manager,
                    new object[]
                    {
                        sourceLaneId,
                        targetLaneId,
                        sourceStartNode,
                        transitionGroup
                    });
                if (result is bool)
                {
                    if (!(bool)result)
                        WarnOnce("connection-rejected", "TM:PE rejected a lane-connection operation; no success was recorded.");
                    return (bool)result;
                }

                WarnOnce("unexpected-connection-result", "TM:PE lane-connection method returned an unexpected result.");
                return false;
            }
            catch (Exception ex)
            {
                WarnOnce("connection-operation-failed", "TM:PE lane-connection operation failed: " + ex.Message);
                return false;
            }
        }

        private static void ResolveApi()
        {
            if (_resolutionAttempted)
                return;

            _resolutionAttempted = true;

            try
            {
                Type implementationsType = FindType(ImplementationsTypeName);
                Type factoryType = FindType(ManagerFactoryTypeName);
                if (object.ReferenceEquals(implementationsType, null) ||
                    object.ReferenceEquals(factoryType, null))
                {
                    _laneTrafficApiStatus = "TM:PE API assemblies are unavailable.";
                    WarnOnce("api-not-found", "TM:PE API was not found; automatic junction configuration is disabled.");
                    return;
                }

                PropertyInfo factoryProperty = implementationsType.GetProperty(
                    "ManagerFactory",
                    BindingFlags.Public | BindingFlags.Static);
                if (factoryProperty == null)
                {
                    _laneTrafficApiStatus = "TM:PE manager factory is unavailable.";
                    WarnOnce("factory-not-found", "TM:PE ManagerFactory API was not found; automatic junction configuration is disabled.");
                    return;
                }

                _managerFactory = factoryProperty.GetValue(null, null);
                if (_managerFactory == null)
                {
                    _laneTrafficApiStatus = "TM:PE manager factory is not ready.";
                    WarnOnce("factory-not-ready", "TM:PE ManagerFactory is not ready; automatic junction configuration is disabled for this city.");
                    return;
                }

                PropertyInfo connectionManagerProperty = factoryType.GetProperty("LaneConnectionManager");
                PropertyInfo arrowManagerProperty = factoryType.GetProperty("LaneArrowManager");
                PropertyInfo trafficMeasurementManagerProperty = factoryType.GetProperty("TrafficMeasurementManager");

                if (connectionManagerProperty != null)
                    _laneConnectionManager = connectionManagerProperty.GetValue(_managerFactory, null);
                if (arrowManagerProperty != null)
                    _laneArrowManager = arrowManagerProperty.GetValue(_managerFactory, null);
                if (trafficMeasurementManagerProperty != null)
                    _trafficMeasurementManager = trafficMeasurementManagerProperty.GetValue(_managerFactory, null);

                ResolveConnectionMethods();
                ResolveArrowReader();
                ResolveLaneTrafficReader();

                if (!_connectionApiAvailable || !_arrowReadApiAvailable)
                    WarnOnce("lane-api-incomplete", "TM:PE lane APIs are incomplete; automatic junction configuration is disabled to preserve user settings.");
            }
            catch (Exception ex)
            {
                _laneTrafficApiStatus = "TM:PE API resolution failed; see warning log.";
                WarnOnce("api-resolution-failed", "TM:PE API resolution failed; automatic junction configuration is disabled: " + ex.Message);
            }
        }

        private static void ResolveLaneTrafficReader()
        {
            Type measurementManagerType = FindType(TrafficMeasurementManagerTypeName);
            Type laneTrafficDataType = FindType(LaneTrafficDataTypeName);
            if (object.ReferenceEquals(measurementManagerType, null) ||
                object.ReferenceEquals(laneTrafficDataType, null) ||
                _trafficMeasurementManager == null)
            {
                _laneTrafficApiStatus = "TM:PE lane measurement API or manager is unavailable.";
                WarnOnce("lane-traffic-api-not-found", "TM:PE lane traffic measurement API is unavailable; per-lane telemetry is omitted.");
                return;
            }

            MethodInfo getLaneTrafficData = measurementManagerType.GetMethod(
                "GetLaneTrafficData",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new Type[]
                {
                    typeof(ushort),
                    typeof(byte),
                    laneTrafficDataType.MakeByRefType()
                },
                null);

            if (getLaneTrafficData == null ||
                !object.ReferenceEquals(
                    getLaneTrafficData.ReturnType,
                    typeof(bool)))
            {
                _laneTrafficApiStatus = "TM:PE lane getter signature is incompatible.";
                WarnOnce("lane-traffic-api-incompatible", "TM:PE lane traffic measurement API has an incompatible signature; per-lane telemetry is omitted.");
                return;
            }

            _trafficBufferField = GetLaneTrafficField(laneTrafficDataType, "trafficBuffer");
            _lastTrafficBufferField = GetLaneTrafficField(laneTrafficDataType, "lastTrafficBuffer");
            _maxTrafficBufferField = GetLaneTrafficField(laneTrafficDataType, "maxTrafficBuffer");
            _meanSpeedField = GetLaneTrafficField(laneTrafficDataType, "meanSpeed");

            _getLaneTrafficData = getLaneTrafficData;
            _laneTrafficGetterArguments = new object[3];
            _laneTrafficApiAvailable =
                _trafficBufferField != null &&
                _lastTrafficBufferField != null &&
                _maxTrafficBufferField != null &&
                _meanSpeedField != null;

            if (_laneTrafficApiAvailable)
            {
                _laneTrafficApiStatus =
                    "TM:PE lane API available; source sample age is not exposed.";
            }
            else
            {
                _laneTrafficApiStatus = "TM:PE lane-data fields are incompatible.";
                WarnOnce("lane-traffic-fields-incompatible", "TM:PE lane traffic data fields are incompatible; per-lane telemetry is omitted.");
            }
        }

        private static FieldInfo GetLaneTrafficField(Type laneTrafficDataType, string name)
        {
            FieldInfo field = laneTrafficDataType.GetField(
                name,
                BindingFlags.Public | BindingFlags.Instance);
            if (field == null ||
                !object.ReferenceEquals(field.FieldType, typeof(ushort)))
                return null;

            return field;
        }

        private static void ResolveConnectionMethods()
        {
            Type laneManagerType = FindType(LaneConnectionManagerTypeName);
            if (object.ReferenceEquals(laneManagerType, null) ||
                _laneConnectionManager == null)
                return;

            _hasNodeConnections = laneManagerType.GetMethod(
                "HasNodeConnections",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new Type[] { typeof(ushort) },
                null);

            MethodInfo[] methods = _laneConnectionManager.GetType().GetMethods(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (method.Name != "AddLaneConnection" && method.Name != "RemoveLaneConnection")
                    continue;

                ParameterInfo[] parameters = method.GetParameters();
                if (!object.ReferenceEquals(method.ReturnType, typeof(bool)) ||
                    parameters.Length != 4 ||
                    !object.ReferenceEquals(parameters[0].ParameterType, typeof(uint)) ||
                    !object.ReferenceEquals(parameters[1].ParameterType, typeof(uint)) ||
                    !object.ReferenceEquals(parameters[2].ParameterType, typeof(bool)) ||
                    !parameters[3].ParameterType.IsEnum ||
                    parameters[3].ParameterType.Name != "LaneEndTransitionGroup")
                    continue;

                if (method.Name == "AddLaneConnection")
                {
                    _addLaneConnection = method;
                    _roadTransitionGroup = Enum.Parse(parameters[3].ParameterType, "Road");
                }
                else
                {
                    _removeLaneConnection = method;
                }
            }

            _connectionApiAvailable = _hasNodeConnections != null &&
                                      _addLaneConnection != null &&
                                      _removeLaneConnection != null &&
                                      _roadTransitionGroup != null;
        }

        private static void ResolveArrowReader()
        {
            Type arrowManagerType = FindType(LaneArrowManagerTypeName);
            Type arrowType = FindType(LaneArrowTypeName);
            if (object.ReferenceEquals(arrowManagerType, null) ||
                object.ReferenceEquals(arrowType, null) ||
                _laneArrowManager == null)
                return;

            _getFinalLaneArrows = arrowManagerType.GetMethod(
                "GetFinalLaneArrows",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new Type[] { typeof(uint) },
                null);

            if (_getFinalLaneArrows == null ||
                !object.ReferenceEquals(_getFinalLaneArrows.ReturnType, arrowType))
                return;

            try
            {
                _leftArrowValue = Convert.ToInt32(Enum.Parse(arrowType, "Left"));
                _forwardArrowValue = Convert.ToInt32(Enum.Parse(arrowType, "Forward"));
                _rightArrowValue = Convert.ToInt32(Enum.Parse(arrowType, "Right"));
                int allArrowValues = _leftArrowValue | _forwardArrowValue | _rightArrowValue;
                _arrowReadApiAvailable =
                    _leftArrowValue > 0 &&
                    _forwardArrowValue > 0 &&
                    _rightArrowValue > 0 &&
                    (_leftArrowValue & (_leftArrowValue - 1)) == 0 &&
                    (_forwardArrowValue & (_forwardArrowValue - 1)) == 0 &&
                    (_rightArrowValue & (_rightArrowValue - 1)) == 0 &&
                    (_leftArrowValue & _forwardArrowValue) == 0 &&
                    (_leftArrowValue & _rightArrowValue) == 0 &&
                    (_forwardArrowValue & _rightArrowValue) == 0 &&
                    allArrowValues != 0;
            }
            catch (Exception ex)
            {
                WarnOnce("arrow-enum-invalid", "TM:PE lane-arrow values could not be resolved; automatic lane connections are disabled: " + ex.Message);
            }
        }

        private static bool TryNormalizeArrowMask(object arrows, out int arrowMask)
        {
            arrowMask = 0;
            int rawFlags = Convert.ToInt32(arrows);
            int knownFlags = _leftArrowValue | _forwardArrowValue | _rightArrowValue;
            if ((rawFlags & ~knownFlags) != 0)
            {
                WarnOnce("unknown-arrow-flags", "TM:PE returned unsupported lane-arrow flags; automatic lane connections are skipped.");
                return false;
            }

            if ((rawFlags & _leftArrowValue) != 0)
                arrowMask |= 1;
            if ((rawFlags & _forwardArrowValue) != 0)
                arrowMask |= 2;
            if ((rawFlags & _rightArrowValue) != 0)
                arrowMask |= 4;

            return true;
        }

        private static Type FindType(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(fullName, false);
                if (!object.ReferenceEquals(type, null))
                    return type;
            }

            return null;
        }

        private static void WarnOnce(string key, string message)
        {
            if (_loggedWarnings.Add(key))
                Logger.Warning(message);
        }
    }
}
