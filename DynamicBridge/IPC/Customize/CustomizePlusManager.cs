using DynamicBridge.Configuration;
using ECommons.ChatMethods;
using ECommons.EzIpcManager;

namespace DynamicBridge.IPC.Customize;
public class CustomizePlusManager
{
    public bool WasSet = false;
    public List<Guid> SavedProfileID = null;
    public Guid LastEnabledProfileID = Guid.Empty;
    public CustomizePlusReflector Reflector;

    [EzIPC("Profile.GetList")] private Func<IList<IPCProfileDataTuple>> GetProfileList;
    [EzIPC("Profile.EnableByUniqueId", wrapper: SafeWrapper.None)] private Func<Guid, int> EnableProfileByUniqueId;
    [EzIPC("Profile.DisableByUniqueId", wrapper: SafeWrapper.None)] private Func<Guid, int> DisableProfileByUniqueId;

    public CustomizePlusManager()
    {
        Reflector = new();
        EzIPC.Init(this, "CustomizePlus", SafeWrapper.AnyException);
    }

    private List<PathInfo> PathInfos = null;
    public List<PathInfo> GetCombinedPathes()
    {
        PathInfos ??= Utils.BuildPathes(GetRawPathes());
        return PathInfos;
    }

    public List<string> GetRawPathes()
    {
        var ret = new List<string>();
        try
        {
            foreach(var x in GetProfiles())
            {
                var path = x.VirtualPath;
                if(path != null)
                {
                    ret.Add(path);
                }
            }
        }
        catch(Exception e)
        {
            e.LogInternal();
        }
        return ret;
    }

    private IList<IPCProfileDataTuple> Cache = null;
    public IEnumerable<IPCProfileDataTuple> GetProfiles(IEnumerable<string> chara = null)
    {
        Cache ??= GetProfileList();
        var charaSenders = chara?.Where(x => !string.IsNullOrEmpty(x)).Select(x => Sender.TryParse(x, out var s) ? s : default).Where(x => !string.IsNullOrEmpty(x.Name)).ToArray();
        foreach(var x in (Cache ?? []))
        {
            if(charaSenders == null || charaSenders.Any(c => x.Characters.Any(p => p.Name == c.Name && p.WorldId.ToUInt().EqualsAny(c.HomeWorld, ushort.MaxValue))))
            {
                yield return x;
            }
        }
    }

    public void ResetCache()
    {
        Cache = null;
        PathInfos = null;
        TransformNameCache.Clear();
        FullPathCache.Clear();
    }

    public void SetProfile(string profileGuidStr, string charName)
    {
        try
        {
            if(!Guid.TryParse(profileGuidStr, out var guid) || string.IsNullOrEmpty(charName) || !Sender.TryParse(charName, out var chara))
            {
                return;
            }
            ResetCache();
            if(!GetProfiles().TryGetFirst(x => x.UniqueId == guid, out var profile))
            {
                return;
            }
            bool Matches((string Name, ushort WorldId, byte CharacterType, ushort CharacterSubType) x) => x.Name == chara.Name && x.WorldId.ToUInt().EqualsAny(ushort.MaxValue, chara.HomeWorld);
            var types = profile.Characters.Where(Matches).Select(x => x.CharacterType).ToHashSet();
            if(types.Count == 0)
            {
                return;
            }
            bool SameTarget(IPCProfileDataTuple x) => x.Characters.Any(c => Matches(c) && types.Contains(c.CharacterType));
            if(WasSet && !GetProfiles().Any(x => x.UniqueId == LastEnabledProfileID && SameTarget(x)))
            {
                RestoreState();
            }
            var enabled = GetProfiles().Where(x => x.IsEnabled && SameTarget(x)).Select(x => x.UniqueId).ToList();
            if(!enabled.Contains(guid) && !SetEnabled(guid, true))
            {
                return;
            }
            if(!WasSet)
            {
                SavedProfileID = enabled;
            }
            LastEnabledProfileID = guid;
            WasSet = true;
            foreach(var id in enabled)
            {
                if(id != guid)
                {
                    SetEnabled(id, false);
                }
            }
            ResetCache();
        }
        catch(Exception e)
        {
            e.Log();
        }
    }

    private bool SetEnabled(Guid id, bool enabled)
    {
        try
        {
            var result = enabled ? EnableProfileByUniqueId(id) : DisableProfileByUniqueId(id);
            if(result == 0)
            {
                return true;
            }
            PluginLog.Warning($"Could not {(enabled ? "enable" : "disable")} Customize+ profile {id} ({result}).");
        }
        catch(Exception e)
        {
            e.LogWarning();
        }
        return false;
    }

    public void RestoreState()
    {
        if(!WasSet)
        {
            return;
        }
        if(!SavedProfileID.Contains(LastEnabledProfileID))
        {
            SetEnabled(LastEnabledProfileID, false);
        }
        foreach(var id in SavedProfileID)
        {
            if(id != LastEnabledProfileID)
            {
                SetEnabled(id, true);
            }
        }
        ClearState();
    }

    public void ClearState()
    {
        SavedProfileID = null;
        LastEnabledProfileID = Guid.Empty;
        WasSet = false;
        ResetCache();
    }

    private Dictionary<string, string> TransformNameCache = [];
    public string TransformName(string originalName)
    {
        if(TransformNameCache.TryGetValue(originalName, out var ret))
        {
            return ret;
        }
        if(Guid.TryParse(originalName, out var guid))
        {
            if(GetProfiles().TryGetFirst(x => x.UniqueId == guid, out var entry))
            {
                if(C.GlamourerFullPath)
                {
                    return CacheAndReturn(entry.VirtualPath);
                }
                return CacheAndReturn(entry.Name);
            }
        }
        return CacheAndReturn(originalName);

        string CacheAndReturn(string name)
        {
            TransformNameCache[originalName] = name;
            return TransformNameCache[originalName];
        }
    }

    private Dictionary<string, string> FullPathCache = [];
    public string GetFullPath(string originalName)
    {
        if(FullPathCache.TryGetValue(originalName, out var ret))
        {
            return ret;
        }
        if(Guid.TryParse(originalName, out var guid))
        {
            if(GetProfiles().TryGetFirst(x => x.UniqueId == guid, out var entry))
            {
                return CacheAndReturn(entry.VirtualPath);
            }
        }
        return CacheAndReturn(originalName);

        string CacheAndReturn(string name)
        {
            FullPathCache[originalName] = name;
            return FullPathCache[originalName];
        }
    }
}
