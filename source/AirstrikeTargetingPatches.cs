using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Area;
using HarmonyLib;
using PhantomBrigade;
using PhantomBrigade.Combat.Systems;
using PhantomBrigade.Data;
using PhantomBrigade.Input.Components;
using UnityEngine;

namespace AirstrikeCaller
{
    [HarmonyPatch(
        typeof(ActionUtility),
        nameof(ActionUtility.IsActionTargetingRestricted))]
    internal static class AirstrikeTargetingRestrictionPatch
    {
        private static void Postfix(
            DataContainerAction actionData,
            ref bool __result)
        {
            if (actionData != null
                && AirstrikeRuntime.IsAirstrikeActionKey(actionData.key))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(
        typeof(InputCombatTargetingUtility),
        nameof(InputCombatTargetingUtility.AttemptTargetingUnit))]
    internal static class AirstrikeUnitTargetSelectionPatch
    {
        private static bool Prefix(CombatEntity unitTargetCombat)
        {
            if (!AirstrikeRuntime.IsAirstrikeActionSelected())
            {
                return true;
            }

            AirstrikeTargetingSession.TrySelectUnit(unitTargetCombat);
            return false;
        }
    }

    [HarmonyPatch(
        typeof(InputCombatTargetingUtility),
        nameof(InputCombatTargetingUtility.AttemptTargeting))]
    internal static class AirstrikeDirectionPointSelectionPatch
    {
        private static bool Prefix()
        {
            if (!AirstrikeRuntime.IsAirstrikeActionSelected())
            {
                return true;
            }

            InputContext input = Contexts.sharedInstance.input;
            if (input == null
                || !input.hasCombatUIMode
                || input.combatUIMode.e != CombatUIModes.Targeting_Locations)
            {
                return true;
            }

            AirstrikeTargetingSession.TrySelectLocation();
            return false;
        }
    }

