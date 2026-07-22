using System;
using System.Collections.Generic;
using PhantomBrigade;
using PhantomBrigade.Combat.Systems;
using PhantomBrigade.Data;
using UnityEngine;

namespace AirstrikeCaller
{
    internal static class AirstrikeStrikeContextRegistry
    {
        internal const int MaxCachedStrikeParts = 32;
        internal const float MaxRetargetRadius = 100f;

        private sealed class StrikeContext
        {
            internal int sourceCombatId;
            internal int sourcePersistentId;
            internal int sourcePartId;
            internal int level;
            internal int rating;
            internal float retargetRadius;
            internal int retargetAttempts;
            internal int retargetSuccesses;
            internal EquipmentEntity strikePart;
        }

        private static readonly Dictionary<int, StrikeContext> ContextsByActionId =
            new Dictionary<int, StrikeContext>();

        private static readonly Dictionary<string, EquipmentEntity> StrikePartsByScale =
            new Dictionary<string, EquipmentEntity>(StringComparer.Ordinal);

        internal static int CachedPartCount
        {
            get { return StrikePartsByScale.Count; }
        }

        internal static bool BindScaledWeapon(
            int actionId,
            CombatEntity sourceCombat,
            string strikePartKey,
            float retargetRadius,
            out string failureReason)
        {
            failureReason = null;
            if (sourceCombat == null)
            {
                failureReason = "the calling unit is unavailable";
                return false;
            }

            PersistentEntity sourcePersistent =
                IDUtility.GetLinkedPersistentEntity(sourceCombat);
            EquipmentEntity sourcePart = sourcePersistent == null
                ? null
                : EquipmentUtility.GetPartInUnit(
                    sourcePersistent,
                    AirstrikeRuntime.BackSocket);
            if (sourcePersistent == null
                || sourcePart == null
                || !sourcePart.hasLevel
                || !sourcePart.hasRating)
            {
                failureReason = "the calling backpack level or rating is unavailable";
                return false;
            }

            CombatStrikeHelper.StrikeJob job;
            if (!AirstrikeStrikeRegistry.TryGetJob(actionId, out job)
                || job == null
                || job.firings == null
                || job.firings.Count == 0)
            {
                failureReason = "the scheduled strike has no firing records";
                return false;
            }

            DataContainerPartPreset strikePartPreset =
                DataMultiLinker<DataContainerPartPreset>.GetEntry(
                    strikePartKey,
                    printWarning: false);
            if (strikePartPreset == null)
            {
                failureReason = "the hidden strike weapon preset is missing: "
                    + (strikePartKey ?? "<null>");
                return false;
            }

            int level = Mathf.Max(1, sourcePart.level.i);
            int rating = Mathf.Max(1, sourcePart.rating.i);
            string cacheKey = (strikePartKey ?? string.Empty)
                + "|" + level + "|" + rating;
            EquipmentEntity strikePart;
            if (!StrikePartsByScale.TryGetValue(cacheKey, out strikePart)
                || strikePart == null
                || strikePart.isDestroyed
                || !strikePart.hasPrimaryActivationSubsystem)
            {
                if (StrikePartsByScale.ContainsKey(cacheKey))
                {
                    StrikePartsByScale.Remove(cacheKey);
                }

                RemoveDestroyedCachedParts();
                if (StrikePartsByScale.Count >= MaxCachedStrikeParts)
                {
                    failureReason = "the bounded strike weapon cache is full";
                    return false;
                }

                strikePart = UnitUtilities.CreatePartEntityFromPreset(
                    strikePartPreset,
                    1f,
                    1f,
                    level,
                    rating);
                if (strikePart != null && strikePart.hasPrimaryActivationSubsystem)
                {
                    StrikePartsByScale[cacheKey] = strikePart;
                }
            }

            if (strikePart == null || !strikePart.hasPrimaryActivationSubsystem)
            {
                if (strikePart != null && !strikePart.isDestroyed)
                {
                    strikePart.isDestroyed = true;
                }

                failureReason = "the level-scaled hidden strike weapon could not be created";
                return false;
            }

            Release(actionId);
            StrikeContext context = new StrikeContext
            {
                sourceCombatId = sourceCombat.id.id,
                sourcePersistentId = sourcePersistent.id.id,
                sourcePartId = sourcePart.id.id,
                level = level,
                rating = rating,
                retargetRadius = string.Equals(
                    strikePartKey,
                    AirstrikeRuntime.StrikePartKeyMissile,
                    StringComparison.Ordinal)
                    ? SanitizeRetargetRadius(retargetRadius)
                    : 0f,
                strikePart = strikePart
            };
            ContextsByActionId[actionId] = context;

            for (int index = 0; index < job.firings.Count; index++)
            {
                CombatStrikeHelper.StrikeFiring firing = job.firings[index];
                if (firing != null)
                {
                    firing.part = strikePart;
                }
            }

            float callerPartDamage = DataHelperStats.GetCachedStatForPart(
                "wpn_damage",
                sourcePart);
            float projectileTemplateDamage = DataHelperStats.GetCachedStatForPart(
                "wpn_damage",
                strikePart);
            Debug.Log(
                "[Airstrike Caller] Bound strike " + actionId
                + " to caller equipment " + sourcePart.id.id
                + " at level " + level
                + ", rating " + rating
                + ", weapon " + strikePartKey
                + ", retarget radius "
                + context.retargetRadius.ToString("0.##")
                + ", cached weapon entities " + StrikePartsByScale.Count
                + ", caller-part damage after native part-targeted pilot bonuses "
                + "and before source-wide unit/pilot offsets "
                + callerPartDamage.ToString("0.##")
                + ", projectile template damage "
                + projectileTemplateDamage.ToString("0.##") + ".");
            return true;
        }

