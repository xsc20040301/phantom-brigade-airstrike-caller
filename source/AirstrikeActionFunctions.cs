using System;
using System.Collections.Generic;
using System.Reflection;
using Content.Code.Utility;
using HarmonyLib;
using PhantomBrigade;
using PhantomBrigade.Data;
using PhantomBrigade.Functions;
using UnityEngine;

namespace AirstrikeCaller
{
    [Serializable]
    [TypeHintedPrefix("AirstrikeCaller")]
    public sealed class CombatValidateAirstrikeOutdoor : ICombatActionValidationFunction
    {
        public bool IsValid(CombatEntity unitCombat)
        {
            return unitCombat != null
                && AirstrikeRuntime.IsProjectionIsolationAvailable
                && AirstrikeRuntime.IsDamageSourceBridgeAvailable
                && AirstrikeTargetingSession.IsBindingAvailable
                && AirstrikeStrikeRegistry.IsCapacityPatchAvailable
                && AirstrikeStrikeRegistry.HasCapacity
                && AirstrikeRuntime.IsOutdoorArea();
        }
    }

    [Serializable]
    [TypeHintedPrefix("AirstrikeCaller")]
    public sealed class CombatActionCreateDirectionalStrike : ICombatActionExecutionFunction
    {
        public string blueprintKey = string.Empty;
        public string strikePartKey = string.Empty;
        public float centerOffset = AirstrikeRuntime.DefaultCenterOffset;
        public float retargetRadius;

        public void Run(CombatEntity unitCombat, ActionEntity action)
        {
            if (!AirstrikeRuntime.IsAirstrikeAction(action) || !action.hasId)
            {
                return;
            }

            int actionId = action.id.id;
            if (unitCombat == null || !action.hasStartTime)
            {
                RejectAction(action, "the owner or action start time is unavailable");
                return;
            }

            Vector3 fallbackDirection = AirstrikeRuntime.GetExecutionFallbackDirection(
                unitCombat,
                action.startTime.f);
            Vector3 direction;
            if (action.hasTargetedDirection)
            {
                direction = AirstrikeRuntime.NormalizeHorizontalDirection(
                    action.targetedDirection.v,
                    fallbackDirection);
                action.RemoveTargetedDirection();
            }
            else if (!AirstrikeDirectionRegistry.TryGet(actionId, out direction))
            {
                direction = fallbackDirection;
            }

            direction = AirstrikeRuntime.NormalizeHorizontalDirection(
                direction,
                fallbackDirection);
            AirstrikeDirectionRegistry.Set(actionId, direction);

            Vector3 center;
            if (!AirstrikeRuntime.TryGetTargetCenter(
                action,
                action.startTime.f,
                out center))
            {
                RejectAction(action, "the selected unit and fallback target point are unavailable");
                return;
            }

            bool usesAircraft;
            if (!AirstrikeRuntime.IsSupportedStrikeBinding(
                    action,
                    blueprintKey,
                    strikePartKey,
                    out usesAircraft))
            {
                Debug.LogError(
                    "[Airstrike Caller] Refusing an unsupported action/strike/weapon "
                    + "binding: action="
                    + (action.dataLinkAction.data == null
                        ? "<null>"
                        : action.dataLinkAction.data.key)
                    + ", strike=" + (blueprintKey ?? "<null>")
                    + ", weapon=" + (strikePartKey ?? "<null>"));
                RejectAction(action, "the strike binding is invalid");
                return;
            }

            if (!AirstrikeRuntime.IsTargetPositionAllowed(center))
            {
                Debug.LogWarning(
                    "[Airstrike Caller] Refusing to register an airstrike without "
                    + "an outdoor, open-sky target.");
                RejectAction(action, "the target is not outdoors with open sky");
                return;
            }

            if (DataMultiLinker<DataContainerCombatStrike>.GetEntry(
                blueprintKey,
                printWarning: false) == null)
            {
                Debug.LogError(
                    "[Airstrike Caller] Strike blueprint is missing: " + blueprintKey);
                RejectAction(action, "the strike blueprint is missing");
                return;
            }

            if (!AirstrikeStrikeRegistry.IsBindingAvailable
                || !AirstrikeStrikeRegistry.IsCapacityPatchAvailable
                || CombatStrikeHelper.ins == null)
            {
                Debug.LogError(
                    "[Airstrike Caller] Strike helper or verified registry binding is unavailable; "
                    + "the strike was not created.");
                RejectAction(action, "the strike helper is unavailable");
                return;
            }

            if (AirstrikeStrikeRegistry.Contains(actionId))
            {
                action.isStrikeAttached = true;
                return;
            }

            if (!AirstrikeStrikeRegistry.HasCapacity)
            {
                RejectAction(action, "the global combat strike pool is full");
                return;
            }

            Vector3 origin = AirstrikeRuntime.GetCenteredStrikeOrigin(
                center,
                direction,
                centerOffset);

            CombatStrikeHelper.AddStrikeFromAction(
                blueprintKey,
                actionId,
                action.startTime.f,
                origin,
                direction);

            if (AirstrikeStrikeRegistry.Contains(actionId))
            {
                string scalingFailure;
                if (!AirstrikeStrikeContextRegistry.BindScaledWeapon(
                        actionId,
                        unitCombat,
                        strikePartKey,
                        retargetRadius,
                        out scalingFailure))
                {
                    AirstrikeStrikeContextRegistry.Release(actionId);
                    AirstrikeStrikeRegistry.RemoveAndReturnVisual(actionId);
                    RejectAction(
                        action,
                        "level-scaled damage binding failed: " + scalingFailure);
                    return;
                }

                if (usesAircraft)
                {
                    CombatStrikeHelper.StrikeJob strikeJob;
                    if (!AirstrikeStrikeRegistry.TryGetJob(actionId, out strikeJob)
                        || !AirstrikeFriendlyAircraftLivery.ApplyFriendly(strikeJob))
                    {
                        AirstrikeStrikeContextRegistry.Release(actionId);
                        AirstrikeStrikeRegistry.RemoveAndReturnVisual(actionId);
                        RejectAction(
                            action,
                            "the friendly aircraft livery could not be applied");
                        return;
                    }
                }

                action.isStrikeAttached = true;
            }
            else
            {
                Debug.LogWarning(
                    "[Airstrike Caller] Phantom Brigade rejected the strike job; "
                    + "the action will be cancelled without consuming its charge.");
                RejectAction(action, "Phantom Brigade rejected the strike job");
            }
        }

