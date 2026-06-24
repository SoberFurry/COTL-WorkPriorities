using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using SoberFurry.WorkPriorities.Models;
using UnityEngine;

namespace SoberFurry.WorkPriorities.Core;

/// <summary>
/// Authority for per-follower work-priority lists. Index 0 = priority 1 (highest). Entries are
/// canonical <see cref="FollowerTaskType"/> values, unique within a list. Persisted per save slot.
/// </summary>
internal sealed class PriorityService
{
    public static readonly PriorityService Instance = new();

    private static readonly JsonSerializerSettings JsonSettings = new()
    {
        Formatting = Formatting.Indented,
        NullValueHandling = NullValueHandling.Ignore
    };

    private WorkPrioritiesSave _data = new();
    private readonly HashSet<int> _ids = new(); // ids that have a list (no-alloc hot-path check)
    private int _slot = -1;

    /// <summary>Cheap check used by the hot priority-category hook before allocating.</summary>
    public bool HasList(int id) => _ids.Contains(id);

    private void RebuildIds()
    {
        _ids.Clear();
        foreach (var k in _data.Followers.Keys)
            if (int.TryParse(k, out var n)) _ids.Add(n);
    }

    private string SavesDir => Path.Combine(Application.persistentDataPath, "saves");
    private string FileFor(int slot) => Path.Combine(SavesDir, $"SoberFurry.WorkPriorities.slot{slot}.json");
    private string BakFor(int slot) => FileFor(slot) + ".bak";
    private string TmpFor(int slot) => FileFor(slot) + ".tmp";

    private static int Slot { get { try { return SaveAndLoad.SAVE_SLOT; } catch { return 0; } } }

    // ----- queries -----

    public List<FollowerTaskType> Get(int id)
    {
        var result = new List<FollowerTaskType>();
        if (_data.Followers.TryGetValue(id.ToString(), out var names))
            foreach (var n in names)
                if (Enum.TryParse<FollowerTaskType>(n, out var t)) result.Add(TaskGroups.Canonical(t));
        return result;
    }

    public bool Contains(int id, FollowerTaskType job) => Get(id).Contains(TaskGroups.Canonical(job));

    public int PriorityOf(int id, FollowerTaskType job)
    {
        int idx = Get(id).IndexOf(TaskGroups.Canonical(job));
        return idx < 0 ? 0 : idx + 1;
    }

    // ----- mutations (all persist) -----

    public bool Add(int id, FollowerTaskType job)
    {
        job = TaskGroups.Canonical(job);
        var list = Get(id);
        if (list.Contains(job)) return false;
        list.Add(job);
        Store(id, list);
        return true;
    }

    public bool RemoveAt(int id, int index)
    {
        var list = Get(id);
        if (index < 0 || index >= list.Count) return false;
        list.RemoveAt(index);
        Store(id, list);
        return true;
    }

    public bool Move(int id, int fromIndex, int toIndex)
    {
        var list = Get(id);
        if (fromIndex < 0 || fromIndex >= list.Count) return false;
        if (toIndex < 0) toIndex = 0;
        if (toIndex >= list.Count) toIndex = list.Count - 1;
        if (fromIndex == toIndex) return false;
        var job = list[fromIndex];
        list.RemoveAt(fromIndex);
        list.Insert(toIndex, job);
        Store(id, list);
        return true;
    }

    public bool SetAt(int id, int index, FollowerTaskType job)
    {
        job = TaskGroups.Canonical(job);
        var list = Get(id);
        list.Remove(job);
        if (index < 0) index = 0;
        if (index > list.Count) index = list.Count;
        list.Insert(index, job);
        Store(id, list);
        return true;
    }

    public void Clear(int id)
    {
        _ids.Remove(id);
        if (_data.Followers.Remove(id.ToString())) Persist();
    }

    private void Store(int id, List<FollowerTaskType> list)
    {
        if (list.Count == 0) { _data.Followers.Remove(id.ToString()); _ids.Remove(id); }
        else { _data.Followers[id.ToString()] = list.Select(j => j.ToString()).ToList(); _ids.Add(id); }
        Persist();
    }

    // ----- persistence -----

    public void Load()
    {
        try
        {
            _slot = Slot;
            Directory.CreateDirectory(SavesDir);
            string path = FileFor(_slot);
            if (!File.Exists(path) && File.Exists(BakFor(_slot))) path = BakFor(_slot);
            if (File.Exists(path))
            {
                var data = JsonConvert.DeserializeObject<WorkPrioritiesSave>(File.ReadAllText(path), JsonSettings);
                _data = data ?? new WorkPrioritiesSave { GameSaveIdentity = _slot.ToString() };
            }
            else _data = new WorkPrioritiesSave { GameSaveIdentity = _slot.ToString() };
            RebuildIds();
            Plugin.Log.LogInfo($"Work priorities loaded for slot {_slot}: {_data.Followers.Count} followers.");
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Load failed: {e}");
            _data = new WorkPrioritiesSave();
            _ids.Clear();
        }
    }

    public void Persist()
    {
        try
        {
            int slot = _slot >= 0 ? _slot : Slot;
            Directory.CreateDirectory(SavesDir);
            _data.Revision++;
            string tmp = TmpFor(slot);
            File.WriteAllText(tmp, JsonConvert.SerializeObject(_data, JsonSettings));
            string path = FileFor(slot);
            if (File.Exists(path))
            {
                try { if (File.Exists(BakFor(slot))) File.Delete(BakFor(slot)); File.Copy(path, BakFor(slot)); } catch { }
                try { File.Replace(tmp, path, null); }
                catch { if (File.Exists(path)) File.Delete(path); File.Move(tmp, path); }
            }
            else File.Move(tmp, path);
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Persist failed: {e}");
        }
    }
}