        internal static float SanitizeRetargetRadius(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return 0f;
            }

            return Mathf.Clamp(value, 0f, MaxRetargetRadius);
        }

        internal static PersistentEntity ResolveSourcePersistent(
            CombatStrikeHelper.StrikeJob job)
        {
            if (job == null || job.actionID == -99)
            {
                return null;
            }

            StrikeContext context;
            if (!ContextsByActionId.TryGetValue(job.actionID, out context)
                || context == null)
            {
                return null;
            }

            return IDUtility.GetPersistentEntity(context.sourcePersistentId);
        }

        internal static EquipmentEntity ResolveDamagePart(
            CombatStrikeHelper.StrikeJob job,
            EquipmentEntity fallback)
        {
            PersistentEntity sourcePersistent = ResolveSourcePersistent(job);
            if (sourcePersistent == null)
            {
                return fallback;
            }

            StrikeContext context;
            if (!ContextsByActionId.TryGetValue(job.actionID, out context)
                || context == null)
            {
                return fallback;
            }

            EquipmentEntity sourcePart = EquipmentUtility.GetPartInUnit(
                sourcePersistent,
                AirstrikeRuntime.BackSocket);
            return sourcePart != null
                && !sourcePart.isDestroyed
                && sourcePart.hasId
                && sourcePart.id.id == context.sourcePartId
                ? sourcePart
                : fallback;
        }

        internal static void ApplyInflictedDamageComponents(
            EquipmentEntity strikePart,
            CombatEntity projectile,
            PersistentEntity ignoredNeutralSource,
            CombatStrikeHelper.StrikeJob job)
        {
            ScheduledAttackSystem.AddInflictedDamageComponents(
                ResolveDamagePart(job, strikePart),
                projectile,
                ResolveSourcePersistent(job));
        }

        internal static bool TryResolveProjectileContext(
            CombatStrikeHelper.StrikeJob job,
            out CombatEntity sourceCombat,
            out PersistentEntity sourcePersistent,
            out float retargetRadius)
        {
            sourceCombat = null;
            sourcePersistent = null;
            retargetRadius = 0f;
            if (job == null || job.actionID == -99)
            {
                return false;
            }

            StrikeContext context;
            if (!ContextsByActionId.TryGetValue(job.actionID, out context)
                || context == null)
            {
                return false;
            }

            sourcePersistent = IDUtility.GetPersistentEntity(
                context.sourcePersistentId);
            sourceCombat = IDUtility.GetCombatEntity(context.sourceCombatId);
            retargetRadius = context.retargetRadius;
            return sourcePersistent != null;
        }

        internal static void RecordRetargetResult(
            CombatStrikeHelper.StrikeJob job,
            bool success)
        {
            if (job == null || job.actionID == -99)
            {
                return;
            }

            StrikeContext context;
            if (!ContextsByActionId.TryGetValue(job.actionID, out context)
                || context == null
                || context.retargetRadius <= 0f)
            {
                return;
            }

            context.retargetAttempts++;
            if (success)
            {
                context.retargetSuccesses++;
            }
        }

