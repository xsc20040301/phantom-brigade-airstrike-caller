using System;
using System.Reflection;
using PhantomBrigade;
using PhantomBrigade.Combat;
using PhantomBrigade.Combat.Systems;
using PhantomBrigade.Data;
using PhantomBrigade.Functions;
using PhantomBrigade.Input.Components;
using UnityEngine;

namespace AirstrikeCaller
{
    internal static class AirstrikeTargetingSession
    {
        private enum CenterTargetKind
        {
            None,
            Unit,
            Location
        }

        private static readonly MethodInfo FinalizePlacementMethod =
            typeof(InputCombatTargetingUtility).GetMethod(
                "FinalizePlacement",
                BindingFlags.Static | BindingFlags.NonPublic,
                null,
                new[] { typeof(ActionEntity) },
                null);

        private static readonly FieldInfo WorldUiInstanceField =
            typeof(WorldUICombat).GetField(
                "ins",
                BindingFlags.Static | BindingFlags.NonPublic);

        private static bool pending;
        private static bool directionalPreviewVisible;
        private static int ownerCombatId = -99;
        private static CenterTargetKind centerKind;
        private static int centerCombatId = -99;
        private static Vector3 centerPoint;
        private static CombatUIModes centerSelectionMode =
            CombatUIModes.Targeting_Units;
        private static float actionStartTime;

        internal static bool IsBindingAvailable
        {
            get { return FinalizePlacementMethod != null; }
        }

        internal static bool IsPending
        {
            get { return pending; }
        }

        internal static bool TrySelectUnit(CombatEntity targetCombat)
        {
            return pending
                ? TryFinalizeWithUnit(targetCombat)
                : TryBeginWithUnit(targetCombat);
        }

        internal static bool TrySelectLocation()
        {
            return pending
                ? TryFinalizeWithLocation()
                : TryBeginWithLocation();
        }

        internal static string ResolveTargetingHintKey(string originalKey)
        {
            return pending
                && AirstrikeRuntime.IsAirstrikeActionSelected()
                ? AirstrikeRuntime.DirectionHintKey
                : originalKey;
        }

        internal static bool CancelDirectionSelection()
        {
            if (!pending || !AirstrikeRuntime.IsAirstrikeActionSelected())
            {
                return false;
            }

            ReturnToCenterTargeting();
            AudioUtility.CreateAudioEvent("ui_unit_deselect");
            return true;
        }

        internal static void UpdatePreview()
        {
            if (!pending
                || !AirstrikeRuntime.IsAirstrikeActionSelected()
                || !AirstrikeRuntime.IsTargetingModeActive())
            {
                EndDirectionalPreview();
                return;
            }

            InputContext input = Contexts.sharedInstance.input;
            CombatContext combat = Contexts.sharedInstance.combat;
            Vector3 center;
            Vector3 endpoint;
            Vector3 direction;
            if (input == null
                || combat == null
                || !input.hasCombatUIMode
                || !TryResolveCenter(out center)
                || !TryResolvePreviewEndpoint(input, combat, out endpoint)
                || !AirstrikeRuntime.TryGetHorizontalDirection(
                    center,
                    endpoint,
                    out direction))
            {
                EndDirectionalPreview();
                return;
            }

            ShowDirectionalPreview(center, direction);
        }

        internal static void ResetForModLoad()
        {
            ClearState();
            directionalPreviewVisible = false;
        }

        internal static void EndDirectionalPreview()
        {
            if (!directionalPreviewVisible)
            {
                return;
            }

            directionalPreviewVisible = false;
            WorldUICombat worldUi;
            if (!TryGetDirectionalWorldUi(out worldUi))
            {
                return;
            }

            WorldUICombat.OnTargetingDirectionalEnd();
        }

        internal static void Clear()
        {
            ClearState();
            EndDirectionalPreview();
        }

