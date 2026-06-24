using System.Collections.Generic;

namespace SoberFurry.WorkPriorities.Core;

/// <summary>
/// Priorities are keyed by <see cref="FollowerTaskType"/> taken straight from the live work wheel, so
/// EVERY currently-available job (and any future one) can be prioritised - no hard-coded job list.
///
/// A few jobs span several task types (e.g. a Janitor does weeds/rubble/waste). <see cref="Canonical"/>
/// folds those sub-tasks onto one representative type, applied both when storing a choice and when
/// matching a running task, so picking "Janitor" prioritises all of its tasks.
/// </summary>
internal static class TaskGroups
{
    // member task type -> representative type
    private static readonly Dictionary<FollowerTaskType, FollowerTaskType> Map = Build();

    public static FollowerTaskType Canonical(FollowerTaskType t)
        => Map.TryGetValue(t, out var rep) ? rep : t;

    // representative type -> localization key (fallback display when a job isn't on the live wheel)
    public static readonly Dictionary<FollowerTaskType, string> LocKey = new()
    {
        { FollowerTaskType.Pray, "job.worship" },
        { FollowerTaskType.ChopTrees, "job.lumberjack" },
        { FollowerTaskType.MineBloodStone, "job.stoneminer" },
        { FollowerTaskType.MineRotstone, "job.rotstoneminer" },
        { FollowerTaskType.Farm, "job.farmer" },
        { FollowerTaskType.Forage, "job.forager" },
        { FollowerTaskType.Fisherman, "job.fisherman" },
        { FollowerTaskType.Cook, "job.cook" },
        { FollowerTaskType.Build, "job.builder" },
        { FollowerTaskType.Refinery, "job.refiner" },
        { FollowerTaskType.Janitor, "job.janitor" },
        { FollowerTaskType.Undertaker, "job.undertaker" },
        { FollowerTaskType.Research, "job.researcher" },
        { FollowerTaskType.Logistics, "job.logistics" },
        { FollowerTaskType.Handyman, "job.handyman" },
        { FollowerTaskType.Rancher, "job.rancher" },
        { FollowerTaskType.Medic, "job.medic" },
        { FollowerTaskType.Brew, "job.brewer" },
    };

    private static Dictionary<FollowerTaskType, FollowerTaskType> Build()
    {
        var m = new Dictionary<FollowerTaskType, FollowerTaskType>();
        void Group(FollowerTaskType rep, params FollowerTaskType[] members)
        {
            m[rep] = rep;
            foreach (var x in members) m[x] = rep;
        }
        Group(FollowerTaskType.ChopTrees, FollowerTaskType.Lumberjack, FollowerTaskType.DepositWood);
        Group(FollowerTaskType.Janitor, FollowerTaskType.ClearWeeds, FollowerTaskType.ClearRubble,
              FollowerTaskType.ClearRubbleBig, FollowerTaskType.CleanWaste);
        Group(FollowerTaskType.Pray, FollowerTaskType.PassivePray, FollowerTaskType.CollectDevotion);
        Group(FollowerTaskType.Refinery, FollowerTaskType.Blacksmith, FollowerTaskType.ResourceStation);
        Group(FollowerTaskType.Research, FollowerTaskType.Study);
        Group(FollowerTaskType.Undertaker, FollowerTaskType.BuryBody);
        return m;
    }
}
