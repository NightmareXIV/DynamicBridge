using DynamicBridge.Configuration;
using DynamicBridge.Core;
using DynamicBridge.Gui;
using DynamicBridge.IPC;
using DynamicBridge.IPC.Customize;
using DynamicBridge.IPC.Glamourer;
using DynamicBridge.IPC.Honorific;
using DynamicBridge.IPC.Loci;
using DynamicBridge.IPC.Moodles;
using DynamicBridge.IPC.Penumbra;
using ECommons.Automation.LegacyTaskManager;
using ECommons.ChatMethods;
using ECommons.Configuration;
using ECommons.Events;
using ECommons.EzEventManager;
using ECommons.GameHelpers;
using ECommons.SimpleGui;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using System.IO;
using System.IO.Compression;
using DynamicBridge.IPC.Conditions;

namespace DynamicBridge;

public unsafe class DynamicBridge : IDalamudPlugin
{
    public static DynamicBridge P;
    public static Config C;
    public AgentMap* AgentMapInst;
    public WeatherManager WeatherManager;
    public OnlineStatusManager OnlineStatusManager;
    public List<ApplyRule> LastRule = [];
    public HashSet<Guid> MoodleCleanupQueue = [];
    // This shouldnt be needed idealy since we have methods for this now.
    public HashSet<Guid> LociCleanupQueue = [];
    public bool ForceUpdate = false;
    public bool SoftForceUpdate = false;
    public string MyOldDesign = null;
    public Random Random => Random.Shared;
    public TaskManager TaskManager;
    public const int DelayMS = 100;
    public static ApplyRule StaticRule = new();
    public static Migrator Migrator;
    public uint LastJob = 0;
    public uint LastOnlineStatus = 0;
    //public int LastGS = -1;
    public Memory Memory;
    public List<uint> LastItems = [];
    private Dictionary<string, DateTime> RuleActivationTimers = new();
    private Dictionary<string, DateTime> RuleDeactivationTimers = new();
    private HashSet<string> ActiveRules = new();

    public GlamourerManager GlamourerManager;
    public CustomizePlusManager CustomizePlusManager;
    public PenumbraManager PenumbraManager;
    public MoodlesManager MoodlesManager;
    public LociManager LociManager;
    public IpcTester IpcTester;
    public HonorificManager HonorificManager;
    public ConditionsManager ConditionsManager;

    private DateTime RandomizerTimer;
    private bool RandomizedRecently = false;

    public ulong CacheVersion = 1;

    public DynamicBridge(IDalamudPluginInterface pi)
    {
        P = this;
        ECommonsMain.Init(pi, this, Module.DalamudReflector);
        RandomizerTimer = DateTime.UtcNow;
        new TickScheduler(() =>
        {
            ThreadLoadImageHandler.ErrorAction = (ex, str) => PluginLog.Verbose($"{str}:\n{ex?.ToStringFull()}");
            C = EzConfig.Init<Config>();
            var ver = GetType().Assembly.GetName().Version.ToString();
            if(C.LastVersion != ver)
            {
                try
                {
                    using(var fs = new FileStream(Path.Combine(Svc.PluginInterface.ConfigDirectory.FullName, $"Backup_{DateTimeOffset.Now.ToUnixTimeMilliseconds()}.zip"), FileMode.Create))
                    using(var arch = new ZipArchive(fs, ZipArchiveMode.Create))
                    {
                        arch.CreateEntryFromFile(EzConfig.DefaultConfigurationFileName, EzConfig.DefaultSerializationFactory.DefaultConfigFileName);
                    }
                    C.LastVersion = ver;
                    DuoLog.Information($"Because plugin version was changed, a backup of your current configuraton has been created.");
                }
                catch(Exception e)
                {
                    e.Log();
                }
            }
            EzConfigGui.Init(UI.DrawMain);
            EzCmd.Add("/db", OnCommand, "open the plugin settings\n" +
                "/db apply → reapply rules immediately\n" +
                "/db static <name> → mark preset as static\n" +
                "/db dynamic → cancel static preset and use dynamic rules\n" +
                "/db characterprofile <name> → changes profile of currently active character to provided profile");
            AgentMapInst = AgentMap.Instance();
            WeatherManager = new();
            OnlineStatusManager = new();
            new EzFrameworkUpdate(OnUpdate);
            new EzLogout(Logout);
            new EzTerritoryChanged(TerritoryChanged);
            TaskManager = new()
            {
                TimeLimitMS = 2000,
                AbortOnTimeout = true,
                TimeoutSilently = false,
            };
            Migrator = new();
            GlamourerManager = new();
            CustomizePlusManager = new();
            ProperOnLogin.RegisterInteractable(OnLogin, true);
            Memory = new();
            PenumbraManager = new();
            MoodlesManager = new();
            LociManager = new();
            HonorificManager = new();
            ConditionsManager = new();
        });
    }

