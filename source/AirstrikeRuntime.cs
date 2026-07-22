using System;
using System.Collections.Generic;
using PhantomBrigade;
using PhantomBrigade.Data;
using PhantomBrigade.Input.Components;
using UnityEngine;

namespace AirstrikeCaller
{
    internal static class AirstrikeRuntime
    {
        internal const string ActionKey = "ac_ability_back_airstrike";
        internal const string StrikeKey = "ac_aircraft_cannon_01";
        internal const string StrikePartKey = "ac_wpn_vhc_airstrike_cannon_01";
        internal const string ActionKeyMissileLine =
            "ac_ability_back_airstrike_ml_01";
        internal const string StrikeKeyMissileLine = "ac_aircraft_ml_01";
        internal const string ActionKeyMissileWide =
            "ac_ability_back_airstrike_ml_02";
        internal const string StrikeKeyMissileWide = "ac_aircraft_ml_02";
        internal const string ActionKeyMissileHigh =
            "ac_ability_back_airstrike_ml_hg_01";
        internal const string StrikeKeyMissileHigh = "ac_aircraft_ml_hg_01";
        internal const string ActionKeyFieldCannonWide =
            "ac_ability_back_airstrike_standalone_cannon_01";
        internal const string StrikeKeyFieldCannonWide =
            "ac_standalone_cannon_01";
        internal const string ActionKeyFieldCannonTight =
            "ac_ability_back_airstrike_standalone_cannon_02";
        internal const string StrikeKeyFieldCannonTight =
            "ac_standalone_cannon_02";
        internal const string StrikePartKeyMissile =
            "ac_wpn_vhc_airstrike_ml_01";
        internal const string BackSocket = "back";
        internal const string DirectionHintKey = "ac_airstrike_direction";
        internal const string FriendlyAircraftVisualPath =
            "Content/CombatStrikes/Visuals/aircraft_military_hg_01";
        internal const string FriendlyAircraftMaterialName =
            "military_aircraft_background_hg";
        internal const string UndergroundTag = "context_underground";

        internal const float DefaultCenterOffset = 16.5f;
        internal const float MaximumCenterOffset = 100f;
        internal const float SkyCastStartHeight = 0.75f;
        internal const float SkyCastRadius = 0.35f;
        internal const float SkyCastDistance = 120f;
        internal const float MinimumDirectionDistance = 1f;

        private const float DirectionSqrMagnitudeMinimum = 0.0001f;

        private sealed class StrikeDefinition
        {
            internal readonly string actionKey;
            internal readonly string strikeKey;
            internal readonly string strikePartKey;
            internal readonly bool usesAircraft;

            internal StrikeDefinition(
                string action,
                string strike,
                string part,
                bool aircraft)
            {
                actionKey = action;
                strikeKey = strike;
                strikePartKey = part;
                usesAircraft = aircraft;
            }
        }

        private static readonly Dictionary<string, StrikeDefinition>
            StrikeDefinitionsByAction = BuildStrikeDefinitions();

        internal static bool IsProjectionIsolationAvailable { get; private set; }
        internal static bool IsDamageSourceBridgeAvailable { get; private set; }

        internal static void SetProjectionIsolationAvailable(bool available)
        {
            IsProjectionIsolationAvailable = available;
        }

        internal static void SetDamageSourceBridgeAvailable(bool available)
        {
            IsDamageSourceBridgeAvailable = available;
        }

        internal static bool IsAirstrikeAction(ActionEntity action)
        {
            return action != null
                && action.hasDataLinkAction
                && action.dataLinkAction.data != null
                && IsAirstrikeActionKey(action.dataLinkAction.data.key);
        }

        internal static bool IsAirstrikeActionKey(string actionKey)
        {
            return !string.IsNullOrEmpty(actionKey)
                && StrikeDefinitionsByAction.ContainsKey(actionKey);
        }

        internal static bool IsAirstrikeActionSelected()
        {
            InputContext input = Contexts.sharedInstance.input;
            return input != null
                && input.hasSelectedAction
                && IsAirstrikeActionKey(input.selectedAction.lookupKey);
        }