        private static bool TryBeginWithUnit(CombatEntity targetCombat)
        {
            InputContext input;
            CombatContext combat;
            CombatEntity ownerCombat;
            PersistentEntity ownerPersistent;
            DataContainerAction actionData;
            if (!TryGetSelectionContext(
                    out input,
                    out combat,
                    out ownerCombat,
                    out ownerPersistent,
                    out actionData)
                || targetCombat == null)
            {
                return false;
            }

            PersistentEntity targetPersistent =
                IDUtility.GetLinkedPersistentEntity(targetCombat);
            bool valid = IsUnitAllowedAsActionTarget(
                actionData,
                ownerCombat,
                ownerPersistent,
                targetCombat,
                targetPersistent);
            float selectedStartTime = combat.predictionTimeTarget.f;
            Vector3 selectedCenter;
            if (!valid
                || !AirstrikeRuntime.TryGetTargetCenter(
                    targetCombat,
                    selectedStartTime,
                    out selectedCenter)
                || !IsCenterWithinCallRange(
                    input,
                    ownerPersistent,
                    ownerCombat,
                    selectedCenter)
                || !AirstrikeStrikeRegistry.HasCapacity
                || !AirstrikeRuntime.IsTargetPositionAllowed(selectedCenter))
            {
                RejectTarget(targetCombat);
                return false;
            }

            BeginDirectionSelection(
                ownerCombat,
                CenterTargetKind.Unit,
                targetCombat.id.id,
                selectedCenter,
                CombatUIModes.Targeting_Units,
                selectedStartTime);
            return true;
        }

        private static bool TryBeginWithLocation()
        {
            InputContext input;
            CombatContext combat;
            CombatEntity ownerCombat;
            PersistentEntity ownerPersistent;
            DataContainerAction actionData;
            if (!TryGetSelectionContext(
                    out input,
                    out combat,
                    out ownerCombat,
                    out ownerPersistent,
                    out actionData)
                || !input.hasCombatUIMode
                || input.combatUIMode.e != CombatUIModes.Targeting_Locations)
            {
                return false;
            }

            Vector3 selectedCenter;
            if (!TryGetSelectedLocation(
                    input,
                    actionData.key,
                    ownerPersistent,
                    ownerCombat,
                    out selectedCenter)
                || !IsCenterWithinCallRange(
                    input,
                    ownerPersistent,
                    ownerCombat,
                    selectedCenter)
                || !AirstrikeStrikeRegistry.HasCapacity
                || !AirstrikeRuntime.IsTargetPositionAllowed(selectedCenter))
            {
                RejectTarget(input.hasTargetPaintPoint
                    ? input.targetPaintPoint.v
                    : ownerCombat.GetCenterPointProjected());
                return false;
            }

            BeginDirectionSelection(
                ownerCombat,
                CenterTargetKind.Location,
                -99,
                selectedCenter,
                CombatUIModes.Targeting_Locations,
                combat.predictionTimeTarget.f);
            return true;
        }

        private static bool TryFinalizeWithUnit(CombatEntity endpointCombat)
        {
            InputContext input = Contexts.sharedInstance.input;
            if (!pending
                || input == null
                || !input.hasCombatUIMode
                || input.combatUIMode.e != CombatUIModes.Targeting_Units
                || endpointCombat == null)
            {
                return false;
            }

            PersistentEntity endpointPersistent =
                IDUtility.GetLinkedPersistentEntity(endpointCombat);
            if (!ScenarioUtility.IsUnitActive(
                    endpointPersistent,
                    endpointCombat,
                    inactiveIfLanding: false))
            {
                RejectTarget(endpointCombat);
                return false;
            }

            Vector3 endpoint;
            if (!AirstrikeRuntime.TryGetTargetCenter(
                    endpointCombat,
                    actionStartTime,
                    out endpoint))
            {
                RejectTarget(endpointCombat);
                return false;
            }

            return TryFinalizeDirection(endpoint);
        }

        private static bool TryFinalizeWithLocation()
        {
            InputContext input = Contexts.sharedInstance.input;
            CombatEntity ownerCombat = IDUtility.GetCombatEntity(ownerCombatId);
            PersistentEntity ownerPersistent =
                IDUtility.GetLinkedPersistentEntity(ownerCombat);
            if (!pending
                || input == null
                || ownerCombat == null
                || ownerPersistent == null
                || !input.hasSelectedAction
                || !input.hasCombatUIMode
                || input.combatUIMode.e != CombatUIModes.Targeting_Locations)
            {
                return false;
            }

            Vector3 endpoint;
            if (!TryGetSelectedLocation(
                    input,
                    input.selectedAction.lookupKey,
                    ownerPersistent,
                    ownerCombat,
                    out endpoint))
            {
                return false;
            }

            return TryFinalizeDirection(endpoint);
        }

