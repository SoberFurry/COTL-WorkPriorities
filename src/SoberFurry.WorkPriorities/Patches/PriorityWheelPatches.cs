using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Lamb.UI.FollowerInteractionWheel;
using SoberFurry.WorkPriorities.Core;

namespace SoberFurry.WorkPriorities.Patches;

/// <summary>
/// "Priorities" entry inside the vanilla work wheel. Jobs are read from the live work commands, so all
/// currently-available jobs (and future ones) are offered with their native icons. The current manual
/// job (priority 0) is tinted blue; jobs in the priority list are tinted green.
/// </summary>
[HarmonyPatch]
internal static class PriorityWheelPatches
{
    private const int GroupBase  = 2200000;
    private const int RootGroup  = GroupBase;
    private const int SlotGroup  = GroupBase + 1;     // + slotIndex
    private const int AddGroup   = GroupBase + 1000;
    private const int OrderGroup = GroupBase + 2000;  // + slotIndex

    private const int AddJobBase = 2300000;           // + (int)taskType
    private const int SetJobBase = 2400000;           // + slot*1000 + (int)taskType
    private const int RemoveBase = 2500000;           // + slot
    private const int MoveBase   = 2600000;           // + from*100 + to
    private const int ResetCmd   = 2700000;
    private const int ClearManualCmd = 2710000;       // cancel priority 0 (manual job)
    private const int RangeLo = 2300000, RangeHi = 2799999;

    private const string Green = "#5fd35f";
    private const string Blue  = "#4db6e6";

    private static readonly MethodInfo? CloseMethod =
        AccessTools.Method(typeof(interaction_FollowerInteraction), "Close", new[] { typeof(bool), typeof(bool), typeof(bool) });
    private static readonly Type? RoleItemType = AccessTools.Inner(typeof(FollowerCommandItems), "FollowerRoleCommandItem");
    private static readonly FieldInfo? TaskTypeField =
        RoleItemType != null ? AccessTools.Field(RoleItemType, "FollowerTaskType") : null;

    private static string L(string k) => Localizer.Get(k);

    private sealed class Item : CommandItem
    {
        public string Title = "", Desc = "", Icon = "", Sub = "";
        public override string GetTitle(Follower f) => Title;
        public override string GetDescription(Follower f) => Desc;
        public override string GetIcon() => Icon;
        public override string GetSubIcon() => Sub;
    }

    /// <summary>Delegates to a vanilla work item but tints its icon (highlight current / prioritised jobs).</summary>
    private sealed class Tint : CommandItem
    {
        public CommandItem Inner = null!;
        public string Color = Green;
        private string Wrap(string icon)
        {
            if (string.IsNullOrEmpty(icon)) return icon;
            return $"<color={Color}>{icon.Replace("<sprite", "<sprite tint=1")}</color>";
        }
        public override string GetTitle(Follower f) => Inner.GetTitle(f);
        public override string GetDescription(Follower f) => Inner.GetDescription(f);
        public override string GetLockedDescription(Follower f) => Inner.GetLockedDescription(f);
        public override bool IsAvailable(Follower f) => Inner.IsAvailable(f);
        public override bool IsAvailable(InventoryItem.ITEM_TYPE t) => Inner.IsAvailable(t);
        public override string GetIcon() => Wrap(Inner.GetIcon());
        public override string GetSubIcon() => Inner.GetSubIcon();
    }

    private sealed class JobInfo { public string Icon = ""; public string Title = ""; }

    [HarmonyPatch(typeof(FollowerCommandGroups), nameof(FollowerCommandGroups.GiveWorkerCommands))]
    [HarmonyPostfix]
    private static void GiveWorkerCommands_Postfix(Follower follower, ref List<CommandItem> __result)
    {
        try
        {
            if (Plugin.Cfg == null || !Plugin.Cfg.Enabled.Value) return;
            int id = GetId(follower);
            if (id <= 0 || __result == null) return;

            var available = ReadAvailable(__result, follower);   // canonical type -> native icon/title
            if (available.Count == 0) return;

            // Colour the vanilla work items: green = in the priority list, blue = current manual job (priority 0).
            if (Plugin.Cfg.HighlightSelected.Value)
            {
                var prefs = PriorityService.Instance.Get(id);
                var manual = ManualJob(follower); // canonical type of the current override, or None
                for (int i = 0; i < __result.Count; i++)
                {
                    if (!TryCanon(__result[i], out var canon)) continue;
                    string? col = prefs.Contains(canon) ? Green
                                : (canon == manual && manual != FollowerTaskType.None) ? Blue
                                : null;
                    if (col != null)
                        __result[i] = new Tint { Inner = __result[i], Color = col,
                                                 Command = __result[i].Command, SubCommands = __result[i].SubCommands };
                }
            }

            __result.Add(new Item
            {
                Command = (FollowerCommands)RootGroup,
                Icon = "+",
                Title = L("wheel.title"),
                Desc = L("wheel.rootdesc"),
                SubCommands = BuildSlotsMenu(id, available)
            });

            // "Cancel priority 0" — clear the current manual job so the follower follows the list.
            var info0 = follower?.Brain?._directInfoAccess;
            if (info0 != null && (info0.CurrentOverrideTaskType != FollowerTaskType.None
                                  || info0.WorkerPriority != WorkerPriority.None))
            {
                __result.Add(new Item
                {
                    Command = (FollowerCommands)ClearManualCmd,
                    Icon = $"<color={Blue}>{FontImageNames.Remove}</color>",
                    Title = L("wheel.clear0"),
                    Desc = L("wheel.clear0desc")
                });
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"GiveWorkerCommands postfix failed (wheel left vanilla): {e}");
        }
    }