        internal static bool TryGetScaling(
            int actionId,
            out int sourceCombatId,
            out int sourcePartId,
            out int level,
            out int rating)
        {
            StrikeContext context;
            if (ContextsByActionId.TryGetValue(actionId, out context)
                && context != null)
            {
                sourceCombatId = context.sourceCombatId;
                sourcePartId = context.sourcePartId;
                level = context.level;
                rating = context.rating;
                return true;
            }

            sourceCombatId = -99;
            sourcePartId = -99;
            level = 0;
            rating = 0;
            return false;
        }

        internal static void Release(int actionId)
        {
            CombatStrikeHelper.StrikeJob job;
            if (AirstrikeStrikeRegistry.TryGetJob(actionId, out job))
            {
                AirstrikeFriendlyAircraftLivery.Reset(job);
            }

            StrikeContext context;
            if (!ContextsByActionId.TryGetValue(actionId, out context))
            {
                return;
            }

            ContextsByActionId.Remove(actionId);
            if (context != null && context.retargetAttempts > 0)
            {
                Debug.Log(
                    "[Airstrike Caller] Strike " + actionId
                    + " retargeted to the nearest hostile for " + context.retargetSuccesses
                    + "/" + context.retargetAttempts
                    + " missiles within "
                    + context.retargetRadius.ToString("0.##") + "m.");
            }
        }

        internal static void Clear()
        {
            int[] actionIds = new int[ContextsByActionId.Count];
            ContextsByActionId.Keys.CopyTo(actionIds, 0);
            for (int index = 0; index < actionIds.Length; index++)
            {
                Release(actionIds[index]);
            }

            foreach (KeyValuePair<string, EquipmentEntity> entry in StrikePartsByScale)
            {
                EquipmentEntity strikePart = entry.Value;
                if (strikePart != null && !strikePart.isDestroyed)
                {
                    strikePart.isDestroyed = true;
                }
            }

            StrikePartsByScale.Clear();
        }