        internal static bool IsSupportedStrikeBinding(
            ActionEntity action,
            string strikeKey,
            string strikePartKey,
            out bool usesAircraft)
        {
            usesAircraft = false;
            if (action == null
                || !action.hasDataLinkAction
                || action.dataLinkAction.data == null)
            {
                return false;
            }

            StrikeDefinition definition;
            if (!StrikeDefinitionsByAction.TryGetValue(
                    action.dataLinkAction.data.key,
                    out definition)
                || definition == null
                || !string.Equals(
                    definition.strikeKey,
                    strikeKey,
                    StringComparison.Ordinal)
                || !string.Equals(
                    definition.strikePartKey,
                    strikePartKey,
                    StringComparison.Ordinal))
            {
                return false;
            }

            usesAircraft = definition.usesAircraft;
            return true;
        }

        internal static bool IsTargetingModeActive()
        {
            InputContext input = Contexts.sharedInstance.input;
            if (input == null || !input.hasCombatUIMode)
            {
                return false;
            }

            CombatUIModes mode = input.combatUIMode.e;
            return mode == CombatUIModes.Targeting_Locations
                || mode == CombatUIModes.Targeting_Units;
        }

        internal static bool IsOutdoorArea()
        {
            return IsAreaOutdoor(ScenarioUtility.GetCurrentArea());
        }

        internal static bool IsAreaOutdoor(DataContainerCombatArea area)
        {
            if (area == null || area.coreProc == null)
            {
                return false;
            }

            if (area.tagsProc != null && area.tagsProc.Contains(UndergroundTag))
            {
                return false;
            }

            return area.coreProc.projectileCeiling == null;
        }

        internal static bool HasOpenSky(Vector3 targetPosition)
        {
            RaycastHit hit;
            Vector3 origin = targetPosition + Vector3.up * SkyCastStartHeight;
            return !Physics.SphereCast(
                origin,
                SkyCastRadius,
                Vector3.up,
                out hit,
                SkyCastDistance,
                LayerMasks.environmentMask,
                QueryTriggerInteraction.Ignore);
        }

        internal static bool IsTargetPositionAllowed(Vector3 targetPosition)
        {
            return IsOutdoorArea() && HasOpenSky(targetPosition);
        }

        internal static Vector3 NormalizeHorizontalDirection(
            Vector3 candidate,
            Vector3 fallback)
        {
            Vector3 flattened = new Vector3(candidate.x, 0f, candidate.z);
            if (flattened.sqrMagnitude >= DirectionSqrMagnitudeMinimum)
            {
                return flattened.normalized;
            }

            flattened = new Vector3(fallback.x, 0f, fallback.z);
            if (flattened.sqrMagnitude >= DirectionSqrMagnitudeMinimum)
            {
                return flattened.normalized;
            }

            return Vector3.forward;
        }

        internal static bool TryGetHorizontalDirection(
            Vector3 center,
            Vector3 directionPoint,
            out Vector3 direction)
        {
            Vector3 candidate = new Vector3(
                directionPoint.x - center.x,
                0f,
                directionPoint.z - center.z);
            float minimumDistanceSquared =
                MinimumDirectionDistance * MinimumDirectionDistance;
            if (!IsFinite(center)
                || !IsFinite(directionPoint)
                || candidate.sqrMagnitude < minimumDistanceSquared)
            {
                direction = Vector3.zero;
                return false;
            }

            direction = candidate.normalized;
            return true;
        }

        internal static bool TryGetTargetCenter(
            ActionEntity action,
            float actionStartTime,
            out Vector3 center)
        {
            center = Vector3.zero;
            if (action == null)
            {
                return false;
            }

            if (action.hasTargetedEntity)
            {
                CombatEntity target = IDUtility.GetCombatEntity(
                    action.targetedEntity.combatID);
                if (target != null
                    && !target.isDestroyed
                    && !target.isRetreated)
                {
                    Vector3 ignoredDirection;
                    PathUtility.GetProjectedTransformAtTime(
                        target,
                        actionStartTime,
                        out center,
                        out ignoredDirection);
                    return IsFinite(center);
                }
            }

            if (action.hasTargetedPoint)
            {
                center = action.targetedPoint.v;
                return IsFinite(center);
            }

            return false;
        }

        internal static bool TryGetTargetCenter(
            CombatEntity target,
            float actionStartTime,
            out Vector3 center)
        {
            center = Vector3.zero;
            if (target == null || target.isDestroyed || target.isRetreated)
            {
                return false;
            }

            Vector3 ignoredDirection;
            PathUtility.GetProjectedTransformAtTime(
                target,
                actionStartTime,
                out center,
                out ignoredDirection);
            return IsFinite(center);
        }

