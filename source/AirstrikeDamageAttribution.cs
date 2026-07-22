using System;
using HarmonyLib;
using PhantomBrigade;

namespace AirstrikeCaller
{
    internal static class AirstrikeDamageAttribution
    {
        internal static bool IsHiddenStrikePartKey(string presetKey)
        {
            return string.Equals(
                    presetKey,
                    AirstrikeRuntime.StrikePartKey,
                    StringComparison.Ordinal)
                || string.Equals(
                    presetKey,
                    AirstrikeRuntime.StrikePartKeyMissile,
                    StringComparison.Ordinal);
        }

        internal static bool TryRestoreCallerPart(CombatEntity damageEvent)
        {
            if (damageEvent == null
                || !damageEvent.hasParentPart
                || !damageEvent.hasEventSourceEntity)
            {
                return false;
            }

            EquipmentEntity hiddenStrikePart = IDUtility.GetEquipmentEntity(
                damageEvent.parentPart.equipmentID);
            if (hiddenStrikePart == null
                || !hiddenStrikePart.hasDataKeyPartPreset
                || !IsHiddenStrikePartKey(
                    hiddenStrikePart.dataKeyPartPreset.s))
            {
                return false;
            }

            CombatEntity sourceCombat = IDUtility.GetCombatEntity(
                damageEvent.eventSourceEntity.combatID);
            PersistentEntity sourcePersistent =
                IDUtility.GetLinkedPersistentEntity(sourceCombat);
            EquipmentEntity callerPart = sourcePersistent == null
                ? null
                : EquipmentUtility.GetPartInUnit(
                    sourcePersistent,
                    AirstrikeRuntime.BackSocket);
            if (callerPart == null
                || !callerPart.hasId
                || !AirstrikeRangeRestrictionRuntime.IsCallerPart(callerPart))
            {
                return false;
            }

            damageEvent.ReplaceParentPart(callerPart.id.id);
            return true;
        }
    }

    [HarmonyPatch(
        typeof(CombatEntity),
        nameof(CombatEntity.AddParentPart),
        new Type[] { typeof(int) })]
    internal static class AirstrikeDamageParentPartAttributionPatch
    {
        private static void Postfix(CombatEntity __instance)
        {
            AirstrikeDamageAttribution.TryRestoreCallerPart(__instance);
        }
    }

    [HarmonyPatch(
        typeof(CombatEntity),
        nameof(CombatEntity.AddEventSourceEntity),
        new Type[] { typeof(int) })]
    internal static class AirstrikeDamageEventSourceAttributionPatch
    {
        private static void Postfix(CombatEntity __instance)
        {
            AirstrikeDamageAttribution.TryRestoreCallerPart(__instance);
        }
    }
}
