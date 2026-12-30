using Dalamud.Plugin.Ipc.Exceptions;
using DynamicBridge.Configuration;
using Glamourer.Api.Enums;
using Glamourer.Api.IpcSubscribers;

namespace DynamicBridge.IPC.Glamourer;

public class GlamourerManager : IDisposable
{
    public readonly AppearanceProvider Api = new("Glamourer", 1, new ApiVersion(Svc.PluginInterface).Invoke);
    public readonly GlamourerReflector Reflector = new();
    public readonly GlamourerCommands Commands = new();
    private readonly IDisposable OnInitialized;
    private readonly IDisposable OnDisposed;
    private readonly GetDesignListExtended ExtendedList = new(Svc.PluginInterface);
    private readonly GetDesignList DesignList = new(Svc.PluginInterface);
    private readonly GetExtendedDesignData DesignData = new(Svc.PluginInterface);
    private readonly GetStateBase64 GetState = new(Svc.PluginInterface);
    private readonly ApplyState ApplyState = new(Svc.PluginInterface);
    private readonly CanUnlock CanUnlock = new(Svc.PluginInterface);

    public GlamourerManager()
    {
        OnInitialized = Initialized.Subscriber(Svc.PluginInterface, Api.Initialized);
        OnDisposed = Disposed.Subscriber(Svc.PluginInterface, Api.Disposed);
        UpdateProvider();
    }

    private bool Migrated;
    private bool BasicList;
    private bool MissingPaths;
    private GlamourerDesignInfo[] CachedDesignInfo;
    private Dictionary<Guid, string> Names = [];
    private Dictionary<Guid, string> FullPathCache = [];
    private List<PathInfo> PathInfos;

    public void UpdateProvider()
    {
        if(Api.Update())
        {
            BasicList = false;
            MissingPaths = false;
            AutomationWarning = false;
            ResetCache();
            var selected = Selection?.Count > 0 || Fallback?.Count > 0;
            Restart(Api.Pending || selected || Changed || Reflector.AutomationDisabled);
        }
        if(!Migrated && Api.Ready && C.EnableGlamourer && GetDesigns().Length > 0)
        {
            Migrated = true;
            DynamicBridge.Migrator.DoGlamourerMigration(CachedDesignInfo);
        }
    }

    public GlamourerDesignInfo[] GetDesigns()
    {
        if(!Api.Ready)
        {
            return [];
        }
        if(CachedDesignInfo != null)
        {
            return CachedDesignInfo;
        }
        try
        {
            if(!BasicList)
            {
                try
                {
                    var designs = ExtendedList.Invoke();
                    Names = designs.ToDictionary(x => x.Key, x => x.Value.DisplayName);
                    FullPathCache = designs.ToDictionary(x => x.Key, x => x.Value.FullPath);
                }
                catch(IpcNotReadyError)
                {
                    BasicList = true;
                }
            }
            if(BasicList)
            {
                Names = DesignList.Invoke() ?? throw new InvalidOperationException("No design list returned.");
            }
            Api.ListLoaded();
            CachedDesignInfo = Names.Select(x => (x.Value, x.Key)).ToArray();
            return CachedDesignInfo;
        }
        catch(Exception e)
        {
            Api.ListFailed(e);
            return [];
        }
    }

    public void ResetCache()
    {
        CachedDesignInfo = null;
        Names = [];
        FullPathCache.Clear();
        PathInfos = null;
    }

    public List<PathInfo> GetCombinedPathes()
    {
        PathInfos ??= Utils.BuildPathes(GetDesigns().Select(x => GetFullPath(x.Identifier.ToString())).ToList());
        return PathInfos;
    }

    public string TransformName(string originalName)
    {
        if(C.GlamourerFullPath)
        {
            return GetFullPath(originalName);
        }
        GetDesigns();
        return Guid.TryParse(originalName, out var guid) && Names.TryGetValue(guid, out var name) ? name : originalName;
    }

