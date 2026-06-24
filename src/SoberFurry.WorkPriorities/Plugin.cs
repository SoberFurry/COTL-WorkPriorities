using System;
using System.Security.Permissions;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using SoberFurry.WorkPriorities.Core;

#pragma warning disable CS0618
[assembly: SecurityPermission(System.Security.Permissions.SecurityAction.RequestMinimum, SkipVerification = true)]
#pragma warning restore CS0618

namespace SoberFurry.WorkPriorities;

[BepInPlugin(Guid, "SoberFurry WorkPriorities", "1.0.0")]
public sealed class Plugin : BaseUnityPlugin
{
    public const string Guid = "com.soberfurry.cultofthelamb.workpriorities";
    private const string LogPrefix = "SoberFurry.WorkPriorities";

    internal static ManualLogSource Log = null!;
    internal static PluginConfig Cfg = null!;
    internal static bool Verbose => Cfg != null && Cfg.VerboseLogging.Value;

    private Harmony _harmony = null!;

    private void Awake()
    {
        Log = Logger;
        Log.LogInfo($"[{LogPrefix}] starting v1.0.0");
        try
        {
            Cfg = new PluginConfig(base.Config);
            Localizer.Init(Log);

            _harmony = new Harmony(Guid);
            _harmony.PatchAll(typeof(Plugin).Assembly);
            Patches.PriorityCategoryPatch.ApplyAll(_harmony); // boost listed jobs' selection priority

            UnityEngine.Application.quitting += () => { try { PriorityService.Instance.Persist(); } catch { } };

            int patched = 0;
            foreach (var _ in _harmony.GetPatchedMethods()) patched++;
            Log.LogInfo($"[{LogPrefix}] loaded. Enabled={Cfg.Enabled.Value}, RespectNeeds={Cfg.RespectNeeds.Value}, " +
                        $"patchedMethods={patched}.");
        }
        catch (Exception e)
        {
            Log.LogError($"[{LogPrefix}] FATAL during Awake (mod inert, vanilla game unaffected): {e}");
        }
    }

    private void OnDestroy()
    {
        try { PriorityService.Instance.Persist(); } catch { }
        try { _harmony?.UnpatchSelf(); } catch { }
    }
}