    // ----- discovery -----

    private static Dictionary<FollowerTaskType, JobInfo> ReadAvailable(List<CommandItem> vanilla, Follower f)
    {
        var dict = new Dictionary<FollowerTaskType, JobInfo>();
        foreach (var c in vanilla)
        {
            if (!TryCanon(c, out var canon)) continue;
            if (dict.ContainsKey(canon)) continue;
            string title; try { title = c.GetTitle(f); } catch { title = ""; }
            string icon;  try { icon = c.GetIcon(); }      catch { icon = ""; }
            dict[canon] = new JobInfo { Title = title, Icon = icon };
        }
        return dict;
    }

    private static bool TryCanon(CommandItem c, out FollowerTaskType canon)
    {
        canon = FollowerTaskType.None;
        try
        {
            if (RoleItemType != null && RoleItemType.IsInstanceOfType(c) && TaskTypeField != null)
            {
                canon = TaskGroups.Canonical((FollowerTaskType)TaskTypeField.GetValue(c));
                return canon != FollowerTaskType.None;
            }
        }
        catch { }
        return false;
    }

    private static FollowerTaskType ManualJob(Follower f)
    {
        try
        {
            var info = f?.Brain?._directInfoAccess;
            if (info != null) return TaskGroups.Canonical(info.CurrentOverrideTaskType);
        }
        catch { }
        return FollowerTaskType.None;
    }

    private static string IconFor(FollowerTaskType t, Dictionary<FollowerTaskType, JobInfo> avail)
        => avail.TryGetValue(t, out var info) && !string.IsNullOrEmpty(info.Icon) ? info.Icon : "";

    private static string TitleFor(FollowerTaskType t, Dictionary<FollowerTaskType, JobInfo> avail)
    {
        if (avail.TryGetValue(t, out var info) && !string.IsNullOrEmpty(info.Title)) return info.Title;
        return TaskGroups.LocKey.TryGetValue(t, out var key) ? L(key) : t.ToString();
    }

    // ----- menus -----

    private static List<CommandItem> BuildSlotsMenu(int id, Dictionary<FollowerTaskType, JobInfo> avail)
    {
        var list = new List<CommandItem>();
        var prefs = PriorityService.Instance.Get(id);

        for (int i = 0; i < prefs.Count; i++)
        {
            var job = prefs[i];
            list.Add(new Item
            {
                Command = (FollowerCommands)(SlotGroup + i),
                Icon = IconFor(job, avail),
                Sub = (i + 1).ToString(),
                Title = $"{i + 1}. {TitleFor(job, avail)}",
                Desc = string.Format(L("wheel.slot"), i + 1),
                SubCommands = BuildSlotActions(id, i, avail)
            });
        }

        var unused = avail.Keys.Where(t => !prefs.Contains(t)).ToList();
        if (unused.Count > 0)
            list.Add(new Item
            {
                Command = (FollowerCommands)AddGroup,
                Icon = "+",
                Sub = (prefs.Count + 1).ToString(),
                Title = string.Format(L("wheel.add"), prefs.Count + 1),
                Desc = string.Format(L("wheel.adddesc"), prefs.Count + 1),
                SubCommands = JobPicker(unused, AddJobBase, avail)
            });

        if (prefs.Count > 0)
            list.Add(new Item
            {
                Command = (FollowerCommands)ResetCmd,
                Icon = FontImageNames.Remove,
                Title = L("wheel.reset"),
                Desc = L("wheel.resetdesc")
            });
        return list;
    }

    private static List<CommandItem> BuildSlotActions(int id, int slot, Dictionary<FollowerTaskType, JobInfo> avail)
    {
        var actions = new List<CommandItem>();
        var prefs = PriorityService.Instance.Get(id);

        var replaceable = avail.Keys.Where(t => !prefs.Contains(t)).ToList();
        if (slot < prefs.Count && avail.ContainsKey(prefs[slot])) replaceable.Insert(0, prefs[slot]);
        actions.AddRange(JobPicker(replaceable, SetJobBase + slot * 1000, avail));

        actions.Add(new Item
        {
            Command = (FollowerCommands)(RemoveBase + slot),
            Icon = FontImageNames.Remove,
            Title = L("wheel.remove"),
            Desc = L("wheel.removedesc")
        });

        if (prefs.Count > 1)
            actions.Add(new Item
            {
                Command = (FollowerCommands)(OrderGroup + slot),
                Icon = FontImageNames.RightSwirly,
                Title = L("wheel.changeorder"),
                Desc = L("wheel.changeorderdesc"),
                SubCommands = OrderPicker(prefs, slot, avail)
            });
        return actions;
    }