    public string GetFullPath(string originalName)
    {
        GetDesigns();
        if(!Guid.TryParse(originalName, out var guid))
        {
            var resolved = Resolve(originalName);
            if(!resolved.HasValue)
            {
                return originalName;
            }
            guid = resolved.Value;
        }
        if(!Names.TryGetValue(guid, out var name))
        {
            return originalName;
        }
        if(BasicList && !MissingPaths && !FullPathCache.ContainsKey(guid))
        {
            try
            {
                FullPathCache[guid] = DesignData.Invoke(guid).FullPath;
            }
            catch(Exception e)
            {
                MissingPaths = true;
                PluginLog.Warning($"Glamourer paths unavailable. {e.Message}");
            }
        }
        return FullPathCache.TryGetValue(guid, out var path) && !string.IsNullOrEmpty(path) ? path : name;
    }

    public Guid? Resolve(string value)
    {
        if(!Api.Ready || string.IsNullOrEmpty(value))
        {
            return null;
        }
        if(Guid.TryParse(value, out var guid))
        {
            return Names.ContainsKey(guid) ? guid : null;
        }
        var matches = Names.Where(x => x.Value == value).Take(2).ToArray();
        return matches.Length == 1 ? matches[0].Key : null;
    }

    private List<string> Selection;
    private List<string> Fallback;
    private List<Guid> Layers;
    private int Layer;
    private bool Prepared;
    private bool Changed;
    private string MyOldDesign;
    private bool AutomationWarning;

    public void Select(List<string> selection, List<string> fallback)
    {
        var canceled = !Changed && (Selection?.Count > 0 || Fallback?.Count > 0);
        if(!Changed)
        {
            MyOldDesign = null;
        }
        Selection = selection;
        Fallback = fallback;
        Api.Refresh();
        ResetCache();
        var skipReset = canceled && C.GlamNoRuleBehaviour == GlamourerNoRuleBehavior.StoreRestore && selection?.Count == 0 && fallback?.Count == 0;
        Restart((Selection != null && !skipReset) || Changed || Reflector.AutomationDisabled);
    }

    public void ReapplyAfterRedraw()
    {
        if(Layer > 0)
        {
            Restart(true);
        }
    }

    private void Restart(bool pending)
    {
        Layers = null;
        Layer = 0;
        Prepared = false;
        Api.Start(pending);
    }

    private void ResolveLayers()
    {
        if(Selection == null || (Selection.Count == 0 && Fallback.Count == 0))
        {
            Layers = [];
            return;
        }
        GetDesigns();
        if(!Api.Ready)
        {
            return;
        }
        Layers = [];
        AddLayers(Selection);
        if(Layers.Count == 0)
        {
            AddLayers(Fallback);
        }
        if(Layers.Count == 0 && !Changed)
        {
            ManageAutomation(false);
            Api.Fail("No selected design could be resolved. Appearance unchanged.", false);
        }

        void AddLayers(List<string> entries)
        {
            foreach(var name in entries)
            {
                var guid = Resolve(name);
                if(guid.HasValue)
                {
                    Layers.Add(guid.Value);
                }
                else
                {
                    PluginLog.Warning($"Glamourer design missing or ambiguous - {name}");
                }
            }
        }
    }

    private bool CanChange()
    {
        try
        {
            var result = CanUnlock.Invoke(0, 0, out var locked, out _);
            if(result == GlamourerApiEc.Success && !locked)
            {
                return true;
            }
            Api.Fail(locked ? "The player's appearance is locked." : $"Player unavailable ({result}).");
        }
        catch(IpcNotReadyError)
        {
            return TryCapture(out _);
        }
        return false;
    }

    private bool TryCapture(out string data)
    {
        var (result, state) = GetState.Invoke(0);
        if(result == GlamourerApiEc.Success && !string.IsNullOrWhiteSpace(state))
        {
            data = state;
            return true;
        }
        data = null;
        Api.Fail($"Could not save the player's appearance ({result}).");
        return false;
    }

