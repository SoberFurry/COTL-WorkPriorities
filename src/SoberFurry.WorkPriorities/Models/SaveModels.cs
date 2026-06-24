using System.Collections.Generic;

namespace SoberFurry.WorkPriorities.Models;

/// <summary>Per-slot save: ordered work-priority list per follower id.</summary>
public sealed class WorkPrioritiesSave
{
    public const int CurrentSchemaVersion = 1;
    public int SchemaVersion = CurrentSchemaVersion;
    public int Revision = 0;
    public string GameSaveIdentity = "";

    /// <summary>Follower id -> ordered job names (index 0 = priority 1, highest).</summary>
    public Dictionary<string, List<string>> Followers = new();
}
