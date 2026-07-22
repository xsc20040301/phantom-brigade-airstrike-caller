using System.Collections.Generic;
using PhantomBrigade;
using PhantomBrigade.Combat.Systems;
using PhantomBrigade.Data;
using UnityEngine;

namespace AirstrikeCaller
{
    internal static class AirstrikeProjectileTargeting
    {
        internal static void InitializeTarget(
            CombatEntity projectile,
            Vector3 originalTarget,
            CombatStrikeHelper.StrikeJob job)
        {
            if (projectile == null)
            {
                return;
            }

            // Preserve vanilla strike behavior for every non-mod strike and as the
            // fallback when no valid hostile unit exists near this firing's own point.
            projectile.ReplaceProjectileTargetPosition(originalTarget);

            CombatEntity sourceCombat;
            PersistentEntity sourcePersistent;
            float retargetRadius;
            if (!AirstrikeStrikeContextRegistry.TryResolveProjectileContext(
                    job,
                    out sourceCombat,
                    out sourcePersistent,
                    out retargetRadius))
            {
                return;
            }

            bool sourceFriendly = CombatUIUtility.IsUnitFriendly(sourcePersistent);
            projectile.isOwnerAllied = sourceCombat != null
                ? sourceCombat.isOwnerAllied
                : sourceFriendly;
            if (sourceCombat != null && sourceCombat.hasId)
            {
                projectile.ReplaceSourceEntity(sourceCombat.id.id);
            }
            if (job != null && job.actionID != -99)
            {
                projectile.ReplaceParentAction(job.actionID);
            }

            if (retargetRadius <= 0f)
            {
                return;
            }

            CombatEntity selected = SelectNearestHostile(
                sourcePersistent,
                originalTarget,
                retargetRadius);
            AirstrikeStrikeContextRegistry.RecordRetargetResult(
                job,
                selected != null);
            if (selected == null)
            {
                return;
            }

            projectile.ReplaceProjectileTargetEntity(selected.id.id);
            projectile.ReplaceProjectileTargetPosition(selected.GetCenterPoint());
        }

        internal static CombatEntity SelectNearestHostile(
            PersistentEntity sourcePersistent,
            Vector3 searchCenter,
            float radius)
        {
            radius = AirstrikeStrikeContextRegistry.SanitizeRetargetRadius(radius);
            if (sourcePersistent == null || radius <= 0f)
            {
                return null;
            }

            List<PersistentEntity> participants =
                ScenarioUtility.GetParticipantUnitsPersistent();
            if (participants == null || participants.Count == 0)
            {
                return null;
            }

            bool targetFriendly = !CombatUIUtility.IsUnitFriendly(sourcePersistent);
            CombatEntity selected = null;
            float selectedDistanceSquared = float.PositiveInfinity;
            int selectedCombatId = int.MaxValue;

            for (int index = 0; index < participants.Count; index++)
            {
                PersistentEntity candidatePersistent = participants[index];
                if (candidatePersistent == null
                    || candidatePersistent.isHidden
                    || !candidatePersistent.isUnitDeployed
                    || candidatePersistent.isDestroyed
                    || candidatePersistent.isWrecked)
                {
                    continue;
                }

                CombatEntity candidateCombat =
                    IDUtility.GetLinkedCombatEntity(candidatePersistent);
                if (!ScenarioUtility.IsUnitActive(
                        candidatePersistent,
                        candidateCombat,
                        false)
                    || candidateCombat == null
                    || !candidateCombat.hasId
                    || !candidateCombat.hasPosition
                    || candidateCombat.hasCurrentDashAction
                    || candidateCombat.hasCurrentMeleeAction)
                {
                    continue;
                }

                bool friendly = CombatUIUtility.IsFactionFriendly(
                    candidatePersistent.faction.s);
                if (friendly != targetFriendly)
                {
                    continue;
                }

                Vector3 candidatePoint = candidateCombat.GetCenterPoint();
                if (!AirstrikeRuntime.IsTargetPositionAllowed(candidatePoint))
                {
                    continue;
                }

                Vector3 candidatePosition = candidateCombat.position.v;
                float x = candidatePosition.x - searchCenter.x;
                float z = candidatePosition.z - searchCenter.z;
                float distanceSquared = x * x + z * z;
                if (float.IsNaN(distanceSquared)
                    || float.IsInfinity(distanceSquared)
                    || distanceSquared > radius * radius)
                {
                    continue;
                }

                int candidateCombatId = candidateCombat.id.id;
                if (IsBetterCandidate(
                        distanceSquared,
                        candidateCombatId,
                        selectedDistanceSquared,
                        selectedCombatId))
                {
                    selected = candidateCombat;
                    selectedDistanceSquared = distanceSquared;
                    selectedCombatId = candidateCombatId;
                }
            }

            return selected;
        }