        private static bool TryFinalizeDirection(Vector3 endpoint)
        {
            if (!pending)
            {
                return false;
            }

            if (FinalizePlacementMethod == null)
            {
                Debug.LogError(
                    "[Airstrike Caller] The private targeting finalizer is unavailable; "
                    + "returning to center selection.");
                ReturnToCenterTargeting();
                return false;
            }

            InputContext input = Contexts.sharedInstance.input;
            CombatEntity ownerCombat = IDUtility.GetCombatEntity(ownerCombatId);
            PersistentEntity ownerPersistent =
                IDUtility.GetLinkedPersistentEntity(ownerCombat);
            Vector3 center;
            if (input == null
                || ownerCombat == null
                || ownerPersistent == null
                || !input.hasSelectedAction
                || !AirstrikeRuntime.IsAirstrikeActionSelected()
                || !AirstrikeRuntime.IsTargetingModeActive()
                || !TryResolveCenter(out center)
                || !IsCenterWithinCallRange(
                    input,
                    ownerPersistent,
                    ownerCombat,
                    center)
                || !AirstrikeStrikeRegistry.HasCapacity
                || !AirstrikeRuntime.IsTargetPositionAllowed(center))
            {
                RejectTarget(centerPoint);
                ReturnToCenterTargeting();
                return false;
            }

            Vector3 direction;
            if (!AirstrikeRuntime.TryGetHorizontalDirection(
                    center,
                    endpoint,
                    out direction))
            {
                CIViewSharedPopups.AddPopup(
                    "center_expand",
                    anchored: true,
                    endpoint);
                return false;
            }

            bool valid;
            ActionEntity action = DataHelperAction.InstantiateSelectedActionEntity(
                ownerCombat,
                actionStartTime,
                out valid);
            if (!valid || action == null || !action.hasId)
            {
                Debug.LogWarning(
                    "[Airstrike Caller] Failed to instantiate the two-point airstrike action.");
                ReturnToCenterTargeting();
                return false;
            }

            if (centerKind == CenterTargetKind.Unit)
            {
                action.ReplaceTargetedEntity(centerCombatId);
            }
            action.ReplaceTargetedPoint(center);
            AirstrikeDirectionRegistry.Set(action.id.id, direction);
            CIViewSharedPopups.AddPopup(
                "center_contract",
                anchored: true,
                endpoint);
            ClearState();
            EndDirectionalPreview();

            try
            {
                FinalizePlacementMethod.Invoke(null, new object[] { action });
                return true;
            }
            catch (Exception exception)
            {
                AirstrikeDirectionRegistry.Remove(action.id.id);
                if (!action.isDisposed && !action.isDestroyed)
                {
                    action.isDisposed = true;
                }

                Exception detail = exception is TargetInvocationException
                    && exception.InnerException != null
                    ? exception.InnerException
                    : exception;
                Debug.LogError(
                    "[Airstrike Caller] Failed to finalize two-point targeting: "
                    + detail.GetType().Name + ": " + detail.Message);
                return false;
            }
        }

        private static bool TryGetSelectionContext(
            out InputContext input,
            out CombatContext combat,
            out CombatEntity ownerCombat,
            out PersistentEntity ownerPersistent,
            out DataContainerAction actionData)
        {
            input = Contexts.sharedInstance.input;
            combat = Contexts.sharedInstance.combat;
            ownerCombat = IDUtility.GetSelectedCombatEntity();
            ownerPersistent = IDUtility.GetLinkedPersistentEntity(ownerCombat);
            actionData = input != null && input.hasSelectedAction
                ? DataMultiLinker<DataContainerAction>.GetEntry(
                    input.selectedAction.lookupKey,
                    printWarning: false)
                : null;
            return input != null
                && combat != null
                && ownerCombat != null
                && ownerPersistent != null
                && actionData != null
                && actionData.dataCore != null
                && AirstrikeRuntime.IsAirstrikeActionSelected();
        }

