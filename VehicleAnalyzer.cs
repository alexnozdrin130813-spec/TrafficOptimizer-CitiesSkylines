using System;
using System.Collections.Generic;
using ColossalFramework;
using TrafficOptimizer.Core;
using TrafficOptimizer.Models;

namespace TrafficOptimizer.Utils
{
    public static class VehicleAnalyzer
    {
        private static readonly List<VehicleData> _vehicles =
            new List<VehicleData>(16384);

        private static readonly Dictionary<ushort, TrackingState> _tracking =
            new Dictionary<ushort, TrackingState>();

        private static readonly HashSet<ushort> _seenVehicleIds =
            new HashSet<ushort>();

        private static readonly List<ushort> _staleVehicleIds =
            new List<ushort>();

        private static bool _cacheValid;
        private static bool _reportedVehicleReadFailure;

        private static int _vehicleCount;
        private static int _scannedSlotCount;
        private static int _availableSlotCount;
        private static int _readFailureCount;


        /// <summary>
        /// Инициализация анализатора транспорта.
        /// Вызывается один раз при запуске мода.
        /// </summary>
        public static void Initialize()
        {
            ClearCache();

            Logger.Info(
                "VehicleAnalyzer initialized.");
        }


        public static List<VehicleData> ScanVehicles(
            bool forceRefresh = false)
        {
            if (!forceRefresh && _cacheValid)
                return _vehicles;

            _vehicles.Clear();

            VehicleManager manager =
                Singleton<VehicleManager>.instance;

            if (manager == null || manager.m_vehicles.m_buffer == null)
            {
                Logger.Warning(
                    "VehicleManager not found.");

                _vehicleCount = 0;
                _scannedSlotCount = 0;
                _availableSlotCount = 0;
                _readFailureCount = 0;
                _cacheValid = false;
                ClearTrackingData();
                return _vehicles;
            }

            _availableSlotCount = Math.Min(
                (int)manager.m_vehicles.m_size,
                manager.m_vehicles.m_buffer.Length);
            int maxVehicles = GetScanLimit(_availableSlotCount);
            maxVehicles = Math.Min(maxVehicles, _availableSlotCount);
            _scannedSlotCount = maxVehicles;
            _seenVehicleIds.Clear();
            int readFailures = 0;

            for (int index = 0;
                 index < maxVehicles;
                 index++)
            {
                ushort vehicleId = (ushort)index;
                try
                {
                    Vehicle vehicle = manager.m_vehicles.m_buffer[index];
                    if (!IsValidVehicle(ref vehicle))
                        continue;

                    _seenVehicleIds.Add(vehicleId);
                    VehicleData data = CreateVehicleData(vehicleId, ref vehicle);
                    _vehicles.Add(data);
                }
                catch (Exception)
                {
                    _tracking.Remove(vehicleId);
                    readFailures++;
                }
            }

            PruneStaleTrackingData();
            _readFailureCount = readFailures;
            if (readFailures > 0 && !_reportedVehicleReadFailure)
            {
                Logger.Warning("VehicleAnalyzer skipped " + readFailures +
                               " vehicle records that could not be read; further per-scan warnings are suppressed.");
                _reportedVehicleReadFailure = true;
            }

            _vehicleCount = _vehicles.Count;

            _cacheValid = true;

            Logger.Debug(
                "Vehicle scan complete. Vehicles: " + _vehicleCount + "");

            return _vehicles;
        }

        public static int GetVehicleCount()
        {
            if (!_cacheValid)
                ScanVehicles();

            return _vehicleCount;
        }

        public static int ScannedSlotCount
        {
            get { return _scannedSlotCount; }
        }

        public static int AvailableSlotCount
        {
            get { return _availableSlotCount; }
        }

        public static int ReadFailureCount
        {
            get { return _readFailureCount; }
        }

        public static bool IsFullBufferScanComplete
        {
            get
            {
                return _availableSlotCount > 0 &&
                       _scannedSlotCount == _availableSlotCount &&
                       _readFailureCount == 0;
            }
        }