        private static void RemoveDestroyedCachedParts()
        {
            List<string> staleKeys = null;
            foreach (KeyValuePair<string, EquipmentEntity> entry in StrikePartsByScale)
            {
                EquipmentEntity strikePart = entry.Value;
                if (strikePart != null
                    && !strikePart.isDestroyed
                    && strikePart.hasPrimaryActivationSubsystem)
                {
                    continue;
                }

                if (staleKeys == null)
                {
                    staleKeys = new List<string>();
                }
                staleKeys.Add(entry.Key);
            }

            if (staleKeys == null)
            {
                return;
            }

            for (int index = 0; index < staleKeys.Count; index++)
            {
                StrikePartsByScale.Remove(staleKeys[index]);
            }
        }
    }

    internal static class AirstrikeFriendlyAircraftLivery
    {
        private const string HsbKeyword = "_USE_HSBOFFSETS";
        private static readonly int HsbOffsetsUv1 =
            Shader.PropertyToID("_HSBOffsetsUV1");
        private static readonly int AlbedoTint =
            Shader.PropertyToID("_AlbedoTint");
        private static readonly Vector4 FriendlyHsbOffsets =
            new Vector4(0.45f, 0.2f, 1.25f, 1f);

        internal static bool ApplyFriendly(CombatStrikeHelper.StrikeJob job)
        {
            AssetLinkerCombatStrike visual = GetVisual(job);
            if (visual == null)
            {
                return false;
            }

            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            AirstrikeFriendlyLiveryReset reset =
                visual.GetComponent<AirstrikeFriendlyLiveryReset>();
            if (reset == null)
            {
                reset = visual.gameObject.AddComponent<AirstrikeFriendlyLiveryReset>();
            }
            reset.Capture(visual, renderers);

            int changed = 0;
            for (int index = 0; index < renderers.Length; index++)
            {
                Renderer renderer = renderers[index];
                if (renderer == null
                    || (!(renderer is MeshRenderer)
                        && !(renderer is SkinnedMeshRenderer)))
                {
                    continue;
                }

                Material[] materials = renderer.sharedMaterials;
                bool friendlyMaterial = false;
                for (int materialIndex = 0;
                    materialIndex < materials.Length;
                    materialIndex++)
                {
                    Material material = materials[materialIndex];
                    if (material != null
                        && string.Equals(
                            material.name,
                            AirstrikeRuntime.FriendlyAircraftMaterialName,
                            StringComparison.Ordinal)
                        && material.HasProperty(HsbOffsetsUv1)
                        && material.IsKeywordEnabled(HsbKeyword))
                    {
                        friendlyMaterial = true;
                        break;
                    }
                }

                if (!friendlyMaterial)
                {
                    continue;
                }

                MaterialPropertyBlock block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetVector(HsbOffsetsUv1, FriendlyHsbOffsets);
                block.SetColor(AlbedoTint, Color.white);
                renderer.SetPropertyBlock(block);
                changed++;
            }

            if (changed == 0)
            {
                reset.Restore();
                Debug.LogWarning(
                    "[Airstrike Caller] The strike aircraft did not expose the verified "
                    + AirstrikeRuntime.FriendlyAircraftMaterialName
                    + " material with " + HsbKeyword + " enabled.");
                return false;
            }

            reset.Arm(visual, job.actionID);
            Debug.Log(
                "[Airstrike Caller] Applied verified blue-white aircraft material to strike "
                + job.actionID + ".");
            return true;
        }

        internal static void Reset(CombatStrikeHelper.StrikeJob job)
        {
            AssetLinkerCombatStrike visual = GetVisual(job);
            Reset(visual);
        }

        internal static void Reset(AssetLinkerCombatStrike visual)
        {
            if (visual == null)
            {
                return;
            }

            AirstrikeFriendlyLiveryReset reset =
                visual.GetComponent<AirstrikeFriendlyLiveryReset>();
            if (reset != null)
            {
                reset.Restore();
                return;
            }

            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (int index = 0; index < renderers.Length; index++)
            {
                Renderer renderer = renderers[index];
                if (renderer != null
                    && (renderer is MeshRenderer
                        || renderer is SkinnedMeshRenderer))
                {
                    renderer.SetPropertyBlock(null);
                }
            }
        }

        private static AssetLinkerCombatStrike GetVisual(
            CombatStrikeHelper.StrikeJob job)
        {
            return job != null
                && job.visualUsed
                && job.visualInstance != null
                ? job.visualInstance.visualLinker
                : null;
        }

    }

    public sealed class AirstrikeFriendlyLiveryReset : MonoBehaviour
    {
        private AssetLinkerCombatStrike visual;
        private bool armed;
        private int actionId = -99;
        private readonly List<Renderer> capturedRenderers =
            new List<Renderer>();
        private readonly List<MaterialPropertyBlock> capturedBlocks =
            new List<MaterialPropertyBlock>();

        internal void Capture(
            AssetLinkerCombatStrike value,
            Renderer[] renderers)
        {
            Restore();
            visual = value;
            if (renderers == null)
            {
                return;
            }

            for (int index = 0; index < renderers.Length; index++)
            {
                Renderer renderer = renderers[index];
                if (renderer == null
                    || (!(renderer is MeshRenderer)
                        && !(renderer is SkinnedMeshRenderer)))
                {
                    continue;
                }

                MaterialPropertyBlock block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                capturedRenderers.Add(renderer);
                capturedBlocks.Add(block);
            }
        }

        internal void Arm(AssetLinkerCombatStrike value, int valueActionId)
        {
            visual = value;
            actionId = valueActionId;
            armed = value != null && valueActionId != -99;
        }

        internal void Restore()
        {
            int count = Mathf.Min(capturedRenderers.Count, capturedBlocks.Count);
            for (int index = 0; index < count; index++)
            {
                Renderer renderer = capturedRenderers[index];
                if (renderer != null)
                {
                    renderer.SetPropertyBlock(capturedBlocks[index]);
                }
            }

            capturedRenderers.Clear();
            capturedBlocks.Clear();
            armed = false;
            actionId = -99;
            visual = null;
        }

        private void OnDisable()
        {
            if (!armed)
            {
                return;
            }

            int actionIdToRelease = actionId;
            AssetLinkerCombatStrike visualToReset = visual;
            armed = false;
            actionId = -99;
            AirstrikeFriendlyAircraftLivery.Reset(visualToReset);
            AirstrikeStrikeContextRegistry.Release(actionIdToRelease);
            visual = null;
        }
    }
}