    private void OnLogin()
    {
        C.SeenCharacters[Player.CID] = Player.NameWithWorld;
        if(C.EnableGlamourer)
        {
            if(P.GlamourerManager.Reflector.GetAutomationGlobalState() && P.GlamourerManager.Reflector.GetAutomationStatusForChara())
            {
                if(C.ManageGlamourerAutomation)
                {
                    //do nothing
                }
                else
                {
                    ChatPrinter.Orange("[DynamicBridge] Glamourer automation is enabled but DynamicBridge is not configured to work together with it. This will cause issues. Either disable Glamourer automation or configure DynamicBridge accordingly (/db - settings).");
                }
            }
        }

        Utils.UpdateGearsetCache();

        LastJob = (uint)Player.Job;
        LastOnlineStatus = Player.OnlineStatus;
        //LastGS = RaptureGearsetModule.Instance()->CurrentGearsetIndex;

        if(C.RandomChoosenType == RandomTypes.OnLogin && !RandomizedRecently)
        {
            RandomizedRecently = true;
            Randomizer();
        }
    }

    private void Randomizer()
    {
        var profile = Utils.GetProfileByCID(Player.CID);
        if(profile != null)
        {
            if(C.StickyPresets && C.Sticky)
            {
                foreach(var rule in profile.GetRulesUnion(true))
                {
                    rule.StickyRandom = Random.Shared.Next(0, rule.SelectedPresets.Count);
                }
            }
            foreach(var preset in profile.Presets)
            {
                if(C.StickyCustomize && C.Sticky)
                {
                    preset.StickyRandomC = Random.Shared.Next(0, preset.CustomizeFiltered().ToArray().Length);
                }
                if(C.StickyGlamourer && C.Sticky)
                {
                    preset.StickyRandomG = Random.Shared.Next(0, preset.Glamourer.Count + preset.ComplexGlamourer.Count);
                }
                if(C.StickyHonorific && C.Sticky)
                {
                    preset.StickyRandomH = Random.Shared.Next(0, preset.HonorificFiltered().ToArray().Length);
                }
                if(C.StickyPenumbra && C.Sticky)
                {
                    preset.StickyRandomP = Random.Shared.Next(0, preset.Penumbra.Count);
                }
            }
        }
        ForceUpdate = C.ForceUpdateOnRandomize && C.Sticky && (C.StickyPresets || C.StickyCustomize || C.StickyGlamourer || C.StickyHonorific || C.StickyPenumbra) && (C.UserInputRandomizerTime >= 0.75);

        RandomizedRecently = false;
    }

    private void OnCommand(string command, string arguments)
    {
        if(arguments.EqualsIgnoreCaseAny("debug"))
        {
            C.Debug = !C.Debug;
        }
        else if(arguments.EqualsIgnoreCaseAny("apply", "a"))
        {
            ForceUpdate = true;
        }
        else if(arguments.StartsWithAny(StringComparison.OrdinalIgnoreCase, "static", "s"))
        {
            Safe(() =>
            {
                var name = arguments[(arguments.IndexOf(" ") + 1)..];
                var profile = Utils.Profile();
                if(profile != null && profile.GetPresetsUnion().TryGetFirst(x => x.Name == name, out var p))
                {
                    profile.GetPresetsUnion().Each(x => x.IsStatic = false);
                    p.IsStatic = true;
                    Notify.Success($"{name} was made static.");
                    P.ForceUpdate = true;
                }
                else
                {
                    Notify.Error($"Could not find preset {name}.");
                }
            });
        }
        else if(arguments.EqualsIgnoreCaseAny("dynamic", "d"))
        {
            Safe(() =>
            {
                var profile = Utils.Profile();
                if(profile != null)
                {
                    profile.GetPresetsUnion().Each(x => x.IsStatic = false);
                    Notify.Success($"Using dynamic rules now.");
                    P.ForceUpdate = true;
                }
                else
                {
                    Notify.Error($"Character blacklisted or not logged in.");
                }
            });
        }
        else if(arguments.StartsWithAny(StringComparison.OrdinalIgnoreCase, "characterprofile", "chp"))
        {
            Safe(() =>
            {
                var name = arguments[(arguments.IndexOf(" ") + 1)..];
                var profile = C.ProfilesL.FirstOrDefault(p => p.Name == name);
                var currentProfile = C.ProfilesL.FirstOrDefault(z => z.Characters.Contains(Player.CID));

                if(profile != null)
                {
                    if(C.SeenCharacters.ContainsKey(Player.CID) && !C.Blacklist.Contains(Player.CID))
                    {
                        if(profile.IsStaticExists() && (currentProfile == null || currentProfile.IsStaticExists()))
                        {
                            P.ForceUpdate = true;
                        }
                        profile.SetCharacter(Player.CID);

                    }
                    else
                    {
                        Notify.Error("Could not find valid Character based on your current Player ID.");
                    }
                }
                else
                {
                    Notify.Error($"Could not find profile {name}.");
                }
            });
        }
        else
        {
            EzConfigGui.Window.IsOpen ^= true;
        }
    }