    public bool Prepare()
    {
        if(!Api.Ready)
        {
            return true;
        }
        try
        {
            if(Api.CanRun && Layers == null)
            {
                ResolveLayers();
            }
            if(!Changed && Layers?.Count > 0 && C.GlamNoRuleBehaviour == GlamourerNoRuleBehavior.StoreRestore && MyOldDesign == null)
            {
                return Api.CanRun && TryCapture(out MyOldDesign);
            }
            return true;
        }
        catch(Exception e)
        {
            Api.Fail($"Could not prepare the appearance. {e.Message}");
            return false;
        }
    }

    private void ManageAutomation(bool disable)
    {
        if(!Reflector.ManageAutomation(disable) && !AutomationWarning)
        {
            AutomationWarning = true;
            DuoLog.Warning("Could not manage Glamourer automation sets for this character. Check the Automation tab in Glamourer.");
        }
    }

    public void Update(bool immediate = false)
    {
        if(!Prepare() || !Api.CanRun || Layers == null)
        {
            return;
        }
        try
        {
            if(Layers.Count == 0)
            {
                ManageAutomation(false);
                if(Selection == null && !Changed && MyOldDesign == null)
                {
                    Api.Complete();
                    return;
                }
            }
            if(!CanChange())
            {
                return;
            }
            if(Layers.Count == 0)
            {
                Restore(immediate);
            }
            else
            {
                if(!Prepared)
                {
                    ManageAutomation(C.ManageGlamourerAutomation);
                    Prepared = true;
                    if(C.RevertGlamourerBeforeApply)
                    {
                        Changed |= Dispatch(Commands.Revert());
                        return;
                    }
                }
                if(Dispatch(Commands.ApplyByGuid(Layers[Layer])))
                {
                    Changed = true;
                    if(++Layer == Layers.Count)
                    {
                        Api.Complete();
                    }
                }
            }
        }
        catch(Exception e)
        {
            var restoring = Layers.Count == 0 && MyOldDesign != null;
            Api.Fail($"Appearance update failed. {e.Message}", restoring);
            if(!Changed)
            {
                ManageAutomation(false);
            }
        }
    }

    private bool Dispatch(bool accepted)
    {
        if(!accepted)
        {
            Api.Fail("Glamourer rejected the command.", false);
            if(!Changed)
            {
                ManageAutomation(false);
            }
        }
        return accepted;
    }

    private void Restore(bool immediate)
    {
        if(C.GlamNoRuleBehaviour == GlamourerNoRuleBehavior.StoreRestore && MyOldDesign != null)
        {
            var result = ApplyState.Invoke(MyOldDesign, 0);
            if(result != GlamourerApiEc.Success)
            {
                Api.Fail($"Could not restore the saved appearance ({result}).");
                return;
            }
        }
        else if(C.GlamNoRuleBehaviour == GlamourerNoRuleBehavior.RevertToAutomation)
        {
            if(C.RevertBeforeAutomationRestore && !Prepared)
            {
                if(!Dispatch(Commands.Revert()))
                {
                    return;
                }
                Prepared = true;
                if(!immediate)
                {
                    return;
                }
            }
            if(!Dispatch(Commands.RevertToAutomation()))
            {
                return;
            }
        }
        else if(!Dispatch(Commands.Revert()))
        {
            return;
        }
        MyOldDesign = null;
        Changed = false;
        Api.Complete();
    }

    public void SetAutomationManagement(bool enabled)
    {
        if(!enabled || (Changed && Layers?.Count > 0))
        {
            ManageAutomation(enabled);
        }
    }

    public void EndSession()
    {
        ManageAutomation(false);
        if(Changed)
        {
            DuoLog.Warning("Could not restore the previous Glamourer appearance before the character session ended.");
        }
        if(Reflector.AutomationDisabled)
        {
            DuoLog.Warning("Could not restore all paused Glamourer automation sets. Check the Automation tab in Glamourer.");
        }
        Reflector.EndSession();
        Changed = false;
        MyOldDesign = null;
        Select(null, null);
    }

    public void Dispose()
    {
        OnInitialized.Dispose();
        OnDisposed.Dispose();
    }
}