        private static bool IsUnitAllowedAsActionTarget(
            DataContainerAction actionData,
            CombatEntity ownerCombat,
            PersistentEntity ownerPersistent,
            CombatEntity targetCombat,
            PersistentEntity targetPersistent)
        {
            if (targetPersistent == null
                || !ScenarioUtility.IsUnitActive(
                    targetPersistent,
                    targetCombat,
                    inactiveIfLanding: false))
            {
                return false;
            }

            if (actionData.dataCore.functionsOnTargetCheck != null)
            {
                foreach (ICombatUnitValidationFunction validation in
                    actionData.dataCore.functionsOnTargetCheck)
                {
                    if (validation != null && !validation.IsValid(targetPersistent))
                    {
                        return false;
                    }
                }
            }

            return actionData.dataCore.targetWithoutStandardChecks
                || (CombatUIUtility.IsUnitValidTarget(ownerCombat, targetCombat)
                    && ScenarioUtility.IsNewTargetEntityAllowed(
                        actionData.key,
                        ownerPersistent,
                        ownerCombat,
                        targetPersistent.nameInternal.s));
        }

        private static bool IsCenterWithinCallRange(
            InputContext input,
            PersistentEntity ownerPersistent,
            CombatEntity ownerCombat,
            Vector3 center)
        {
            if (ownerPersistent == null || ownerCombat == null)
            {
                return false;
            }

            EquipmentEntity part = input != null && input.hasEquipmentSelection
                ? IDUtility.GetEquipmentEntity(input.equipmentSelection.id)
                : null;
            if (part == null)
            {
                part = EquipmentUtility.GetPartInUnit(
                    ownerPersistent,
                    AirstrikeRuntime.BackSocket);
            }

            if (!AirstrikeRangeRestrictionRuntime.IsCallerPart(part))
            {
                return false;
            }

            Vector4 ranges =
                AirstrikeRangeRestrictionRuntime.GetSelectableRanges(part);
            return AirstrikeRangeRestrictionRuntime.IsPointSelectable(
                ownerCombat.GetCenterPointProjected(),
                center,
                DataShortcuts.sim.targetRangeRestrictionsFlat,
                ranges);
        }

        private static bool TryGetSelectedLocation(
            InputContext input,
            string actionKey,
            PersistentEntity ownerPersistent,
            CombatEntity ownerCombat,
            out Vector3 point)
        {
            point = Vector3.zero;
            if (input == null
                || !input.hasTargetPaintPoint
                || ownerPersistent == null
                || ownerCombat == null)
            {
                return false;
            }

            point = input.targetPaintPoint.v;
            if (!AirstrikeRuntime.IsFinite(point)
                || !ScenarioUtility.IsNewTargetPositionAllowed(
                    actionKey,
                    ownerPersistent,
                    ownerCombat,
                    point))
            {
                return false;
            }

            RaycastHit raycastHit;
            if (GameCursorSystem.TryGetCursorRaycastHit(out raycastHit)
                && Vector3.Dot(raycastHit.normal.normalized, Vector3.up) > 0.5f)
            {
                point += Vector3.up;
            }

            return AirstrikeRuntime.IsFinite(point);
        }

        private static void BeginDirectionSelection(
            CombatEntity ownerCombat,
            CenterTargetKind selectedKind,
            int selectedCombatId,
            Vector3 selectedCenter,
            CombatUIModes selectedMode,
            float selectedStartTime)
        {
            pending = true;
            ownerCombatId = ownerCombat.id.id;
            centerKind = selectedKind;
            centerCombatId = selectedCombatId;
            centerPoint = selectedCenter;
            centerSelectionMode = selectedMode;
            actionStartTime = selectedStartTime;

            CIViewSharedPopups.AddPopup(
                "center_contract",
                anchored: true,
                selectedCenter);
            CombatUITargeting.OnWorldCollision(-99);
            CIHelperWorldMarkers.OnUnitTargetPaintingEnd();
            CIViewCombatMarkerTargeting.ins.TryExit();
            WorldUICombat.OnRangeEnd(-1);
            CombatUIUtility.UnsetPaintedFlags();

            InputContext input = Contexts.sharedInstance.input;
            input.ReplaceCombatUIMode(CombatUIModes.Targeting_Locations);
            if (CIViewCombatNav.ins != null)
            {
                CIViewCombatNav.ins.RequestNavigationRefresh();
            }

            AudioUtility.CreateAudioEvent("ui_target_switched");
            UpdatePreview();
        }

