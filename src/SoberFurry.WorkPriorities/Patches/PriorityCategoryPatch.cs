using System;
using System.Reflection;
using HarmonyLib;
using SoberFurry.WorkPriorities.Core;

namespace SoberFurry.WorkPriorities.Patches;

/// <summary>
/// The engine. The game chooses a follower's work by walking PriorityCategory tiers and, inside the
/// claim loop, asking each task <c>GetPriorityCategory(role, workerPriority, brain)</c>. We postfix that
/// virtual method on EVERY FollowerTask subclass (so it fires even though ClaimNextAvailableTask itself
/// gets inlined on Mono) and, for a follower that has a custom list, boost the category of its listed
/// jobs by rank: priority 1 -> ExtremelyUrgent(0), 2 -> 1, ... capped at 4. Jobs not in the list (and
/// all needs/eat/sleep tasks) are left exactly as vanilla, so survival is never affected.
/// </summary>
internal static class PriorityCategoryPatch
{
    public static void ApplyAll(Harmony harmony)
    {
        int patched = 0;
        var postfix = new HarmonyMethod(AccessTools.Method(typeof(PriorityCategoryPatch), nameof(Postfix)));
        var sig = new[] { typeof(FollowerRole), typeof(WorkerPriority), typeof(FollowerBrain) };
        try
        {
            foreach (var t in typeof(FollowerTask).Assembly.GetTypes())
            {
                if (!typeof(FollowerTask).IsAssignableFrom(t)) continue;
                var m = t.GetMethod("GetPriorityCategory",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly,
                    null, sig, null);
                if (m == null || m.IsAbstract || m.GetMethodBody() == null) continue;
                try { harmony.Patch(m, postfix: postfix); patched++; }
                catch (Exception e) { if (Plugin.Verbose) Plugin.Log.LogWarning($"[Prio] skip {t.Name}: {e.Message}"); }
            }
        }
        catch (Exception e) { Plugin.Log.LogError($"[Prio] ApplyAll failed: {e}"); }
        Plugin.Log.LogInfo($"[Prio] priority-category patch applied to {patched} task type(s).");
    }

    private static void Postfix(FollowerTask __instance, FollowerBrain brain, ref PriorityCategory __result)
    {
        try
        {
            if (Plugin.Cfg == null || !Plugin.Cfg.Enabled.Value || brain == null) return;
            var info = brain.Info;
            if (info == null || !PriorityService.Instance.HasList(info.ID)) return;

            int rank = PriorityService.Instance.Get(info.ID).IndexOf(TaskGroups.Canonical(__instance.Type));
            if (rank < 0) return;                                   // not a listed job -> leave vanilla

            var boosted = (PriorityCategory)Math.Min(rank, 4);      // 0 = most urgent
            if (Plugin.Verbose && boosted != __result)
                Plugin.Log.LogInfo($"[Prio] id={info.ID} task={__instance.Type} rank={rank} {__result}->{boosted}");
            __result = boosted;
        }
        catch { }
    }
}