        private static int GetScanLimit(int totalVehicles)
        {
            int mode = Config.Data.ScanDepthMode;
            mode = Math.Max(1, Math.Min(2, mode));

            int effectiveMode = mode;
            if (Config.Data.EnableAdaptiveScanning)
            {
                float fps = GetCurrentFps();
                if (fps > 0f && fps < Config.Data.MinFpsThreshold)
                {
                    effectiveMode = Math.Max(1, mode - 1);
                }
            }

            switch (effectiveMode)
            {
                case 2:
                    return Math.Min(totalVehicles, 25000);
                default:
                    return Math.Min(totalVehicles, 10000);
            }
        }

        private static float GetCurrentFps()
        {
            try
            {
                return SimulationManager.instance != null && SimulationManager.instance.m_simulationTimeDelta > 0f
                    ? 1f / SimulationManager.instance.m_simulationTimeDelta
                    : 0f;
            }
            catch
            {
                return 0f;
            }
        }

        private static bool IsValidVehicle(
            ref Vehicle vehicle)
        {
            return (vehicle.m_flags &
                Vehicle.Flags.Created) != 0;
        }

        private static VehicleData CreateVehicleData(
            ushort vehicleId,
            ref Vehicle vehicle)
        {
            VehicleData data =
                new VehicleData();

            data.VehicleId = vehicleId;

            data.CurrentSegment =
                ResolveCurrentSegment(ref vehicle);

            // Исправлено: читаем реальную скорость из данных машины
            // В Vehicle.Frame.m_speed хранится текущая скорость
            // Или можно использовать GetLastFrameVelocity()
            float speed;
            if (!TryReadVehicleSpeed(ref vehicle, out speed))
                throw new InvalidOperationException("Vehicle velocity could not be read.");
            data.Speed = speed;

            data.IsStuck = CalculateStuck(vehicleId, ref vehicle, data.Speed);

            data.Type =
                GetVehicleType(vehicle.Info);

            return data;
        }

