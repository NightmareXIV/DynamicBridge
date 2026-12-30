using ECommons.Reflection;
using System.Collections;
using System.IO;
using System.Runtime.Loader;

namespace DynamicBridge.IPC.Glamourer;

public class GlamourerReflector
{
    private static object GetService(string type)
    {
        return DalamudReflector.TryGetDalamudPlugin("Glamourer", out var plugin, out var context, true, true) ? ResolveService(plugin, context, type) : null;
    }

    private static object ResolveService(object plugin, AssemblyLoadContext context, string type)
    {
        var services = plugin.GetFoP("_services") ?? plugin.GetFoP("Services");
        if(services == null || context == null || false.Equals(services.GetFoP("InScope")))
        {
            return null;
        }
        return services.Call(context.Assemblies, "GetService", [type], []);
    }

    private readonly List<WeakReference<object>> ManagedSets = [];
    private FileInfo AutomationFile;
    public bool AutomationDisabled => ManagedSets.Count > 0;

    public bool ManageAutomation(bool disable)
    {
        if(!disable && !AutomationDisabled)
        {
            return true;
        }
        try
        {
            if(GetService("Glamourer.Automation.AutoDesignManager") is IEnumerable manager)
            {
                if(!disable)
                {
                    return RestoreAutomation(manager);
                }
                var global = GetAutomationGlobalState();
                if(global != true)
                {
                    return global == false;
                }
                var player = Svc.Objects.LocalPlayer;
                return player != null && PauseAutomation(manager, player.Name.TextValue, player.HomeWorld.RowId);
            }
        }
        catch(Exception e)
        {
            e.LogWarning();
        }
        return false;
    }

    private bool PauseAutomation(IEnumerable manager, string name, uint homeWorld)
    {
        if(string.IsNullOrEmpty(name) || homeWorld == 0 || homeWorld >= ushort.MaxValue)
        {
            return false;
        }
        var sets = manager.Cast<object>().Where(x => true.Equals(x.GetFoP("Enabled")) && Matches(x)).ToList();
        if(sets.Count == 0)
        {
            return true;
        }
        var update = manager.GetType().GetMethod("UpdateEnabled", Type.EmptyTypes);
        if(update == null || !(manager.GetFoP("EnabledSets") is IDictionary))
        {
            return false;
        }
        ManagedSets.RemoveAll(x => !x.TryGetTarget(out var set) || true.Equals(set.GetFoP("Enabled")));
        if(!AutomationDisabled && manager.GetFoP("_saveService").GetFoP("FileNames").GetFoP("AutomationFile") is string path)
        {
            AutomationFile = new(path);
            AutomationFile.Refresh();
        }
        try
        {
            foreach(var set in sets)
            {
                set.SetFoP("Enabled", false);
                ManagedSets.Add(new(set));
            }
            update.Invoke(manager, []);
            return true;
        }
        catch
        {
            RestoreAutomation(manager);
            throw;
        }

        bool Matches(object set)
        {
            if(HasEnabledSet((IEnumerable)set.GetFoP("Identifiers"), name, homeWorld) == true)
            {
                return true;
            }
            return set.GetFoP("SecondaryIdentifiers") is IEnumerable groups && groups.Cast<IEnumerable>().Any(x => HasEnabledSet(x, name, homeWorld) == true);
        }
    }

    private bool RestoreAutomation(IEnumerable manager)
    {
        var enabled = (IDictionary)manager.GetFoP("EnabledSets");
        var paused = ManagedSets.Select(x => x.TryGetTarget(out var set) ? set : null).ToHashSet(ReferenceEqualityComparer.Instance);
        var restore = manager.Cast<object>().Where(x => paused.Contains(x) && false.Equals(x.GetFoP("Enabled")) && !HasReplacement(x)).ToList();
        if(restore.Count > 0)
        {
            var saved = WasPauseSaved(manager);
            foreach(var set in restore)
            {
                set.SetFoP("Enabled", true);
            }
            manager.Call("UpdateEnabled", []);
            if(saved)
            {
                manager.Call("Save", [], true);
            }
        }
        EndSession();
        return true;

        bool HasReplacement(object set)
        {
            foreach(var id in (IEnumerable)set.GetFoP("Identifiers"))
            {
                var other = enabled[id];
                if(other != set && other.GetFoP("Identifiers") is IList primary && primary.Contains(id))
                {
                    return true;
                }
            }
            return false;
        }
    }

    private bool WasPauseSaved(object manager)
    {
        try
        {
            if(AutomationFile != null && File.GetLastWriteTimeUtc(AutomationFile.FullName) != AutomationFile.LastWriteTimeUtc)
            {
                using var stream = new MemoryStream();
                manager.Call("Save", [stream], true);
                return stream.GetBuffer().AsSpan(0, (int)stream.Length).SequenceEqual(File.ReadAllBytes(AutomationFile.FullName));
            }
        }
        catch(Exception e)
        {
            e.LogWarning();
        }
        return false;
    }

    public void EndSession()
    {
        ManagedSets.Clear();
        AutomationFile = null;
    }

    public bool? GetAutomationGlobalState()
    {
        try
        {
            return GetService("Glamourer.Config.Configuration").GetFoP("EnableAutoDesigns") as bool?;
        }
        catch(Exception)
        {
            return null;
        }
    }

    public bool? GetAutomationStatusForChara()
    {
        try
        {
            var player = Svc.Objects.LocalPlayer;
            if(player == null)
            {
                return null;
            }
            var manager = GetService("Glamourer.Automation.AutoDesignManager");
            if(manager.GetFoP("EnabledSets").GetFoP("Keys") is IEnumerable identifiers)
            {
                return HasEnabledSet(identifiers, player.Name.TextValue, player.HomeWorld.RowId);
            }
        }
        catch(Exception)
        {
            return null;
        }
        return null;
    }

    private static bool? HasEnabledSet(IEnumerable identifiers, string name, uint homeWorld)
    {
        foreach(var id in identifiers)
        {
            var type = id.GetFoP("Type")?.ToString();
            if(type == null)
            {
                return null;
            }
            if(type == "Player" && id.GetFoP("PlayerName")?.ToString().EqualsIgnoreCase(name) == true)
            {
                var world = id.GetFoP("HomeWorld").GetFoP("Id") as ushort?;
                if(world == null)
                {
                    return null;
                }
                if(world == ushort.MaxValue || world == homeWorld)
                {
                    return true;
                }
            }
        }
        return false;
    }
}
