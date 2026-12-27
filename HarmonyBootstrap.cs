using System;
using System.Reflection;
using TrafficOptimizer.Patches;

namespace TrafficOptimizer.Core
{
    /// <summary>
    /// Отвечает за загрузку и выгрузку Harmony 1.x, совместимого с Harmony 2 hotpatch.
    /// Патчи применяются вручную — БЕЗ PatchAll и без поиска внутренних traffic API.
    /// 
    /// ВАЖНО: Никаких сравнений MethodInfo через оператор ==.
    /// Используем только object.ReferenceEquals().
    /// operator== на MethodInfo вызывает MissingMethodException: op_Equality
    /// на старом Mono (.NET 3.5) в Cities: Skylines.
    /// </summary>
    public static class HarmonyBootstrap
    {
        private static object _harmony;
        private static bool _patchesApplied;

        /// <summary>
        /// Инициализация Harmony.
        /// </summary>
        public static void Initialize()
        {
            if (GameState.HarmonyInitialized && _patchesApplied)
                return;

            if (!object.ReferenceEquals(_harmony, null))
            {
                UnpatchOwnedPatches();
                if (!object.ReferenceEquals(_harmony, null))
                {
                    Logger.Warning("Previous TrafficOptimizer Harmony patches could not be removed; skipping reinitialization.");
                    return;
                }
            }

            try
            {
                Logger.Info("Initializing Harmony...");

                Type harmonyType = FindType("Harmony.HarmonyInstance");
                if (object.ReferenceEquals(harmonyType, null))
                {
                    Logger.Warning("Harmony was not found. Traffic patches are disabled.");
                    return;
                }

                MethodInfo create = harmonyType.GetMethod(
                    "Create",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new Type[] { typeof(string) },
                    null);
                if (object.ReferenceEquals(create, null))
                {
                    Logger.Warning("Compatible Harmony API was not found. Traffic patches are disabled.");
                    return;
                }

                _harmony = create.Invoke(null, new object[] { VersionInfo.HarmonyId });

                if (!NetworkChangePatch.ApplyPatch(_harmony))
                {
                    Logger.Warning("Network change patches were not installed completely; removing TrafficOptimizer patches.");
                    UnpatchOwnedPatches();
                    return;
                }

                _patchesApplied = true;
                GameState.HarmonyInitialized = true;

                Logger.Info("Harmony initialized successfully.");
            }
            catch (Exception ex)
            {
                Logger.Exception(ex);
                GameState.HarmonyInitialized = false;
                UnpatchOwnedPatches();
            }
        }

        /// <summary>
        /// Снимает все патчи нашего мода.
        /// </summary>
        public static void Shutdown()
        {
            if (object.ReferenceEquals(_harmony, null))
                return;

            try
            {
                Logger.Info("Removing Harmony patches...");

                UnpatchOwnedPatches();

                GameState.HarmonyInitialized = false;

                Logger.Info("Harmony shutdown completed.");
            }
            catch (Exception ex)
            {
                Logger.Exception(ex);
            }
        }

        private static void UnpatchOwnedPatches()
        {
            if (object.ReferenceEquals(_harmony, null))
            {
                GameState.HarmonyInitialized = false;
                _patchesApplied = false;
                return;
            }

            try
            {
                MethodInfo unpatchAll = _harmony.GetType().GetMethod(
                    "UnpatchAll",
                    BindingFlags.Public | BindingFlags.Instance,
                    null,
                    new Type[] { typeof(string) },
                    null);
                if (object.ReferenceEquals(unpatchAll, null))
                {
                    Logger.Warning("Harmony UnpatchAll(string) was not found; owned patches could not be removed.");
                    return;
                }

                unpatchAll.Invoke(_harmony, new object[] { VersionInfo.HarmonyId });
                _patchesApplied = false;
                GameState.HarmonyInitialized = false;
                _harmony = null;
            }
            catch (Exception ex)
            {
                Logger.Exception(ex);
            }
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
    }
}