    private void Logout()
    {
        MyOldDesign = null;
        if(C.EnableCustomize) TaskManager.Enqueue(() => CustomizePlusManager.RestoreState());
        LastJob = 0;
        LastOnlineStatus = 0;
        LastItems = [];
        if(C.EnablePenumbra)
        {
            //PenumbraManager.UnsetAssignmentIfNeeded();
        }
        //LastGS = -1;
    }

    private void OnUpdate()
    {
        if(Player.Interactable && !Svc.Condition[ConditionFlag.Fishing])
        {
            if(LastJob != Player.Object.ClassJob.RowId)
            {
                PluginLog.Information($"Job info Old: {LastJob} Current: {Player.Object.ClassJob.RowId}");
                LastJob = Player.Object.ClassJob.RowId;
                if(C.UpdateJobGSChange)
                {
                    ForceUpdate = true;
                }
                if(C.RandomChoosenType == RandomTypes.OnJobChange)
                {
                    ForceUpdate = true;
                    Randomizer();
                }
            }
            if(LastOnlineStatus != Player.OnlineStatus)
            {
                LastOnlineStatus = Player.OnlineStatus;
                PluginLog.Verbose($"Online Status: {LastOnlineStatus}");
            }
            if(C.UpdateGearChange)
            {
                var items = Utils.GetCurrentGear();
                if(!LastItems.SequenceEqual(items))
                {
                    LastItems = items;
                    P.TaskManager.Enqueue(() => ForceUpdate = true);
                }
            }

            if(!RandomizedRecently && ((DateTime.UtcNow - RandomizerTimer).TotalMinutes >= C.UserInputRandomizerTime) && (C.RandomChoosenType == RandomTypes.Timer))
            {
                RandomizedRecently = true;
                RandomizerTimer = DateTime.UtcNow;
                Randomizer();
            }

            var profile = Utils.GetProfileByCID(Player.CID);
            if(!TaskManager.IsBusy && profile != null)
            {
                List<ApplyRule> newRule = [];
                List<ApplyRule> rulesMatchingConditions = [];
                if(C.Enable)
                {
                    if(profile.IsStaticExists())
                    {
                        newRule = [StaticRule];
                        StaticRule.SelectedPresets = [profile.GetStaticPreset().Name];
                    }
                    else
                    {
                        foreach(var x in profile.GetRulesUnion(true))
                        {
                            var conditionsMet =
                                x.Enabled
                                &&
                                (!C.Cond_State || ((x.States.Count == 0 || x.States.Any(s => s.Check()))
                                && (!C.AllowNegativeConditions || !x.Not.States.Any(s => s.Check()))))
                                &&
                                (!C.Cond_ZoneGroup || ((x.SpecialTerritories.Count == 0 || x.SpecialTerritories.Any(s => s.Check()))
                                && (!C.AllowNegativeConditions || !x.Not.SpecialTerritories.Any(s => s.Check()))))
                                &&
                                (!C.Cond_Biome || ((x.Biomes.Count == 0 || x.Biomes.Any(s => s.Check()))
                                && (!C.AllowNegativeConditions || !x.Not.Biomes.Any(s => s.Check()))))
                                &&
                                (!C.Cond_Weather || ((x.Weathers.Count == 0 || x.Weathers.Contains(WeatherManager.GetWeather()))
                                && (!C.AllowNegativeConditions || !x.Not.Weathers.Contains(WeatherManager.GetWeather()))))
                                &&
                                (!C.Cond_Zone || ((x.Territories.Count == 0 || x.Territories.Contains(Svc.ClientState.TerritoryType))
                                && (!C.AllowNegativeConditions || !x.Not.Territories.Contains(Svc.ClientState.TerritoryType))))
                                &&
                                (!C.Cond_House || ((x.Houses.Count == 0 || x.Houses.Contains((long)HousingManager.Instance()->GetCurrentIndoorHouseId().Id))
                                && (!C.AllowNegativeConditions || !x.Not.Houses.Contains((long)HousingManager.Instance()->GetCurrentIndoorHouseId().Id))))
                                &&
                                (!C.Cond_Emote || ((x.Emotes.Count == 0 || x.Emotes.Contains(Utils.GetAdjustedEmote()))
                                && (!C.AllowNegativeConditions || !x.Not.Emotes.Contains(Utils.GetAdjustedEmote()))))
                                &&
                                (!C.Cond_Job || ((x.Jobs.Count == 0 || x.Jobs.Contains(Player.Job.GetUpgradedJobIfNeeded()))
                                && (!C.AllowNegativeConditions || !x.Not.Jobs.Contains(Player.Job.GetUpgradedJobIfNeeded()))))
                                &&
                                (!C.Cond_Time && !C.Cond_Time_Precise || ((x.Times.Count == 0 || x.Times.Contains(ETimeChecker.GetEorzeanTimeInterval()))
                                && (!C.AllowNegativeConditions || !x.Not.Times.Contains(ETimeChecker.GetEorzeanTimeInterval()))))
                                &&
                                (!C.Cond_Time_Precise || ((x.Precise_Times.Count == 0 || x.Precise_Times.All(segment => segment.State != 1) || x.Precise_Times.Any(segment => ETimeChecker.GetEorzeanTime() >= segment.Start && ETimeChecker.GetEorzeanTime() <= segment.End && segment.State == 1))
                                && (!C.AllowNegativeConditions || !x.Precise_Times.Any(segment => ETimeChecker.GetEorzeanTime() >= segment.Start && ETimeChecker.GetEorzeanTime() <= segment.End && segment.State == 2))))
                                &&
                                (!C.Cond_World || ((x.Worlds.Count == 0 || x.Worlds.Contains(Player.Object.CurrentWorld.RowId))
                                && (!C.AllowNegativeConditions || !x.Not.Worlds.Contains(Player.Object.CurrentWorld.RowId))))
                                &&
                                (!C.Cond_Gearset || ((x.Gearsets.Count == 0 || x.Gearsets.Contains(RaptureGearsetModule.Instance()->CurrentGearsetIndex))
                                && (!C.AllowNegativeConditions || !x.Not.Gearsets.Contains(RaptureGearsetModule.Instance()->CurrentGearsetIndex))))
                                &&
                                (!C.Cond_Players || ((x.Players.Count == 0 || x.Players.Any(rp => GuiPlayers.SimpleNearbyPlayers().Any(sp => rp == sp.Name && C.selectedPlayers.Any(sel => sel.Name == sp.Name && (sel.Distance >= sp.Distance || sel.Distance >= 150f)))))
                                && (!C.AllowNegativeConditions || !x.Not.Players.Any(rp => GuiPlayers.SimpleNearbyPlayers().Any(sp => rp == sp.Name && C.selectedPlayers.Any(sel => sel.Name == sp.Name && (sel.Distance >= sp.Distance || sel.Distance >= 150f)))))))
                                &&
                                (!C.Cond_OnlineStatus || ((x.OnlineStatuses.Count == 0 || x.OnlineStatuses.Contains(Player.OnlineStatus))
                                && (!C.AllowNegativeConditions || !x.Not.OnlineStatuses.Contains(Player.OnlineStatus))))
                                &&
                                (!C.Cond_Mount || ((x.Mounts.Count == 0 || x.Mounts.Contains(Utils.GetCurrentMountId()))
                                && (!C.AllowNegativeConditions || !x.Not.Mounts.Contains(Utils.GetCurrentMountId()))))
                                &&
                                x.Extra_Conditions.SelectMany(extraConditionsFromPlugin => extraConditionsFromPlugin
	                                .Value.Select(extraCondition => (sourcePlugin: extraConditionsFromPlugin.Key, conditionName: extraCondition.Key, items: extraCondition.Value)))
	                                .Where(extraCondition => C.Extra_Conditions[extraCondition.sourcePlugin][extraCondition.conditionName])
	                                .All(extraCondition =>
		                                !ConditionsManager.conditions.TryGetValue(extraCondition.sourcePlugin, out var conditionsFromPlugin) || !conditionsFromPlugin.TryGetValue(extraCondition.conditionName, out var condition) || condition.IsValid(extraCondition.items, x.Not.Extra_Conditions[extraCondition.sourcePlugin][extraCondition.conditionName]));

                            if(conditionsMet)
                            {
                                rulesMatchingConditions.Add(x);

                                // Handle activation delay
                                var ruleId = x.GUID;
                                var isActive = ActiveRules.Contains(ruleId);

                                if(!isActive && x.ActivationDelay > 0)
                                {
                                    // Start activation timer if not already started
                                    if(!RuleActivationTimers.ContainsKey(ruleId))
                                    {
                                        RuleActivationTimers[ruleId] = DateTime.UtcNow;
                                        PluginLog.Verbose($"Rule {ruleId} activation timer started: {x.ActivationDelay}s delay");
                                    }

                                    // Check if activation delay has elapsed
                                    if((DateTime.UtcNow - RuleActivationTimers[ruleId]).TotalSeconds >= x.ActivationDelay)
                                    {
                                        ActiveRules.Add(ruleId);
                                        RuleActivationTimers.Remove(ruleId);
                                        RuleDeactivationTimers.Remove(ruleId);
                                        newRule.Add(x);
                                        PluginLog.Verbose($"Rule {ruleId} activated after delay");
                                    }
                                }
                                else
                                {
                                    // No activation delay or already active
                                    if(!isActive && x.ActivationDelay == 0)
                                    {
                                        ActiveRules.Add(ruleId);
                                    }
                                    RuleActivationTimers.Remove(ruleId);
                                    RuleDeactivationTimers.Remove(ruleId);
                                    newRule.Add(x);
                                }

                                if(!x.Passthrough) break;
                            }
                        }
                    }
                }

                // Handle deactivation delays for rules that are no longer matching conditions
                var rulesToRemove = new List<string>();
                foreach(var activeRuleId in ActiveRules.ToList())
                {
                    var matchingRule = profile.GetRulesUnion(true).FirstOrDefault(r => r.GUID == activeRuleId);
                    if(matchingRule == null || !rulesMatchingConditions.Contains(matchingRule))
                    {
                        if(matchingRule != null && matchingRule.DeactivationDelay > 0)
                        {
                            // Start deactivation timer if not already started
                            if(!RuleDeactivationTimers.ContainsKey(activeRuleId))
                            {
                                RuleDeactivationTimers[activeRuleId] = DateTime.UtcNow;
                                PluginLog.Verbose($"Rule {activeRuleId} deactivation timer started: {matchingRule.DeactivationDelay}s delay");
                            }

                            // Check if deactivation delay has elapsed
                            if((DateTime.UtcNow - RuleDeactivationTimers[activeRuleId]).TotalSeconds >= matchingRule.DeactivationDelay)
                            {
                                rulesToRemove.Add(activeRuleId);
                                RuleDeactivationTimers.Remove(activeRuleId);
                                RuleActivationTimers.Remove(activeRuleId);
                                PluginLog.Verbose($"Rule {activeRuleId} deactivated after delay");
                            }
                            else
                            {
                                // Keep the rule active during deactivation delay
                                if(!newRule.Contains(matchingRule))
                                {
                                    newRule.Add(matchingRule);
                                }
                            }
                        }
                        else
                        {
                            // No deactivation delay
                            rulesToRemove.Add(activeRuleId);
                            RuleDeactivationTimers.Remove(activeRuleId);
                            RuleActivationTimers.Remove(activeRuleId);
                        }
                    }
                }

                foreach(var ruleId in rulesToRemove)
                {
                    ActiveRules.Remove(ruleId);
                }

                // Cancel activation timers for rules that are no longer matching conditions
                var activationTimersToCancel = new List<string>();
                foreach(var timerEntry in RuleActivationTimers.Keys.ToList())
                {
                    var matchingRule = profile.GetRulesUnion(true).FirstOrDefault(r => r.GUID == timerEntry);
                    if(matchingRule == null || !rulesMatchingConditions.Contains(matchingRule))
                    {
                        activationTimersToCancel.Add(timerEntry);
                        PluginLog.Verbose($"Rule {timerEntry} activation timer cancelled (conditions no longer met)");
                    }
                }

                foreach(var ruleId in activationTimersToCancel)
                {
                    RuleActivationTimers.Remove(ruleId);
                }
                var DontChangeOnTerritoryChange = C.DontChangeOnTerritoryChange; // true: Don't change if rules are same on territory change, false (defualt): Use old method 
                if(ForceUpdate || !Utils.GuidEquals(newRule, LastRule) || (SoftForceUpdate && newRule.Count > 0 && !DontChangeOnTerritoryChange))
                {
                    PluginLog.Debug($"Old rule: {LastRule.Print()}, new rule: {newRule.Print()} | {Utils.GuidEquals(newRule, LastRule)} | F:{ForceUpdate}");
                    LastRule = newRule;
                    ForceUpdate = false;
                    SoftForceUpdate = false;
                    if(C.EnableMoodles) MoodlesManager.ResetCache();
                    if(C.EnableLoci) LociManager.ResetCache();
                    var DoNullGlamourer = true;
                    var DoNullCustomize = true;
                    var DoNullHonorific = true;
                    var DoNullPenumbra = true;
                    HashSet<Guid> moodleCleanup = [];
                    HashSet<Guid> lociCleanup = [];
                    var baseGlamourerApplied = false;
                    if(C.EnableGlamourer && C.ApplyBaseGlamourerAsLayer)
                    {
                        ApplyPresetGlamourer(profile.FallbackPreset, true, ref DoNullGlamourer);
                        baseGlamourerApplied = !DoNullGlamourer;
                    }
                    for(var i = 0; i < newRule.Count; i++)
                    {
                        var rule = newRule[i];
                        var isLast = i == newRule.Count - 1;
                        var isFirst = i == 0;
                        if(rule != null && rule.SelectedPresets.Count > 0)
                        {
                            var index = Random.Next(0, rule.SelectedPresets.Count);
                            if(C.StickyPresets && C.Sticky)
                            {
                                index = rule.StickyRandom;
                            }
                            var preset = profile.GetPresetsUnion().FirstOrDefault(s => s.Name == rule.SelectedPresets[index]);
                            if(preset != null)
                            {
                                if(C.EnablePenumbra)
                                {
                                    ApplyPresetPenumbra(preset, ref DoNullPenumbra);
                                }
                                if(C.EnableGlamourer)
                                {
                                    ApplyPresetGlamourer(preset, isFirst && !baseGlamourerApplied, ref DoNullGlamourer);
                                }
                                if(C.EnableHonorific)
                                {
                                    ApplyPresetHonorific(preset, ref DoNullHonorific);
                                }
                                if(C.EnableCustomize)
                                {
                                    ApplyPresetCustomize(preset, ref DoNullCustomize);
                                }
                                if(C.EnableMoodles)
                                {
                                    ApplyPresetMoodles(preset, moodleCleanup);
                                }
                                if(C.EnableLoci)
                                {
                                    ApplyPresetLoci(preset, lociCleanup);
                                }
                            }
                        }
                    }

                    if(DoNullPenumbra)
                    {
                        ApplyPresetPenumbra(profile.FallbackPreset, ref DoNullPenumbra);
                        if(DoNullPenumbra) NullPenumbra();
                    }
                    if(DoNullGlamourer)
                    {
                        ApplyPresetGlamourer(profile.FallbackPreset, true, ref DoNullGlamourer);
                        if(DoNullGlamourer) NullGlamourer();
                    }
                    if(DoNullCustomize)
                    {
                        ApplyPresetCustomize(profile.FallbackPreset, ref DoNullCustomize);
                        if(DoNullCustomize) NullCustomize();
                    }
                    if(DoNullHonorific)
                    {
                        ApplyPresetHonorific(profile.FallbackPreset, ref DoNullHonorific);
                        if(DoNullHonorific) NullHonorific();
                    }
                    foreach(var x in MoodleCleanupQueue)
                    {
                        if(!moodleCleanup.Contains(x))
                        {
                            if(MoodlesManager.GetMoodles().Any(z => z.ID == x))
                            {
                                MoodlesManager.RemoveMoodle(x);
                            }
                            else if(MoodlesManager.GetPresets().Any(z => z.ID == x))
                            {
                                MoodlesManager.RemovePreset(x);
                            }
                        }
                    }
                    MoodleCleanupQueue = moodleCleanup;

                    foreach(var x in LociCleanupQueue)
                    {
                        if(!lociCleanup.Contains(x))
                        {
                            if(LociManager.GetStatuses().Any(z => z.ID == x))
                            {
                                LociManager.RemoveStatus(x);
                            }
                            else if(LociManager.GetPresets().Any(z => z.ID == x))
                            {
                                LociManager.RemovePreset(x);
                            }
                        }
                    }
                    LociCleanupQueue = lociCleanup;

                    void NullPenumbra()
                    {
                        if(!C.EnablePenumbra) return;
                        PenumbraManager.UnsetAssignmentIfNeeded();
                    }

                    void NullHonorific()
                    {
                        if(!C.EnableHonorific) return;
                        TaskManager.Enqueue(Utils.WaitUntilInteractable);
                        if(HonorificManager.WasSet) TaskManager.Enqueue(() => HonorificManager.SetTitle());
                    }

                    void NullCustomize()
                    {
                        if(!C.EnableCustomize) return;
                        TaskManager.Enqueue(Utils.WaitUntilInteractable);
                        TaskManager.Enqueue(() => CustomizePlusManager.RestoreState());
                    }

                    void NullGlamourer()
                    {
                        if(!C.EnableGlamourer) return;
                        if(C.ManageGlamourerAutomation)
                        {
                            TaskManager.Enqueue(() => GlamourerManager.Reflector.SetAutomationGlobalState(true), "GlamourerReflector.SetAutomationGlobalState = true");
                        }
                        if(C.GlamNoRuleBehaviour == GlamourerNoRuleBehavior.StoreRestore)
                        {
                            if(MyOldDesign != null)
                            {
                                //TaskManager.DelayNext(DelayMS);
                                TaskManager.Enqueue(Utils.WaitUntilInteractable);
                                TaskManager.Enqueue(() =>
                                {
                                    GlamourerManager.SetMyCustomization(MyOldDesign);
                                    MyOldDesign = null;
                                }, "Set my customization to old design");
                                PluginLog.Debug($"Saved design found, restoring");
                            }
                            else
                            {
                                //TaskManager.DelayNext(DelayMS);
                                TaskManager.Enqueue(Utils.WaitUntilInteractable);
                                TaskManager.Enqueue(GlamourerManager.Revert);
                                PluginLog.Debug($"No saved design found, reverting");
                            }
                        }
                        else if(C.GlamNoRuleBehaviour == GlamourerNoRuleBehavior.RevertToAutomation)
                        {
                            if(C.RevertBeforeAutomationRestore)
                            {
                                TaskManager.Enqueue(Utils.WaitUntilInteractable);
                                TaskManager.Enqueue(GlamourerManager.Revert);
                            }
                            TaskManager.Enqueue(Utils.WaitUntilInteractable);
                            TaskManager.Enqueue(GlamourerManager.RevertToAutomation);
                            PluginLog.Debug($"Reverting to automation");
                        }
                        else if(C.GlamNoRuleBehaviour == GlamourerNoRuleBehavior.RevertToNormal)
                        {
                            TaskManager.Enqueue(Utils.WaitUntilInteractable);
                            TaskManager.Enqueue(GlamourerManager.Revert);
                            PluginLog.Debug($"Reverting to game state");
                        }
                    }
                }
            }

            if(Svc.Condition[ConditionFlag.LoggingOut])
            {
                if(EzThrottler.Throttle("LogoutUpdateGS", 30000)) Utils.UpdateGearsetCache();
                if(C.EnablePenumbra) PenumbraManager.UnsetAssignmentIfNeeded();
            }

            /*if(!GenericHelpers.IsScreenReady() || EzConfigGui.Window.IsOpen)
            {
                CacheVersion++;
            }*/
        }
        else
        {
            if(!Svc.ClientState.IsLoggedIn)
            {
                ForceUpdate = true;
            }
            //CacheVersion++;
        }
    }