        internal static bool IsBetterCandidate(
            float candidateDistanceSquared,
            int candidateId,
            float selectedDistanceSquared,
            int selectedId)
        {
            if (float.IsNaN(candidateDistanceSquared)
                || float.IsInfinity(candidateDistanceSquared))
            {
                return false;
            }

            return candidateDistanceSquared < selectedDistanceSquared
                || (candidateDistanceSquared == selectedDistanceSquared
                    && candidateId < selectedId);
        }

        internal static void AttachTypeSpecificProjectileDataWithRetargeting(
            CombatEntity projectile,
            CombatEntity owner,
            EquipmentEntity part,
            DataBlockSubsystemProjectile_V2 projectileData,
            Vector3 firingPoint,
            Vector3 finalDirection,
            float projectileSpeed,
            Vector3 targetPoint,
            float ricochetChance,
            Vector3 addedVelocity,
            CombatStrikeHelper.StrikeJob job)
        {
            ScheduledAttackSystem.AttachTypeSpecificProjectileData(
                projectile,
                owner,
                part,
                projectileData,
                firingPoint,
                finalDirection,
                projectileSpeed,
                targetPoint,
                ricochetChance,
                addedVelocity);

            CombatEntity sourceCombat;
            PersistentEntity sourcePersistent;
            float retargetRadius;
            if (projectile == null
                || !projectile.hasProjectileTargetEntity
                || !AirstrikeStrikeContextRegistry.TryResolveProjectileContext(
                    job,
                    out sourceCombat,
                    out sourcePersistent,
                    out retargetRadius)
                || retargetRadius <= 0f)
            {
                return;
            }

            CombatEntity target = IDUtility.GetCombatEntity(
                projectile.projectileTargetEntity.combatID);
            if (target == null || !target.hasPosition)
            {
                // A target can disappear between candidate selection and guided
                // data attachment. Fall back to this firing's original point so
                // the intact 12 m offset remains usable instead of retaining a
                // dangling entity target.
                projectile.RemoveProjectileTargetEntity();
                projectile.ReplaceProjectileTargetPosition(targetPoint);
                return;
            }

            // Vanilla guided scatter remains intact for ground-point fallback.
            // A successful unit lock instead follows the selected unit's center
            // exactly, allowing the unchanged proximity fuse to behave reliably.
            projectile.ReplaceProjectileGuidanceTargetOffset(Vector2.zero);
            projectile.ReplaceProjectileGuidanceTargetPosition(
                target.GetCenterPoint());
        }

        internal static bool IsWithinHorizontalRadius(
            Vector3 candidate,
            Vector3 center,
            float radius)
        {
            radius = AirstrikeStrikeContextRegistry.SanitizeRetargetRadius(radius);
            if (radius <= 0f)
            {
                return false;
            }

            float x = candidate.x - center.x;
            float z = candidate.z - center.z;
            float distanceSquared = x * x + z * z;
            return !float.IsNaN(distanceSquared)
                && !float.IsInfinity(distanceSquared)
                && distanceSquared <= radius * radius;
        }
    }
}