        /// <summary>
        /// Читает реальную скорость машины из игровых данных.
        /// </summary>
        private static bool TryReadVehicleSpeed(ref Vehicle vehicle, out float speed)
        {
            speed = 0f;
            try
            {
                UnityEngine.Vector3 velocity = vehicle.GetLastFrameVelocity();
                float measuredSpeed = velocity.magnitude;
                if (float.IsNaN(measuredSpeed) || float.IsInfinity(measuredSpeed))
                    return false;

                speed = measuredSpeed * 0.01f;
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Определяет текущий сегмент дороги, на котором находится машина.
        /// Идёт через путь машины (PathUnit), т.к. у Vehicle нет прямой
        /// ссылки на сегмент, а у NetSegment нет списка машин напрямую.
        /// </summary>
        private static ushort ResolveCurrentSegment(
            ref Vehicle vehicle)
        {
            if (vehicle.m_path == 0)
                return 0;

            PathManager pathManager =
                Singleton<PathManager>.instance;
            if (pathManager == null || pathManager.m_pathUnits.m_buffer == null)
                return 0;

            uint pathId = vehicle.m_path;
            if (pathId == 0 || pathId >= pathManager.m_pathUnits.m_buffer.Length)
                return 0;

            byte pathPositionIndex =
                vehicle.m_pathPositionIndex;

            if (pathPositionIndex == 255)
                pathPositionIndex = 0;

            int positionIndex = pathPositionIndex >> 1;
            PathUnit pathUnit = pathManager.m_pathUnits.m_buffer[pathId];
            if (positionIndex >= pathUnit.m_positionCount)
                return 0;

            PathUnit.Position position;

            bool found =
                pathUnit.GetPosition(positionIndex, out position);

            if (!found)
                return 0;

            return position.m_segment;
        }

        private static VehicleType GetVehicleType(
            VehicleInfo info)
        {
            if (info == null)
                return VehicleType.Unknown;

            if (info.m_class == null)
                return VehicleType.Unknown;

            return GetVehicleType(info.m_class.m_service);
        }

        internal static VehicleType GetVehicleType(
            ItemClass.Service service)
        {
            switch (service)
            {
                case ItemClass.Service.PublicTransport:
                    return VehicleType.PublicTransport;

                case ItemClass.Service.FireDepartment:
                case ItemClass.Service.PoliceDepartment:
                case ItemClass.Service.HealthCare:
                    return VehicleType.Emergency;

                case ItemClass.Service.Industrial:

                case ItemClass.Service.PlayerIndustry:
                    return VehicleType.Cargo;

                case ItemClass.Service.Residential:
                    return VehicleType.CitizenCar;

                default:
                    return VehicleType.Service;
            }
        }

        private static bool CalculateStuck(
            ushort vehicleId,
            ref Vehicle vehicle,
            float speed)
        {
            TrackingState state;
            if (!_tracking.TryGetValue(vehicleId, out state) ||
                !state.Matches(ref vehicle))
            {
                state = new TrackingState(ref vehicle);
                _tracking[vehicleId] = state;
                return false;
            }

            if (speed < 0.2f)
            {
                if (state.StoppedSamples < 31)
                    state.StoppedSamples++;
            }
            else
            {
                state.StoppedSamples = 0;
            }

            _tracking[vehicleId] = state;

            return state.StoppedSamples > 30;
        }

        private static void PruneStaleTrackingData()
        {
            _staleVehicleIds.Clear();
            foreach (KeyValuePair<ushort, TrackingState> entry in _tracking)
            {
                if (!_seenVehicleIds.Contains(entry.Key))
                    _staleVehicleIds.Add(entry.Key);
            }

            for (int i = 0; i < _staleVehicleIds.Count; i++)
                _tracking.Remove(_staleVehicleIds[i]);
        }

        private static void ClearTrackingData()
        {
            _tracking.Clear();
            _seenVehicleIds.Clear();
            _staleVehicleIds.Clear();
        }

        public static void Refresh()
        {
            _cacheValid = false;
            ScanVehicles(true);
        }

        public static void ClearCache()
        {
            _vehicles.Clear();
            ClearTrackingData();

            _vehicleCount = 0;
            _scannedSlotCount = 0;
            _availableSlotCount = 0;
            _readFailureCount = 0;

            _cacheValid = false;
        }

        public static int CountMovingVehicles()
        {
            if (!_cacheValid)
                ScanVehicles();

            int count = 0;

            foreach (VehicleData vehicle in _vehicles)
            {
                if (!vehicle.IsStuck)
                    count++;
            }

            return count;
        }


        /// <summary>
        /// Остановка анализатора транспорта.
        /// Вызывается при выгрузке мода.
        /// </summary>
        public static void Shutdown()
        {
            ClearCache();

            Logger.Info(
                "VehicleAnalyzer shutdown.");
        }

        private struct TrackingState
        {
            private readonly ushort _infoIndex;
            private readonly ushort _sourceBuilding;
            private readonly ushort _targetBuilding;
            private readonly ushort _transportLine;
            private readonly uint _pathId;

            public int StoppedSamples;

            public TrackingState(ref Vehicle vehicle)
            {
                _infoIndex = vehicle.m_infoIndex;
                _sourceBuilding = vehicle.m_sourceBuilding;
                _targetBuilding = vehicle.m_targetBuilding;
                _transportLine = vehicle.m_transportLine;
                _pathId = vehicle.m_path;
                StoppedSamples = 0;
            }

            public bool Matches(ref Vehicle vehicle)
            {
                return _infoIndex == vehicle.m_infoIndex &&
                       _sourceBuilding == vehicle.m_sourceBuilding &&
                       _targetBuilding == vehicle.m_targetBuilding &&
                       _transportLine == vehicle.m_transportLine &&
                       _pathId == vehicle.m_path;
            }
        }
    }
}