    private static List<CommandItem> JobPicker(List<FollowerTaskType> jobs, int baseId, Dictionary<FollowerTaskType, JobInfo> avail)
    {
        var list = new List<CommandItem>();
        foreach (var t in jobs)
            list.Add(new Item
            {
                Command = (FollowerCommands)(baseId + (int)t),
                Icon = IconFor(t, avail),
                Title = TitleFor(t, avail),
                Desc = TitleFor(t, avail)
            });
        return list;
    }

    private static List<CommandItem> OrderPicker(List<FollowerTaskType> prefs, int fromSlot, Dictionary<FollowerTaskType, JobInfo> avail)
    {
        var list = new List<CommandItem>();
        for (int k = 0; k < prefs.Count; k++)
        {
            if (k == fromSlot) continue;
            var job = prefs[k];
            list.Add(new Item
            {
                Command = (FollowerCommands)(MoveBase + fromSlot * 100 + k),
                Icon = IconFor(job, avail),                       // show the job currently at this slot
                Sub = (k + 1).ToString(),
                Title = $"{k + 1}. {TitleFor(job, avail)}",
                Desc = $"{k + 1}. {TitleFor(job, avail)}"
            });
        }
        return list;
    }

    // Pin our "Priorities" entry to the first wheel slot (top-left). The wheel fills fixed prefab slots
    // in list order; its small-list sort is stable, so moving us to index 0 keeps us there.
    [HarmonyPatch(typeof(UIFollowerInteractionWheelOverlayController), "ConfigureItems")]
    [HarmonyPrefix]
    private static void ConfigureItems_Prefix(List<CommandItem> __0)
    {
        try
        {
            if (__0 == null) return;
            int idx = __0.FindIndex(c => c is Item it && (int)it.Command == RootGroup);
            if (idx > 0)
            {
                var item = __0[idx];
                __0.RemoveAt(idx);
                __0.Insert(0, item);
            }
        }
        catch { }
    }

    // ----- finalize -----

    [HarmonyPatch(typeof(interaction_FollowerInteraction), "OnFollowerCommandFinalized")]
    [HarmonyPrefix]
    private static bool OnFollowerCommandFinalized_Prefix(interaction_FollowerInteraction __instance,
        FollowerCommands[] followerCommands)
    {
        try
        {
            if (Plugin.Cfg == null || !Plugin.Cfg.Enabled.Value) return true;
            if (followerCommands == null || followerCommands.Length == 0) return true;
            int cmd = (int)followerCommands[0];
            if (cmd < RangeLo || cmd > RangeHi) return true;

            int id = GetId(__instance.follower);
            if (id <= 0) return true;
            var svc = PriorityService.Instance;

            if (cmd == ClearManualCmd) { ClearManualJob(__instance.follower); CloseWheel(__instance); return false; }

            if (cmd == ResetCmd) svc.Clear(id);
            else if (cmd >= AddJobBase && cmd < AddJobBase + 1000) svc.Add(id, (FollowerTaskType)(cmd - AddJobBase));
            else if (cmd >= SetJobBase && cmd < SetJobBase + 100000)
            {
                int rel = cmd - SetJobBase;
                svc.SetAt(id, rel / 1000, (FollowerTaskType)(rel % 1000));
            }
            else if (cmd >= RemoveBase && cmd < RemoveBase + 1000) svc.RemoveAt(id, cmd - RemoveBase);
            else if (cmd >= MoveBase && cmd < MoveBase + 100000)
            {
                int rel = cmd - MoveBase;
                svc.Move(id, rel / 100, rel % 100);
            }

            CloseWheel(__instance);
            return false;
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"OnFollowerCommandFinalized prefix failed (vanilla allowed): {e}");
            return true;
        }
    }

    private static void CloseWheel(interaction_FollowerInteraction inst)
    {
        try { CloseMethod?.Invoke(inst, new object[] { false, false, true }); }
        catch (Exception e) { Plugin.Log.LogWarning($"Could not close wheel: {e.Message}"); }
    }

    private static int GetId(Follower follower)
    {
        try { var info = follower?.Brain?._directInfoAccess; if (info != null) return info.ID; }
        catch { }
        return 0;
    }

    /// <summary>Cancel "priority 0": clear the vanilla manual job so the follower follows the list.</summary>
    private static void ClearManualJob(Follower follower)
    {
        try
        {
            var brain = follower?.Brain;
            if (brain == null) return;
            try { brain.ClearPersonalOverrideTaskProvider(); } catch { }
            var info = brain._directInfoAccess;
            if (info != null)
            {
                info.WorkerPriority = WorkerPriority.None;
                info.CurrentOverrideTaskType = FollowerTaskType.None;
            }
            try { brain.ShouldReconsiderTask = true; } catch { }
        }
        catch (Exception e) { Plugin.Log.LogWarning($"ClearManualJob failed: {e.Message}"); }
    }
}
