using HarmonyLib;
using PhantomBrigade.Mods;
using UnityEngine;

namespace AirstrikeCaller
{
    public sealed class AirstrikeCallerMod : ModLink
    {
        public override void OnLoad(Harmony harmonyInstance)
        {
            AirstrikeDirectionRegistry.Clear();
            AirstrikeStrikeContextRegistry.Clear();
            AirstrikeTargetingSession.ResetForModLoad();
            base.OnLoad(harmonyInstance);

            if (!AirstrikeStrikeRegistry.IsBindingAvailable)
            {
                Debug.LogError(
                    "[Airstrike Caller] The Phantom Brigade strike registry layout is unsupported. "
                    + "Airstrikes will fail closed instead of creating untracked strike jobs.");
                return;
            }

            if (!AirstrikeStrikeRegistry.IsCapacityPatchAvailable)
            {
                Debug.LogError(
                    "[Airstrike Caller] The strike job or aircraft visual pool limit patch "
                    + "was not installed. Airstrikes are disabled to avoid partial scheduling.");
                return;
            }

            if (!AirstrikeRuntime.IsProjectionIsolationAvailable)
            {
                Debug.LogError(
                    "[Airstrike Caller] The Phantom Brigade projection filter layout is unsupported. "
                    + "Airstrikes will fail closed instead of corrupting projected unit facing.");
                return;
            }

            if (!AirstrikeRuntime.IsDamageSourceBridgeAvailable)
            {
                Debug.LogError(
                    "[Airstrike Caller] The Phantom Brigade strike damage source layout is unsupported. "
                    + "Airstrikes will fail closed instead of using unscaled level-one damage.");
                return;
            }

            if (!AirstrikeTargetingSession.IsBindingAvailable)
            {
                Debug.LogError(
                    "[Airstrike Caller] The Phantom Brigade targeting finalizer is unavailable. "
                    + "Two-point unit targeting is disabled.");
                return;
            }

            Debug.Log(
                "[Airstrike Caller] Two-point unit/location targeting, outdoor validation, "
                + "nearest per-projectile hostile missile retargeting, friendly projectile "
                + "ownership and aircraft livery, native missile and backpack pilot "
                + "damage bonuses, caller-part subsystem bonuses, native critical and "
                + "outgoing-hit attribution, projection "
                + "isolation, 20 concurrent jobs, pooled visual recovery, and bounded "
                + "in-flight weapon caching loaded.");
        }
    }
}
