using System;
using System.Reflection;
using TrafficOptimizer.Core;

namespace TrafficOptimizer.Patches
{
    public static class NetworkChangePatch
    {
        private static int _revision;

        public static int Revision
        {
            get { return _revision; }
        }

        public static bool ApplyPatch(object harmony)
        {
            if (object.ReferenceEquals(harmony, null))
                return false;

            Type harmonyMethodType = harmony.GetType().Assembly.GetType("Harmony.HarmonyMethod", false);
            if (object.ReferenceEquals(harmonyMethodType, null))
            {
                Logger.Warning("Compatible Harmony patch API was not found.");
                return false;
            }

            MethodInfo patch = harmony.GetType().GetMethod(
                "Patch",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new Type[]
                {
                    typeof(MethodBase),
                    harmonyMethodType,
                    harmonyMethodType,
                    harmonyMethodType
                },
                null);
            if (object.ReferenceEquals(patch, null))
            {
                Logger.Warning("Compatible Harmony patch API was not found.");
                return false;
            }

            MethodInfo createPostfix = typeof(NetworkChangePatch).GetMethod(
                "AfterCreateSegment", BindingFlags.Public | BindingFlags.Static);
            MethodInfo releasePostfix = typeof(NetworkChangePatch).GetMethod(
                "AfterReleaseSegment", BindingFlags.Public | BindingFlags.Static);

            MethodInfo[] methods = typeof(NetManager).GetMethods(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            int patchedCreate = 0;
            int patchedRelease = 0;
            bool failed = false;
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                try
                {
                    if (method.Name == "CreateSegment" &&
                        object.ReferenceEquals(method.ReturnType, typeof(bool)) &&
                        IsSupportedCreateSignature(method.GetParameters()))
                    {
                        InvokePatch(harmony, patch, harmonyMethodType, method, createPostfix);
                        patchedCreate++;
                    }
                    else if (method.Name == "ReleaseSegment" &&
                             object.ReferenceEquals(method.ReturnType, typeof(void)) &&
                             IsSupportedReleaseSignature(method.GetParameters()))
                    {
                        InvokePatch(harmony, patch, harmonyMethodType, method, releasePostfix);
                        patchedRelease++;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Exception("Network change patch failed for " + method.Name + ".", ex);
                    failed = true;
                }
            }

            Logger.Info("Network change patches applied. Create=" + patchedCreate + ", release=" + patchedRelease);
            return !failed && patchedCreate > 0 && patchedRelease > 0;
        }

        private static bool IsSupportedCreateSignature(ParameterInfo[] parameters)
        {
            if (parameters.Length != 10 && parameters.Length != 11)
                return false;

            if (!parameters[0].ParameterType.IsByRef ||
                !object.ReferenceEquals(parameters[0].ParameterType.GetElementType(), typeof(ushort)) ||
                !parameters[1].ParameterType.IsByRef ||
                parameters[1].ParameterType.GetElementType().FullName != "ColossalFramework.Math.Randomizer" ||
                parameters[2].ParameterType.FullName != "NetInfo")
                return false;

            if (parameters.Length == 10)
            {
                return object.ReferenceEquals(parameters[3].ParameterType, typeof(ushort)) &&
                       object.ReferenceEquals(parameters[4].ParameterType, typeof(ushort)) &&
                       object.ReferenceEquals(parameters[5].ParameterType, typeof(UnityEngine.Vector3)) &&
                       object.ReferenceEquals(parameters[6].ParameterType, typeof(UnityEngine.Vector3)) &&
                       object.ReferenceEquals(parameters[7].ParameterType, typeof(uint)) &&
                       object.ReferenceEquals(parameters[8].ParameterType, typeof(uint)) &&
                       object.ReferenceEquals(parameters[9].ParameterType, typeof(bool));
            }

            return parameters[3].ParameterType.FullName == "TreeInfo" &&
                   object.ReferenceEquals(parameters[4].ParameterType, typeof(ushort)) &&
                   object.ReferenceEquals(parameters[5].ParameterType, typeof(ushort)) &&
                   object.ReferenceEquals(parameters[6].ParameterType, typeof(UnityEngine.Vector3)) &&
                   object.ReferenceEquals(parameters[7].ParameterType, typeof(UnityEngine.Vector3)) &&
                   object.ReferenceEquals(parameters[8].ParameterType, typeof(uint)) &&
                   object.ReferenceEquals(parameters[9].ParameterType, typeof(uint)) &&
                   object.ReferenceEquals(parameters[10].ParameterType, typeof(bool));
        }

        private static bool IsSupportedReleaseSignature(ParameterInfo[] parameters)
        {
            return parameters.Length == 2 &&
                   object.ReferenceEquals(parameters[0].ParameterType, typeof(ushort)) &&
                   object.ReferenceEquals(parameters[1].ParameterType, typeof(bool));
        }

        private static void InvokePatch(
            object harmony,
            MethodInfo patch,
            Type harmonyMethodType,
            MethodInfo original,
            MethodInfo postfix)
        {
            object harmonyPostfix = Activator.CreateInstance(
                harmonyMethodType,
                new object[] { postfix });

            ParameterInfo[] parameters = patch.GetParameters();
            if (parameters.Length != 4)
                throw new MissingMethodException("Unsupported Harmony Patch signature.");

            patch.Invoke(harmony, new object[] { original, null, harmonyPostfix, null });
            if (!IsPostfixInstalled(harmony, original))
                throw new InvalidOperationException(
                    "Harmony did not register the TrafficOptimizer postfix.");
        }

        private static bool IsPostfixInstalled(object harmony, MethodBase original)
        {
            MethodInfo getPatchInfo = harmony.GetType().GetMethod(
                "GetPatchInfo",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new Type[] { typeof(MethodBase) },
                null);
            if (object.ReferenceEquals(getPatchInfo, null))
                throw new MissingMethodException("Harmony GetPatchInfo(MethodBase) was not found.");

            object patchInfo = getPatchInfo.Invoke(harmony, new object[] { original });
            if (object.ReferenceEquals(patchInfo, null))
                return false;

            PropertyInfo ownersProperty = patchInfo.GetType().GetProperty(
                "Owners",
                BindingFlags.Public | BindingFlags.Instance);
            if (object.ReferenceEquals(ownersProperty, null))
                throw new MissingMemberException("Harmony patch information has no Owners property.");

            System.Collections.IEnumerable owners =
                ownersProperty.GetValue(patchInfo, null) as System.Collections.IEnumerable;
            if (object.ReferenceEquals(owners, null))
                throw new InvalidOperationException("Harmony returned no patch owner collection.");

            foreach (object owner in owners)
            {
                if (string.Equals(
                        owner as string,
                        VersionInfo.HarmonyId,
                        StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        public static void AfterCreateSegment(bool __result)
        {
            if (__result && GameState.CityLoaded)
                unchecked { _revision++; }
        }

        public static void AfterReleaseSegment()
        {
            if (GameState.CityLoaded)
                unchecked { _revision++; }
        }
    }
}