        private static bool TryResolveCenter(out Vector3 center)
        {
            if (centerKind == CenterTargetKind.Unit)
            {
                CombatEntity target = IDUtility.GetCombatEntity(centerCombatId);
                return AirstrikeRuntime.TryGetTargetCenter(
                    target,
                    actionStartTime,
                    out center);
            }

            center = centerPoint;
            return centerKind == CenterTargetKind.Location
                && AirstrikeRuntime.IsFinite(center);
        }

        private static bool TryResolvePreviewEndpoint(
            InputContext input,
            CombatContext combat,
            out Vector3 endpoint)
        {
            endpoint = Vector3.zero;
            if (input.combatUIMode.e == CombatUIModes.Targeting_Locations)
            {
                if (!input.hasTargetPaintPoint)
                {
                    return false;
                }

                endpoint = input.targetPaintPoint.v;
                return AirstrikeRuntime.IsFinite(endpoint);
            }

            if (input.combatUIMode.e != CombatUIModes.Targeting_Units
                || !combat.hasUnitTargeted)
            {
                return false;
            }

            CombatEntity target = IDUtility.GetCombatEntity(combat.unitTargeted.id);
            return AirstrikeRuntime.TryGetTargetCenter(
                target,
                actionStartTime,
                out endpoint);
        }

        private static void ReturnToCenterTargeting()
        {
            CombatUIModes mode = centerSelectionMode == CombatUIModes.Targeting_Locations
                ? CombatUIModes.Targeting_Locations
                : CombatUIModes.Targeting_Units;
            ClearState();
            EndDirectionalPreview();
            CombatUITargeting.OnWorldCollision(-99);
            InputContext input = Contexts.sharedInstance.input;
            if (input != null
                && input.hasSelectedAction
                && AirstrikeRuntime.IsAirstrikeActionSelected())
            {
                input.ReplaceCombatUIMode(mode);
                if (CIViewCombatNav.ins != null)
                {
                    CIViewCombatNav.ins.RequestNavigationRefresh();
                }
            }
        }

        private static void ShowDirectionalPreview(
            Vector3 center,
            Vector3 direction)
        {
            WorldUICombat worldUi;
            if (!TryGetDirectionalWorldUi(out worldUi))
            {
                directionalPreviewVisible = false;
                return;
            }

            WorldUICombat.OnTargetingDirectional(center, direction);
            directionalPreviewVisible = true;
        }

        private static bool TryGetDirectionalWorldUi(out WorldUICombat worldUi)
        {
            worldUi = null;
            if (WorldUiInstanceField == null || !WorldUICombat.IsSafe())
            {
                return false;
            }

            worldUi = WorldUiInstanceField.GetValue(null) as WorldUICombat;
            return worldUi != null
                && worldUi.targetingDirectionalLink != null
                && worldUi.targetingDirectionalLink.holder != null;
        }

        private static void ClearState()
        {
            pending = false;
            ownerCombatId = -99;
            centerKind = CenterTargetKind.None;
            centerCombatId = -99;
            centerPoint = Vector3.zero;
            centerSelectionMode = CombatUIModes.Targeting_Units;
            actionStartTime = 0f;
        }

        private static void RejectTarget(CombatEntity targetCombat)
        {
            RejectTarget(targetCombat == null
                ? Vector3.zero
                : targetCombat.GetCenterPointProjected());
        }

        private static void RejectTarget(Vector3 point)
        {
            CIViewSharedPopups.AddPopup(
                "center_contract",
                anchored: true,
                point);
        }
    }
}
