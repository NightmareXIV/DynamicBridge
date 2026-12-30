using DynamicBridge.Configuration;
using Penumbra.Api.Enums;
using Penumbra.Api.IpcSubscribers;

namespace DynamicBridge.IPC.Penumbra;

public readonly record struct PenumbraAssignment(SpecialPenumbraAssignment Type, string Name);

public class PenumbraManager : IDisposable
{
    public readonly AppearanceProvider Api = new("Penumbra", 5, new ApiVersion(Svc.PluginInterface).Invoke);
    private readonly IDisposable OnInitialized;
    private readonly IDisposable OnDisposed;
    private readonly IDisposable OnRedrawn;
    private readonly GetCollections GetCollections = new(Svc.PluginInterface);
    private readonly GetCollectionForObject GetCollection = new(Svc.PluginInterface);
    private readonly SetCollectionForObject SetCollection = new(Svc.PluginInterface);
    private readonly RedrawObject Redraw = new(Svc.PluginInterface);
    private Dictionary<Guid, string> Collections;
    private PenumbraAssignment? Selection;
    private (Guid? Original, Guid? Applied)? Assignment;
    private volatile nint RedrawActor;
    private long RedrawDeadline;

    public PenumbraManager()
    {
        OnInitialized = Initialized.Subscriber(Svc.PluginInterface, Api.Initialized);
        OnDisposed = Disposed.Subscriber(Svc.PluginInterface, Api.Disposed);
        OnRedrawn = GameObjectRedrawn.Subscriber(Svc.PluginInterface, OnRedraw);
        UpdateProvider();
    }

    public void UpdateProvider()
    {
        if(Api.Update())
        {
            RedrawActor = 0;
            ResetCache();
            Api.Start(Selection.HasValue || Assignment.HasValue);
        }
    }

    public void ResetCache() => Collections = null;

    private bool LoadCollections()
    {
        if(!Api.Ready)
        {
            return false;
        }
        try
        {
            if(Collections == null)
            {
                Collections = GetCollections.Invoke() ?? throw new InvalidOperationException("No collection list returned.");
                Api.ListLoaded();
            }
            return true;
        }
        catch(Exception e)
        {
            Api.ListFailed(e);
            return false;
        }
    }

    public IEnumerable<KeyValuePair<Guid, string>> GetCollectionEntries() => LoadCollections() ? Collections.Where(x => x.Key != Guid.Empty) : [];

    public Guid? GetGuidForCollection(string name)
    {
        if(string.IsNullOrEmpty(name) || !LoadCollections())
        {
            return null;
        }
        var matches = Collections.Where(x => x.Key != Guid.Empty && string.Equals(name, x.Value, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if(matches.Length > 0)
        {
            return matches.Length == 1 ? matches[0].Key : null;
        }
        if(Guid.TryParse(name, out var guid))
        {
            return guid != Guid.Empty && Collections.ContainsKey(guid) ? guid : null;
        }
        if(name.Length >= 8)
        {
            var ids = Collections.Keys.Where(x => x != Guid.Empty && x.ToString().StartsWith(name, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if(ids.Length == 1)
            {
                return ids[0];
            }
        }
        return null;
    }

    public void Select(PenumbraAssignment? selection)
    {
        Selection = selection;
        Api.Refresh();
        ResetCache();
        Api.Start(Selection.HasValue || Assignment.HasValue);
    }

    public bool Restoring => !Selection.HasValue && Assignment.HasValue;

    public bool Update()
    {
        if(!Api.CanRun)
        {
            return false;
        }
        Guid? target;
        if(Selection.HasValue)
        {
            switch(Selection.Value.Type)
            {
                case SpecialPenumbraAssignment.Remove_Individual_Assignment:
                    target = null;
                    break;
                case SpecialPenumbraAssignment.Use_No_Mods:
                    target = Guid.Empty;
                    break;
                case SpecialPenumbraAssignment.Use_Named_Collection:
                    target = GetGuidForCollection(Selection.Value.Name);
                    if(!target.HasValue)
                    {
                        if(Api.Ready)
                        {
                            Api.Fail($"Collection missing or ambiguous - {Selection.Value.Name}. Assignment unchanged.", false);
                            Notify.Warning(Api.Error);
                        }
                        return false;
                    }
                    break;
                default:
                    Api.Fail("Unknown collection assignment type.", false);
                    return false;
            }
        }
        else
        {
            target = Assignment.Value.Original;
        }

        try
        {
            var current = GetCollection.Invoke(0);
            if(!current.ObjectValid)
            {
                Api.Fail("Player unavailable for collection assignment.");
                return false;
            }
            Guid? individual = current.IndividualSet ? current.EffectiveCollection.Id : null;
            if(Assignment.HasValue && individual != Assignment.Value.Applied)
            {
                Assignment = null;
                Selection = null;
                Api.Fail("Individual assignment changed externally. Leaving it untouched.", false);
                return false;
            }
            if(individual == target)
            {
                Api.Complete();
                return false;
            }
            var (result, old) = SetCollection.Invoke(0, target, true, true);
            if(result == PenumbraApiEc.NothingChanged)
            {
                Api.Complete();
                return false;
            }
            if(result != PenumbraApiEc.Success)
            {
                Api.Fail($"Could not {(Selection.HasValue ? "set" : "restore")} individual assignment ({result}).");
                return false;
            }
            var original = Assignment.HasValue ? Assignment.Value.Original : old?.Id;
            Assignment = target == original ? null : (original, target);
            Api.Complete();
        }
        catch(Exception e)
        {
            Api.Fail($"Collection assignment failed. {e.Message}");
            return false;
        }

        try
        {
            RedrawActor = Svc.Objects.LocalPlayer.Address;
            RedrawDeadline = Environment.TickCount64 + 3000;
            Redraw.Invoke(0);
        }
        catch(Exception e)
        {
            RedrawActor = 0;
            Api.Fail($"Redraw request failed. {e.Message}", false);
        }
        return true;
    }

    private void OnRedraw(nint address, int index)
    {
        if(index == 0 && address == RedrawActor)
        {
            RedrawActor = 0;
        }
    }

    public bool WaitingForRedraw()
    {
        if(RedrawActor == 0)
        {
            return false;
        }
        if(Environment.TickCount64 < RedrawDeadline)
        {
            return true;
        }
        RedrawActor = 0;
        PluginLog.Warning("Penumbra redraw timed out. Rechecking the local player before applying designs.");
        return true;
    }

    public void EndSession()
    {
        if(Assignment.HasValue)
        {
            var original = Assignment.Value.Original?.ToString() ?? "no individual assignment";
            DuoLog.Warning($"Could not restore the previous Penumbra assignment ({original}).");
        }
        Assignment = null;
        RedrawActor = 0;
        Select(null);
    }

    public void Dispose()
    {
        OnRedrawn.Dispose();
        OnInitialized.Dispose();
        OnDisposed.Dispose();
    }
}
