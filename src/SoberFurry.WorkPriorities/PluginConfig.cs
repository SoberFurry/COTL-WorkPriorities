using BepInEx.Configuration;

namespace SoberFurry.WorkPriorities;

/// <summary>User-facing settings (.cfg). Sensible defaults; the mod is convenience-only.</summary>
internal sealed class PluginConfig
{
    public readonly ConfigEntry<bool> Enabled;
    public readonly ConfigEntry<bool> RespectNeeds;
    public readonly ConfigEntry<bool> HighlightSelected;
    public readonly ConfigEntry<bool> VerboseLogging;

    public PluginConfig(ConfigFile cfg)
    {
        Enabled = cfg.Bind("General", "Enabled", true,
            "Master switch for the work-priority system.");
        RespectNeeds = cfg.Bind("General", "RespectNeeds", true,
            "When true, vital needs (hunger, sleep, fleeing danger, illness) still interrupt the priority list. " +
            "When false, the list is absolute (followers may starve/exhaust themselves).");
        HighlightSelected = cfg.Bind("UI", "HighlightSelectedJob", true,
            "Tint the currently chosen job green in the radial wheel.");
        VerboseLogging = cfg.Bind("Debug", "VerboseLogging", false,
            "Extra logging for troubleshooting.");
    }
}