    [HarmonyPatch]
    internal static class AirstrikeDirectionHintPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(CIViewCombatNav),
                "OnNavigationRefreshInOtherModes");
        }

        private static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> rewritten =
                new List<CodeInstruction>(instructions);
            MethodInfo resolver = AccessTools.Method(
                typeof(AirstrikeTargetingSession),
                nameof(AirstrikeTargetingSession.ResolveTargetingHintKey));
            int matchCount = 0;
            for (int index = 0; index < rewritten.Count; index++)
            {
                CodeInstruction instruction = rewritten[index];
                if (instruction.opcode != OpCodes.Ldstr
                    || !string.Equals(
                        instruction.operand as string,
                        "combat_action_targeting_swap",
                        StringComparison.Ordinal))
                {
                    continue;
                }

                rewritten.Insert(
                    index + 1,
                    new CodeInstruction(OpCodes.Call, resolver));
                matchCount++;
                index++;
            }

            if (matchCount != 1)
            {
                throw new InvalidOperationException(
                    "Expected exactly one combat targeting-swap hint anchor, found "
                    + matchCount + ".");
            }

            return rewritten;
        }
    }

    [HarmonyPatch(typeof(InputCombatTargetingUtility), "FinalizePlacement")]
    internal static class AirstrikeFinalizePlacementPatch
    {
        private static void Postfix(ActionEntity action)
        {
            if (AirstrikeRuntime.IsAirstrikeAction(action))
            {
                AirstrikeTargetingSession.EndDirectionalPreview();
            }
        }
    }

    [HarmonyPatch(typeof(InputUILinkTargetPainting), "Execute")]
    internal static class AirstrikeDirectionPreviewPatch
    {
        private static void Postfix()
        {
            AirstrikeAimPreviewSuppressionRuntime
                .RedrawSelectedAirstrikeRangeCircle();
            if (AirstrikeTargetingSession.IsPending)
            {
                AirstrikeTargetingSession.UpdatePreview();
            }
        }
    }

    [HarmonyPatch(
        typeof(InputCombatTargetingUtility),
        nameof(InputCombatTargetingUtility.Cancel))]
    internal static class AirstrikeTargetingCancelPatch
    {
        private static bool Prefix()
        {
            return !AirstrikeTargetingSession.CancelDirectionSelection();
        }
    }

    [HarmonyPatch(
        typeof(InputCombatTargetingUtility),
        nameof(InputCombatTargetingUtility.Cleanup))]
    internal static class AirstrikeTargetingCleanupPatch
    {
        private static void Prefix()
        {
            if (AirstrikeTargetingSession.IsPending
                || AirstrikeRuntime.IsAirstrikeActionSelected())
            {
                AirstrikeTargetingSession.Clear();
            }
        }
    }

    [HarmonyPatch]
    internal static class AirstrikeSaveDirectionPatch
    {
        private static MethodBase TargetMethod()
        {
            MethodInfo definition = typeof(DataManagerSave)
                .GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                .Single(method =>
                {
                    if (method.Name != "SaveContainers"
                        || !method.IsGenericMethodDefinition
                        || method.GetGenericArguments().Length != 1)
                    {
                        return false;
                    }

                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length != 3
                        || parameters[0].ParameterType != typeof(string)
                        || parameters[1].ParameterType != typeof(string)
                        || !parameters[2].ParameterType.IsGenericType
                        || parameters[2].ParameterType.GetGenericTypeDefinition()
                            != typeof(SortedDictionary<,>))
                    {
                        return false;
                    }

                    Type[] dictionaryArguments =
                        parameters[2].ParameterType.GetGenericArguments();
                    return dictionaryArguments[0] == typeof(string)
                        && dictionaryArguments[1].IsGenericParameter;
                });

            return definition.MakeGenericMethod(typeof(DataContainerSavedAction));
        }

        private static void Prefix([HarmonyArgument(1)] string subfolder)
        {
            if (string.Equals(
                subfolder,
                "CombatActions",
                StringComparison.Ordinal))
            {
                AirstrikeDirectionRegistry.WriteToCurrentSave();
            }
        }
    }

    [HarmonyPatch(typeof(CombatStrikeHelper), "ProcessFiring")]
    internal static class AirstrikeDamageSourceBridgePatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> rewritten =
                new List<CodeInstruction>(instructions);
            MethodInfo damageMethod = AccessTools.Method(
                typeof(ScheduledAttackSystem),
                nameof(ScheduledAttackSystem.AddInflictedDamageComponents),
                new[]
                {
                    typeof(EquipmentEntity),
                    typeof(CombatEntity),
                    typeof(PersistentEntity)
                });
            MethodInfo damageBridge = AccessTools.Method(
                typeof(AirstrikeStrikeContextRegistry),
                nameof(AirstrikeStrikeContextRegistry.ApplyInflictedDamageComponents));
            MethodInfo targetPositionMethod = AccessTools.Method(
                typeof(CombatEntity),
                nameof(CombatEntity.ReplaceProjectileTargetPosition),
                new[] { typeof(Vector3) });
            MethodInfo targetBridge = AccessTools.Method(
                typeof(AirstrikeProjectileTargeting),
                nameof(AirstrikeProjectileTargeting.InitializeTarget));
            MethodInfo attachMethod = AccessTools.Method(
                typeof(ScheduledAttackSystem),
                nameof(ScheduledAttackSystem.AttachTypeSpecificProjectileData),
                new[]
                {
                    typeof(CombatEntity),
                    typeof(CombatEntity),
                    typeof(EquipmentEntity),
                    typeof(DataBlockSubsystemProjectile_V2),
                    typeof(Vector3),
                    typeof(Vector3),
                    typeof(float),
                    typeof(Vector3),
                    typeof(float),
                    typeof(Vector3)
                });
            MethodInfo attachBridge = AccessTools.Method(
                typeof(AirstrikeProjectileTargeting),
                nameof(AirstrikeProjectileTargeting.AttachTypeSpecificProjectileDataWithRetargeting));

            int damageIndex = -1;
            int damageCount = 0;
            int targetIndex = -1;
            int targetCount = 0;
            int attachIndex = -1;
            int attachCount = 0;
            for (int index = 0; index < rewritten.Count; index++)
            {
                if (Equals(rewritten[index].operand, damageMethod))
                {
                    damageIndex = index;
                    damageCount++;
                }
                if (Equals(rewritten[index].operand, targetPositionMethod))
                {
                    targetIndex = index;
                    targetCount++;
                }
                if (attachMethod != null
                    && rewritten[index].opcode == OpCodes.Call
                    && Equals(rewritten[index].operand, attachMethod))
                {
                    attachIndex = index;
                    attachCount++;
                }
            }

            if (damageCount != 1
                || targetCount != 1
                || attachCount != 1
                || damageIndex < 1
                || targetIndex < 1
                || attachIndex < 1
                || targetIndex >= damageIndex
                || damageIndex >= attachIndex
                || rewritten[damageIndex - 1].opcode != OpCodes.Ldnull
                || attachMethod == null
                || damageBridge == null
                || targetBridge == null
                || attachBridge == null)
            {
                AirstrikeRuntime.SetDamageSourceBridgeAvailable(false);
                Debug.LogError(
                    "[Airstrike Caller] Failed to locate the unique projectile target, "
                    + "damage, and attachment anchors in CombatStrikeHelper.ProcessFiring; "
                    + "airstrikes are disabled.");
                return rewritten;
            }

            // Rewrite from the end of the method towards the beginning so each
            // inserted job argument cannot invalidate a previously found index.
            rewritten[attachIndex].operand = attachBridge;
            rewritten.Insert(
                attachIndex,
                new CodeInstruction(OpCodes.Ldarg_1));

            rewritten[damageIndex].operand = damageBridge;
            rewritten.Insert(
                damageIndex,
                new CodeInstruction(OpCodes.Ldarg_1));

            rewritten[targetIndex].opcode = OpCodes.Call;
            rewritten[targetIndex].operand = targetBridge;
            rewritten.Insert(
                targetIndex,
                new CodeInstruction(OpCodes.Ldarg_1));
            AirstrikeRuntime.SetDamageSourceBridgeAvailable(true);
            return rewritten;
        }
    }

    [HarmonyPatch(
        typeof(CombatStrikeHelper),
        nameof(CombatStrikeHelper.AddStrikeFromAction),
        new Type[]
        {
            typeof(string),
            typeof(int),
            typeof(float),
            typeof(Vector3),
            typeof(Vector3)
        })]
    internal static class AirstrikeJobCapacityPatch
    {
        private const int VanillaAdmissionCount = 10;

        private sealed class MaskState
        {
            internal List<CombatStrikeHelper.StrikeJob> jobs;
            internal List<CombatStrikeHelper.StrikeJob> masked;
            internal int insertIndex;
            internal bool restored;
        }

        private static bool Prepare()
        {
            bool available = AirstrikeStrikeRegistry.IsJobCapacityMaskAvailable;
            AirstrikeStrikeRegistry.SetJobCapacityPatchAvailable(available);
            if (!available)
            {
                Debug.LogError(
                    "[Airstrike Caller] The strike job list cannot be safely masked; "
                    + "20-job scheduling is disabled.");
            }
            return available;
        }

        private static void Prefix(int actionID, out MaskState __state)
        {
            __state = null;
            Vector3 ignored;
            if (!AirstrikeDirectionRegistry.TryGet(actionID, out ignored))
            {
                return;
            }

            List<CombatStrikeHelper.StrikeJob> jobs =
                AirstrikeStrikeRegistry.GetJobsForCapacityMask();
            if (jobs == null
                || jobs.Count <= VanillaAdmissionCount
                || jobs.Count >= AirstrikeStrikeRegistry.MaxConcurrentStrikeJobs)
            {
                return;
            }

            __state = new MaskState
            {
                jobs = jobs,
                insertIndex = VanillaAdmissionCount,
                masked = jobs.GetRange(
                    VanillaAdmissionCount,
                    jobs.Count - VanillaAdmissionCount)
            };
            jobs.RemoveRange(
                VanillaAdmissionCount,
                jobs.Count - VanillaAdmissionCount);
        }

        private static void Postfix(MaskState __state)
        {
            Restore(__state);
        }

        private static Exception Finalizer(Exception __exception, MaskState __state)
        {
            Restore(__state);
            return __exception;
        }

        private static void Restore(MaskState state)
        {
            if (state == null
                || state.restored
                || state.jobs == null
                || state.masked == null)
            {
                return;
            }

            state.jobs.InsertRange(
                Math.Min(state.insertIndex, state.jobs.Count),
                state.masked);
            state.restored = true;
        }
    }

    [HarmonyPatch(
        typeof(CombatStrikeHelper),
        nameof(CombatStrikeHelper.AddStrikeFromAction),
        new Type[]
        {
            typeof(string),
            typeof(int),
            typeof(float),
            typeof(Vector3),
            typeof(Vector3)
        })]
    internal static class AirstrikeVisualCapacityPatch
    {
        private const int VanillaVisualLimit = 10;
        private const int VanillaCreationCount = VanillaVisualLimit - 1;

        private sealed class MaskState
        {
            internal List<CombatStrikeHelper.StrikeJobVisualInstance> instances;
            internal List<CombatStrikeHelper.StrikeJobVisualInstance> masked;
            internal int insertIndex;
            internal bool restored;
        }

        private static bool Prepare()
        {
            bool available = AirstrikeStrikeRegistry.IsVisualCapacityMaskAvailable;
            AirstrikeStrikeRegistry.SetVisualCapacityPatchAvailable(available);
            if (!available)
            {
                Debug.LogError(
                    "[Airstrike Caller] The strike visual pool cannot be safely masked; "
                    + "20-aircraft scheduling is disabled.");
            }
            return available;
        }

        private static void Prefix(
            string blueprintKey,
            int actionID,
            out MaskState __state)
        {
            __state = null;
            Vector3 ignored;
            if (!AirstrikeDirectionRegistry.TryGet(actionID, out ignored))
            {
                return;
            }

            CombatStrikeHelper.StrikeJobVisualPool pool;
            if (!AirstrikeStrikeRegistry.TryGetVisualPoolForCapacityMask(
                    blueprintKey,
                    out pool)
                || pool == null
                || pool.instances == null
                || pool.instancesAvailable == null
                || pool.instancesAvailable.Count != 0
                || pool.instances.Count < VanillaVisualLimit
                || pool.instances.Count >= AirstrikeStrikeRegistry.MaxVisualsPerPrefab)
            {
                return;
            }

            __state = new MaskState
            {
                instances = pool.instances,
                insertIndex = VanillaCreationCount,
                masked = pool.instances.GetRange(
                    VanillaCreationCount,
                    pool.instances.Count - VanillaCreationCount)
            };
            pool.instances.RemoveRange(
                VanillaCreationCount,
                pool.instances.Count - VanillaCreationCount);
        }

        private static void Postfix(MaskState __state)
        {
            Restore(__state);
        }

        private static Exception Finalizer(Exception __exception, MaskState __state)
        {
            Restore(__state);
            return __exception;
        }

        private static void Restore(MaskState state)
        {
            if (state == null
                || state.restored
                || state.instances == null
                || state.masked == null)
            {
                return;
            }

            state.instances.InsertRange(
                Math.Min(state.insertIndex, state.instances.Count),
                state.masked);
            state.restored = true;
        }
    }

    [HarmonyPatch(typeof(ActionPlaybackSystem), nameof(ActionPlaybackSystem.OnCombatEnd))]
    internal static class AirstrikeCombatEndCleanupPatch
    {
        private static void Prefix()
        {
            AirstrikeDirectionRegistry.Clear();
            AirstrikeStrikeContextRegistry.Clear();
        }
    }

    [HarmonyPatch(
        typeof(PathUtility),
        nameof(PathUtility.GetProcessedPathDataAtTime),
        new Type[]
        {
            typeof(CombatEntity),
            typeof(float),
            typeof(Vector3),
            typeof(Vector3),
            typeof(AreaNavLinkType),
            typeof(int),
            typeof(bool),
            typeof(ActionEntity)
        },
        new ArgumentType[]
        {
            ArgumentType.Normal,
            ArgumentType.Normal,
            ArgumentType.Ref,
            ArgumentType.Ref,
            ArgumentType.Ref,
            ArgumentType.Ref,
            ArgumentType.Ref,
            ArgumentType.Normal
        })]
    internal static class AirstrikeProjectionIsolationPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> rewritten =
                new List<CodeInstruction>(instructions);
            MethodInfo disposedGetter = AccessTools.PropertyGetter(
                typeof(ActionEntity),
                "isDisposed");
            MethodInfo airstrikePredicate = AccessTools.Method(
                typeof(AirstrikeRuntime),
                nameof(AirstrikeRuntime.IsAirstrikeAction));

            int matchIndex = -1;
            int matchCount = 0;
            for (int index = 1; index + 1 < rewritten.Count; index++)
            {
                if (!Equals(rewritten[index].operand, disposedGetter)
                    || !IsLocalLoad(rewritten[index - 1].opcode)
                    || !IsBranchTrue(rewritten[index + 1].opcode))
                {
                    continue;
                }

                matchIndex = index;
                matchCount++;
            }

            if (matchCount != 1
                || matchIndex < 1
                || airstrikePredicate == null)
            {
                AirstrikeRuntime.SetProjectionIsolationAvailable(false);
                Debug.LogError(
                    "[Airstrike Caller] Failed to locate the unique PathUtility "
                    + "action eligibility guard; projection isolation was not installed.");
                return rewritten;
            }

            CodeInstruction actionLoad = rewritten[matchIndex - 1];
            CodeInstruction continueBranch = rewritten[matchIndex + 1];
            rewritten.InsertRange(
                matchIndex + 2,
                new[]
                {
                    new CodeInstruction(actionLoad.opcode, actionLoad.operand),
                    new CodeInstruction(OpCodes.Call, airstrikePredicate),
                    new CodeInstruction(
                        continueBranch.opcode,
                        continueBranch.operand)
                });

            AirstrikeRuntime.SetProjectionIsolationAvailable(true);
            return rewritten;
        }

        private static bool IsLocalLoad(OpCode opcode)
        {
            return opcode == OpCodes.Ldloc
                || opcode == OpCodes.Ldloc_S
                || opcode == OpCodes.Ldloc_0
                || opcode == OpCodes.Ldloc_1
                || opcode == OpCodes.Ldloc_2
                || opcode == OpCodes.Ldloc_3;
        }

        private static bool IsBranchTrue(OpCode opcode)
        {
            return opcode == OpCodes.Brtrue || opcode == OpCodes.Brtrue_S;
        }
    }
}