    private void TerritoryChanged(uint id)
    {
        SoftForceUpdate = true;
    }

    private void ApplyPresetPenumbra(Preset preset, ref bool DoNullPenumbra)
    {
        if(preset.PenumbraType == SpecialPenumbraAssignment.Remove_Individual_Assignment)
        {
            PenumbraManager.SetAssignment("");
            DoNullPenumbra = false;
        }
        else if(preset.PenumbraType == SpecialPenumbraAssignment.Use_No_Mods)
        {
            PenumbraManager.SetAssignment("None");
            DoNullPenumbra = false;
        }
        else if(preset.Penumbra.Count > 0)
        {
            var index = Random.Next(preset.Penumbra.Count);
            if(C.StickyPenumbra && C.Sticky) { index = preset.StickyRandomP; }
            var randomAssignment = preset.Penumbra[index];
            PenumbraManager.SetAssignment(randomAssignment);
            DoNullPenumbra = false;
        }
    }

    private void ApplyPresetGlamourer(Preset preset, bool isFirst, ref bool DoNullGlamourer)
    {
        if(preset.Glamourer.Count > 0 || preset.ComplexGlamourer.Count > 0)
        {
            var selectedIndex = Random.Shared.Next(0, preset.Glamourer.Count + preset.ComplexGlamourer.Count);
            if(C.StickyGlamourer && C.Sticky) { selectedIndex = preset.StickyRandomG; }
            var designs = new List<string>();
            if(selectedIndex < preset.Glamourer.Count)
            {
                designs.Add(preset.Glamourer[selectedIndex]);
            }
            else
            {
                var complexEntry = C.ComplexGlamourerEntries.FirstOrDefault(x => x.Name == preset.ComplexGlamourer[selectedIndex - preset.Glamourer.Count]);
                if(complexEntry != null)
                {
                    foreach(var e in complexEntry.Designs)
                    {
                        designs.Add(e);
                    }
                }
            }
            foreach(var name in designs)
            {
                var design = Utils.GetDesignByGUID(name);
                if(design != null)
                {
                    DoNullGlamourer = false;
                    if(isFirst) MyOldDesign ??= GlamourerManager.GetMyCustomization();
                    //TaskManager.DelayNext(60, true);
                    if(isFirst)
                    {
                        if(C.ManageGlamourerAutomation)
                        {
                            TaskManager.Enqueue(() => GlamourerManager.Reflector.SetAutomationGlobalState(false), "GlamourerReflector.SetAutomationGlobalState = false");
                        }
                        if(C.RevertGlamourerBeforeApply)
                        {
                            TaskManager.Enqueue(GlamourerManager.Revert, "Revert character");
                        }
                    }
                    TaskManager.Enqueue(Utils.WaitUntilInteractable);
                    TaskManager.Enqueue(() => GlamourerManager.ApplyToSelf(design.Value), $"ApplyToSelf({design})");
                    PluginLog.Debug($"Applying design {design}");
                    isFirst = false;
                }
            }
        }
    }