        internal static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x)
                && !float.IsInfinity(value.x)
                && !float.IsNaN(value.y)
                && !float.IsInfinity(value.y)
                && !float.IsNaN(value.z)
                && !float.IsInfinity(value.z);
        }

        internal static Vector3 GetExecutionFallbackDirection(
            CombatEntity unitCombat,
            float actionStartTime)
        {
            if (unitCombat == null)
            {
                return Vector3.forward;
            }

            Vector3 projectedPosition;
            Vector3 projectedDirection;
            PathUtility.GetProjectedTransformAtTime(
                unitCombat,
                actionStartTime,
                out projectedPosition,
                out projectedDirection);
            return NormalizeHorizontalDirection(projectedDirection, Vector3.forward);
        }

        internal static float SanitizeCenterOffset(float configuredOffset)
        {
            if (float.IsNaN(configuredOffset)
                || float.IsInfinity(configuredOffset)
                || configuredOffset < 0f)
            {
                return DefaultCenterOffset;
            }

            return Mathf.Min(configuredOffset, MaximumCenterOffset);
        }

        internal static Vector3 GetCenteredStrikeOrigin(
            Vector3 center,
            Vector3 normalizedDirection,
            float configuredOffset)
        {
            return center
                - normalizedDirection * SanitizeCenterOffset(configuredOffset);
        }

        private static Dictionary<string, StrikeDefinition>
            BuildStrikeDefinitions()
        {
            StrikeDefinition[] definitions =
            {
                new StrikeDefinition(
                    ActionKey,
                    StrikeKey,
                    StrikePartKey,
                    aircraft: true),
                new StrikeDefinition(
                    ActionKeyMissileLine,
                    StrikeKeyMissileLine,
                    StrikePartKeyMissile,
                    aircraft: true),
                new StrikeDefinition(
                    ActionKeyMissileWide,
                    StrikeKeyMissileWide,
                    StrikePartKeyMissile,
                    aircraft: true),
                new StrikeDefinition(
                    ActionKeyMissileHigh,
                    StrikeKeyMissileHigh,
                    StrikePartKeyMissile,
                    aircraft: true),
                new StrikeDefinition(
                    ActionKeyFieldCannonWide,
                    StrikeKeyFieldCannonWide,
                    StrikePartKey,
                    aircraft: false),
                new StrikeDefinition(
                    ActionKeyFieldCannonTight,
                    StrikeKeyFieldCannonTight,
                    StrikePartKey,
                    aircraft: false)
            };

            Dictionary<string, StrikeDefinition> result =
                new Dictionary<string, StrikeDefinition>(
                    definitions.Length,
                    StringComparer.Ordinal);
            for (int index = 0; index < definitions.Length; index++)
            {
                StrikeDefinition definition = definitions[index];
                result.Add(definition.actionKey, definition);
            }

            return result;
        }
    }

    internal static class AirstrikeDirectionRegistry
    {
        private static readonly Dictionary<int, Vector3> DirectionsByActionId =
            new Dictionary<int, Vector3>();

        internal static void Set(int actionId, Vector3 direction)
        {
            DirectionsByActionId[actionId] =
                AirstrikeRuntime.NormalizeHorizontalDirection(
                    direction,
                    Vector3.forward);
        }

        internal static bool TryGet(int actionId, out Vector3 direction)
        {
            return DirectionsByActionId.TryGetValue(actionId, out direction);
        }

        internal static void Remove(int actionId)
        {
            DirectionsByActionId.Remove(actionId);
        }

        internal static void Clear()
        {
            DirectionsByActionId.Clear();
        }

        internal static void WriteToCurrentSave()
        {
            DataContainerSave save = DataManagerSave.data;
            if (save == null || save.combatActions == null)
            {
                return;
            }

            foreach (KeyValuePair<int, Vector3> entry in DirectionsByActionId)
            {
                ActionEntity action = IDUtility.GetActionEntity(entry.Key);
                if (!AirstrikeRuntime.IsAirstrikeAction(action)
                    || !action.hasDataKeyAction)
                {
                    continue;
                }

                string saveKey = action.dataKeyAction.s + "_" + entry.Key;
                DataContainerSavedAction savedAction;
                if (!save.combatActions.TryGetValue(saveKey, out savedAction)
                    || savedAction == null
                    || !AirstrikeRuntime.IsAirstrikeActionKey(
                        savedAction.blueprint))
                {
                    continue;
                }

                savedAction.targetedDirectionUsed = true;
                savedAction.targetedDirection = entry.Value;
            }
        }
    }
}
