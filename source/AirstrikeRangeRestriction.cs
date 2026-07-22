using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PhantomBrigade;
using PhantomBrigade.Data;
using UnityEngine;

namespace AirstrikeCaller
{
    internal static class AirstrikeRangeRestrictionRuntime
    {
        internal const float MinimumCallRange = 0f;

        private static readonly HashSet<string> CallerSubsystemKeys =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "ac_back_support_airstrike_caller_01",
                "ac_back_support_airstrike_caller_ml_01",
                "ac_back_support_airstrike_caller_ml_02",
                "ac_back_support_airstrike_caller_ml_hg_01",
                "ac_back_support_airstrike_caller_standalone_cannon_01",
                "ac_back_support_airstrike_caller_standalone_cannon_02"
            };

        internal static bool IsCallerPart(EquipmentEntity part)
        {
            if (part == null || !part.hasPrimaryActivationSubsystem)
            {
                return false;
            }

            EquipmentEntity subsystem = IDUtility.GetEquipmentEntity(
                part.primaryActivationSubsystem.equipmentID);
            DataContainerSubsystem blueprint = subsystem != null
                    && subsystem.hasDataLinkSubsystem
                ? subsystem.dataLinkSubsystem.data
                : null;
            string key = blueprint != null
                ? blueprint.key
                : (subsystem != null && subsystem.hasDataKeySubsystem
                    ? subsystem.dataKeySubsystem.s
                    : null);
            return !string.IsNullOrEmpty(key)
                && CallerSubsystemKeys.Contains(key);
        }

        internal static Vector4 CorrectStrictRanges(Vector4 ranges)
        {
            // The caller passes the final bounds from the native part stat
            // cache. Convert them to a full-range band without reproducing,
            // capping, or otherwise second-guessing any original modifier.
            float minimum = float.IsNaN(ranges.x)
                    || float.IsInfinity(ranges.x)
                ? MinimumCallRange
                : Mathf.Max(MinimumCallRange, ranges.x);
            float maximum = float.IsNaN(ranges.w)
                    || float.IsInfinity(ranges.w)
                ? minimum
                : Mathf.Max(minimum, ranges.w);
            return new Vector4(minimum, minimum, maximum, maximum);
        }

        internal static bool IsPointSelectable(
            Vector3 source,
            Vector3 target,
            bool flatten,
            Vector4 ranges)
        {
            if (!AirstrikeRuntime.IsFinite(source)
                || !AirstrikeRuntime.IsFinite(target))
            {
                return false;
            }

            if (flatten)
            {
                source.y = 0f;
                target.y = 0f;
            }

            float distance = Vector3.Distance(source, target);
            return !float.IsNaN(distance)
                && !float.IsInfinity(distance)
                && distance >= ranges.y
                && distance <= ranges.z;
        }

        internal static Vector4 GetSelectableRanges(EquipmentEntity part)
        {
            float minimum = part == null
                ? MinimumCallRange
                : DataHelperStats.GetCachedStatForPart("wpn_range_min", part);
            float maximum = part == null
                ? minimum
                : DataHelperStats.GetCachedStatForPart("wpn_range_max", part);
            return CorrectStrictRanges(
                new Vector4(minimum, minimum, maximum, maximum));
        }
    }

    [HarmonyPatch]
    internal static class AirstrikeDerivedWeaponRangePatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(EquipmentUtility),
                "TryGetDerivedWeaponStats",
                new[]
                {
                    typeof(EquipmentEntity),
                    typeof(PersistentEntity),
                    typeof(Vector2).MakeByRefType(),
                    typeof(float).MakeByRefType(),
                    typeof(float).MakeByRefType(),
                    typeof(int).MakeByRefType(),
                    typeof(int).MakeByRefType(),
                    typeof(float).MakeByRefType(),
                    typeof(float).MakeByRefType(),
                    typeof(float).MakeByRefType(),
                    typeof(bool).MakeByRefType()
                });
        }

        private static void Postfix(
            EquipmentEntity part,
            ref Vector2 optimalRange)
        {
            if (!AirstrikeRangeRestrictionRuntime.IsCallerPart(part))
            {
                return;
            }

            Vector4 ranges =
                AirstrikeRangeRestrictionRuntime.GetSelectableRanges(part);
            optimalRange = new Vector2(ranges.y, ranges.z);
        }
    }
}
