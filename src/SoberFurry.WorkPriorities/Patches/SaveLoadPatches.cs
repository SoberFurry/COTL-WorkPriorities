using System;
using HarmonyLib;
using SoberFurry.WorkPriorities.Core;

namespace SoberFurry.WorkPriorities.Patches;

[HarmonyPatch]
internal static class SaveLoadPatches
{
    [HarmonyPatch(typeof(SaveAndLoad), nameof(SaveAndLoad.Load), new[] { typeof(int) })]
    [HarmonyPostfix]
    private static void Load_Postfix(int saveSlot)
    {
        try { PriorityService.Instance.Load(); }
        catch (Exception e) { Plugin.Log.LogError($"Load postfix failed: {e}"); }
    }

    [HarmonyPatch(typeof(SaveAndLoad), nameof(SaveAndLoad.Save), new[] { typeof(string) })]
    [HarmonyPostfix]
    private static void Save_Postfix()
    {
        try { PriorityService.Instance.Persist(); }
        catch (Exception e) { Plugin.Log.LogError($"Save postfix failed: {e}"); }
    }
}