    private void ApplyPresetHonorific(Preset preset, ref bool DoNullHonorific)
    {
        var hfiltered = preset.HonorificFiltered().ToArray();
        if(hfiltered.Length > 0)
        {
            DoNullHonorific = false;
            var index = Random.Next(hfiltered.Length);
            if(C.StickyHonorific && C.Sticky) { index = preset.StickyRandomH; }
            ;
            var randomTitle = hfiltered[index];
            TaskManager.Enqueue(Utils.WaitUntilInteractable);
            TaskManager.Enqueue(() => HonorificManager.SetTitle(randomTitle));
        }
    }

    private void ApplyPresetCustomize(Preset preset, ref bool DoNullCustomize)
    {
        var cfiltered = preset.CustomizeFiltered().ToArray();
        if(cfiltered.Length > 0)
        {
            DoNullCustomize = false;
            var index = Random.Next(cfiltered.Length);
            if(C.StickyCustomize && C.Sticky) { index = preset.StickyRandomC; }
            ;
            var randomCusProfile = cfiltered[index];
            TaskManager.Enqueue(Utils.WaitUntilInteractable);
            TaskManager.Enqueue(() => CustomizePlusManager.SetProfile(randomCusProfile, Player.NameWithWorld));
        }
    }

    private void ApplyPresetMoodles(Preset preset, HashSet<Guid> moodleCleanup)
    {
        MoodlesManager.ResetCache();
        foreach(var x in preset.Moodles)
        {
            if(MoodlesManager.GetMoodles().TryGetFirst(z => z.ID == x.Guid, out var m))
            {
                PluginLog.Debug($"Applying Moodle {m}");
                MoodlesManager.ApplyMoodle(x.Guid);
                if(x.Cancel) moodleCleanup.Add(x.Guid);
            }
            else if(MoodlesManager.GetPresets().TryGetFirst(z => z.ID == x.Guid, out var mp))
            {
                PluginLog.Debug($"Applying Moodle preset {mp}");
                MoodlesManager.ApplyPreset(x.Guid);
                if(x.Cancel) moodleCleanup.Add(x.Guid);
            }
        }
    }

    private void ApplyPresetLoci(Preset preset, HashSet<Guid> lociCleanup)
    {
        LociManager.ResetCache();
        foreach(var x in preset.LociData)
        {
            if(LociManager.GetStatuses().TryGetFirst(z => z.ID == x.Guid, out var s))
            {
                PluginLog.Debug($"Applying Loci status {s}");
                LociManager.ApplyStatus(x.Guid);
                if(x.Cancel) lociCleanup.Add(x.Guid);
            }
            else if(LociManager.GetPresets().TryGetFirst(z => z.ID == x.Guid, out var p))
            {
                PluginLog.Debug($"Applying Loci preset {p}");
                LociManager.ApplyPreset(x.Guid);
                if(x.Cancel) lociCleanup.Add(x.Guid);
            }
        }
    }

    public void Dispose()
    {
        Memory.Dispose();
        ConditionsManager.Dispose();
        ECommonsMain.Dispose();
        P = null;
        C = null;
    }
}