        private static void RejectAction(ActionEntity action, string reason)
        {
            if (action == null)
            {
                return;
            }

            if (action.hasId)
            {
                AirstrikeDirectionRegistry.Remove(action.id.id);
                AirstrikeStrikeContextRegistry.Release(action.id.id);
            }

            Debug.LogWarning("[Airstrike Caller] Cancelling airstrike action: " + reason + ".");
            if (!action.isDisposed && !action.isDestroyed)
            {
                action.isDisposed = true;
            }
        }
    }

    [Serializable]
    [TypeHintedPrefix("AirstrikeCaller")]
    public sealed class CombatActionRemoveDirectionalStrike : ICombatActionExecutionFunction
    {
        public void Run(CombatEntity unitCombat, ActionEntity action)
        {
            if (!AirstrikeRuntime.IsAirstrikeAction(action)
                || !action.hasId)
            {
                return;
            }

            int actionId = action.id.id;
            AirstrikeDirectionRegistry.Remove(actionId);
            AirstrikeStrikeContextRegistry.Release(actionId);
            if (AirstrikeStrikeRegistry.IsBindingAvailable
                && AirstrikeStrikeRegistry.Contains(actionId))
            {
                AirstrikeStrikeRegistry.RemoveAndReturnVisual(actionId);
            }

            action.isStrikeAttached = false;
        }
    }

    internal static class AirstrikeStrikeRegistry
    {
        internal const int MaxConcurrentStrikeJobs = 20;
        internal const int MaxVisualsPerPrefab = 20;

        private static readonly FieldInfo JobsByActionIdField = AccessTools.Field(
            typeof(CombatStrikeHelper),
            "jobsByActionID");

        private static readonly FieldInfo JobsField = AccessTools.Field(
            typeof(CombatStrikeHelper),
            "jobs");

        private static readonly FieldInfo VisualPoolsField = AccessTools.Field(
            typeof(CombatStrikeHelper),
            "visualPools");

        private static readonly MethodInfo ReturnVisualMethod = AccessTools.Method(
            typeof(CombatStrikeHelper),
            "ReturnVisual",
            new[] { typeof(CombatStrikeHelper.StrikeJobVisualInstance) });

        private static bool jobCapacityPatchAvailable;
        private static bool visualCapacityPatchAvailable;

        internal static bool IsBindingAvailable
        {
            get
            {
                return JobsByActionIdField != null
                    && JobsField != null
                    && VisualPoolsField != null
                    && ReturnVisualMethod != null;
            }
        }

        internal static bool IsJobCapacityMaskAvailable
        {
            get { return JobsField != null; }
        }

        internal static bool IsVisualCapacityMaskAvailable
        {
            get { return VisualPoolsField != null; }
        }

        internal static bool IsCapacityPatchAvailable
        {
            get
            {
                return jobCapacityPatchAvailable
                    && visualCapacityPatchAvailable;
            }
        }

        internal static bool HasCapacity
        {
            get
            {
                CombatStrikeHelper helper = CombatStrikeHelper.ins;
                if (helper == null || JobsField == null)
                {
                    return false;
                }

                List<CombatStrikeHelper.StrikeJob> jobs =
                    JobsField.GetValue(helper)
                        as List<CombatStrikeHelper.StrikeJob>;
                return jobs != null && jobs.Count < MaxConcurrentStrikeJobs;
            }
        }

