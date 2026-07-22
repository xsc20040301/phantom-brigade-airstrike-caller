using System;
using System.Reflection;
using HarmonyLib;
using PhantomBrigade;
using PhantomBrigade.Combat.Systems;
using PhantomBrigade.Data;

namespace AirstrikeCaller
{
    internal static class AirstrikeAimPreviewSuppressionRuntime
    {
        private static readonly System.Collections.Generic.HashSet<int>
            ProjectedAirstrikeOwners =
                new System.Collections.Generic.HashSet<int>();

        private static readonly System.Collections.Generic.HashSet<int>
            ProjectedConventionalAttackOwners =
                new System.Collections.Generic.HashSet<int>();

        internal static void RedrawSelectedAirstrikeRangeCircle()
        {
            if (!AirstrikeRuntime.IsTargetingModeActive()
                || !AirstrikeRuntime.IsAirstrikeActionSelected())
            {
                return;
            }

            InputContext input = Contexts.sharedInstance.input;
            EquipmentEntity part = input != null && input.hasEquipmentSelection
                ? IDUtility.GetEquipmentEntity(input.equipmentSelection.id)
                : null;
            CombatEntity owner = IDUtility.GetSelectedCombatEntity();
            if (owner == null
                || !AirstrikeRangeRestrictionRuntime.IsCallerPart(part))
            {
                return;
            }

            // The vanilla target-painting system has already calculated damage
            // and marker data by this point. Replace only its conventional
            // weapon helper with the native part-range circle overload.
            WorldUICombat.OnRangeEnd(-1);
            WorldUICombat.OnRangeDisplay(
                -1,
                0,
                owner.GetCenterPointProjected(),
                part);
        }

        internal static void HideProjectedAirstrikeWeaponAim()
        {
            ProjectedAirstrikeOwners.Clear();
            ProjectedConventionalAttackOwners.Clear();

            Contexts contexts = Contexts.sharedInstance;
            if (contexts == null
                || contexts.action == null
                || contexts.combat == null
                || !contexts.combat.hasPredictionTime
                || !WorldUICombat.IsSafe())
            {
                return;
            }

            ActionEntity[] actions = contexts.action.GetEntities();
            for (int index = 0; index < actions.Length; index++)
            {
                ActionEntity action = actions[index];
                if (action == null
                    || action.isDisposed
                    || action.isDestroyed
                    || !action.hasStartTime
                    || !action.hasDuration
                    || !action.hasActionOwner
                    || !action.hasActiveEquipmentPart
                    || (!action.hasTargetedPoint && !action.hasTargetedEntity)
                    || !action.hasDataLinkAction
                    || action.dataLinkAction.data == null
                    || action.dataLinkAction.data.dataCore == null
                    || action.dataLinkAction.data.dataCore.paintingType
                        != PaintingType.Targeting)
                {
                    continue;
                }

                int ownerId = action.actionOwner.combatID;
                float predictionTime = ScenarioUtility.GetPredictionTimeForUnit(
                    ownerId,
                    contexts.combat.predictionTime.f);
                if (!TimeUtility.ContainsTime(
                        predictionTime,
                        action.startTime.f,
                        action.duration.f))
                {
                    continue;
                }

                if (AirstrikeRuntime.IsAirstrikeAction(action))
                {
                    ProjectedAirstrikeOwners.Add(ownerId);
                }
                else
                {
                    ProjectedConventionalAttackOwners.Add(ownerId);
                }
            }

            foreach (int ownerId in ProjectedAirstrikeOwners)
            {
                if (!ProjectedConventionalAttackOwners.Contains(ownerId))
                {
                    WorldUICombat.OnRangeEnd(ownerId);
                }
            }
        }
    }

    [HarmonyPatch]
    internal static class AirstrikeProjectionAimPreviewCleanupPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(ActionProjectionSystem),
                nameof(ActionProjectionSystem.Execute),
                Type.EmptyTypes);
        }

        private static void Postfix()
        {
            AirstrikeAimPreviewSuppressionRuntime
                .HideProjectedAirstrikeWeaponAim();
        }
    }
}