        internal static void SetJobCapacityPatchAvailable(bool value)
        {
            jobCapacityPatchAvailable = value;
        }

        internal static void SetVisualCapacityPatchAvailable(bool value)
        {
            visualCapacityPatchAvailable = value;
        }

        internal static bool Contains(int actionId)
        {
            CombatStrikeHelper helper = CombatStrikeHelper.ins;
            if (helper == null || JobsByActionIdField == null)
            {
                return false;
            }

            Dictionary<int, CombatStrikeHelper.StrikeJob> jobs =
                JobsByActionIdField.GetValue(helper)
                    as Dictionary<int, CombatStrikeHelper.StrikeJob>;
            return jobs != null && jobs.ContainsKey(actionId);
        }

        internal static bool TryGetJob(
            int actionId,
            out CombatStrikeHelper.StrikeJob job)
        {
            job = null;
            CombatStrikeHelper helper = CombatStrikeHelper.ins;
            if (helper == null || JobsByActionIdField == null)
            {
                return false;
            }

            Dictionary<int, CombatStrikeHelper.StrikeJob> jobs =
                JobsByActionIdField.GetValue(helper)
                    as Dictionary<int, CombatStrikeHelper.StrikeJob>;
            return jobs != null && jobs.TryGetValue(actionId, out job);
        }

        internal static bool RemoveAndReturnVisual(int actionId)
        {
            CombatStrikeHelper helper = CombatStrikeHelper.ins;
            CombatStrikeHelper.StrikeJob job;
            if (helper == null
                || ReturnVisualMethod == null
                || !TryGetJob(actionId, out job)
                || job == null)
            {
                return false;
            }

            bool visualReturned = true;
            if (job.visualUsed && job.visualInstance != null)
            {
                AirstrikeFriendlyAircraftLivery.Reset(job);
                if (job.visualInstance.visualHolder != null)
                {
                    job.visualInstance.visualHolder.SetActive(false);
                }
                if (job.visualInstance.visualLinker != null)
                {
                    job.visualInstance.visualLinker.Stop();
                }

                try
                {
                    ReturnVisualMethod.Invoke(
                        helper,
                        new object[] { job.visualInstance });
                    job.visualUsed = false;
                    job.visualInstance = null;
                }
                catch (Exception exception)
                {
                    visualReturned = false;
                    Debug.LogError(
                        "[Airstrike Caller] Failed to return the pooled visual for strike "
                        + actionId + ": " + exception);
                }
            }

            CombatStrikeHelper.RemoveStrikeFromAction(actionId);
            return visualReturned;
        }

        internal static int Count
        {
            get
            {
                List<CombatStrikeHelper.StrikeJob> jobs = GetJobs();
                return jobs == null ? -1 : jobs.Count;
            }
        }

        internal static bool TryGetJobAt(
            int index,
            out CombatStrikeHelper.StrikeJob job)
        {
            job = null;
            List<CombatStrikeHelper.StrikeJob> jobs = GetJobs();
            if (jobs == null || index < 0 || index >= jobs.Count)
            {
                return false;
            }

            job = jobs[index];
            return job != null;
        }

        internal static List<CombatStrikeHelper.StrikeJob> GetJobsForCapacityMask()
        {
            return GetJobs();
        }

        internal static bool TryGetVisualPoolForCapacityMask(
            string blueprintKey,
            out CombatStrikeHelper.StrikeJobVisualPool pool)
        {
            pool = null;
            CombatStrikeHelper helper = CombatStrikeHelper.ins;
            if (helper == null
                || VisualPoolsField == null
                || string.IsNullOrEmpty(blueprintKey))
            {
                return false;
            }

            DataContainerCombatStrike blueprint =
                DataMultiLinker<DataContainerCombatStrike>.GetEntry(
                    blueprintKey,
                    printWarning: false);
            AssetLinkerCombatStrike prefab = blueprint == null
                || blueprint.visual == null
                || blueprint.visual.linker == null
                ? null
                : blueprint.visual.linker.resource;
            if (prefab == null)
            {
                return false;
            }

            Dictionary<int, CombatStrikeHelper.StrikeJobVisualPool> pools =
                VisualPoolsField.GetValue(helper)
                    as Dictionary<int, CombatStrikeHelper.StrikeJobVisualPool>;
            return pools != null
                && pools.TryGetValue(prefab.GetInstanceID(), out pool);
        }

        private static List<CombatStrikeHelper.StrikeJob> GetJobs()
        {
            CombatStrikeHelper helper = CombatStrikeHelper.ins;
            return helper == null || JobsField == null
                ? null
                : JobsField.GetValue(helper)
                    as List<CombatStrikeHelper.StrikeJob>;
        }
    }
}
