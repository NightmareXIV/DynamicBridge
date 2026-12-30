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
        if(C.EnableGlamourer && !C.ManageGlamourerAutomation && GlamourerManager.Api.Ready)
        {
            if(GlamourerManager.Reflector.GetAutomationGlobalState() == true && GlamourerManager.Reflector.GetAutomationStatusForChara() == true)
            {
                ChatPrinter.Orange("[DynamicBridge] Glamourer automation is active for this character. Open /db and go to Settings to pause matching sets while using DynamicBridge designs.");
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
            foreach(var preset in profile.GetPresetsUnion().Append(profile.FallbackPreset))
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
        ForceUpdate |= C.ForceUpdateOnRandomize && C.Sticky && (C.StickyPresets || C.StickyCustomize || C.StickyGlamourer || C.StickyHonorific || C.StickyPenumbra) && (C.UserInputRandomizerTime >= 0.75);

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
        EndAppearanceSession();
        LastJob = 0;
        LastOnlineStatus = 0;
        LastItems = [];
    }

    private void OnUpdate()
    {
        GlamourerManager.UpdateProvider();
        PenumbraManager.UpdateProvider();
        var cid = Svc.PlayerState.ContentId;
        if(AppearanceCID != 0 && cid != 0 && cid != AppearanceCID)
        {
            EndAppearanceSession();
        }
        if(Svc.Condition[ConditionFlag.LoggingOut])
        {
            if(Player.Interactable && EzThrottler.Throttle("LogoutUpdateGS", 30000))
            {
                Utils.UpdateGearsetCache();
            }
            TaskManager.Abort();
            if(cid != 0 && cid == AppearanceCID && Svc.Objects.LocalPlayer != null)
            {
                SelectOtherIntegrations(null, false);
            }
            SelectAppearance(null, false);
            UpdateAppearance(true);
            ForceUpdate = true;
            return;
        }
        var zoning = Svc.Condition[ConditionFlag.BetweenAreas] || Svc.Condition[ConditionFlag.BetweenAreas51];
        if(cid != 0 && Player.Interactable && !Svc.Condition[ConditionFlag.Fishing] && !zoning)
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

            var profile = C.Enable ? Utils.GetProfileByCID(cid) : null;
            if(LastProfile != profile)
            {
                TaskManager.Abort();
                ForceUpdate |= LastProfile != null;
                LastProfile = profile;
                SelectedPresets.Clear();
                ActiveRules.Clear();
                RuleActivationTimers.Clear();
                RuleDeactivationTimers.Clear();
            }
            if(profile == null)
            {
                LastRule.Clear();
                SelectAppearance(null, false);
                SelectOtherIntegrations(null, false);
                UpdateAppearance();
            }
            else if(!TaskManager.IsBusy)
            {
                List<ApplyRule> newRule = [];
                List<ApplyRule> rulesMatchingConditions = [];
                var staticPreset = profile.GetStaticPreset();
                if(C.Enable)
                {
                    if(staticPreset != null)
                    {
                        newRule = [StaticRule];
                        StaticRule.SelectedPresets = [staticPreset.Name];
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
                                ConditionsManager.Matches(x);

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
                        if(staticPreset == null && matchingRule != null && matchingRule.Enabled && matchingRule.DeactivationDelay > 0)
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
                var territoryUpdate = SoftForceUpdate && newRule.Count > 0 && !C.DontChangeOnTerritoryChange;
                var staticChanged = staticPreset != null && SelectedPresets.FirstOrDefault() != staticPreset;
                var changed = ForceUpdate || staticChanged || territoryUpdate || !Utils.GuidEquals(newRule, LastRule);
                SoftForceUpdate = false;
                if(changed)
                {
                    PluginLog.Debug($"Old rule: {LastRule.Print()}, new rule: {newRule.Print()} | F:{ForceUpdate}");
                    LastRule = newRule;
                    ForceUpdate = false;
                    SelectedPresets.Clear();
                    if(staticPreset != null)
                    {
                        SelectedPresets.Add(staticPreset);
                    }
                    else
                    {
                        foreach(var rule in newRule)
                        {
                            if(rule.SelectedPresets.Count > 0)
                            {
                                var index = ChooseIndex(rule.SelectedPresets.Count, C.StickyPresets, rule.StickyRandom);
                                if(profile.GetPresetsUnion().TryGetFirst(x => x.Name == rule.SelectedPresets[index], out var preset))
                                {
                                    SelectedPresets.Add(preset);
                                }
                            }
                        }
                    }
                    AppearanceCID = cid;
                }
                if(AppearanceCID != 0)
                {
                    SelectAppearance(profile, changed);
                    SelectOtherIntegrations(profile, changed);
                    UpdateAppearance();
                }
            }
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

    private ulong AppearanceCID;
    private Profile LastProfile;
    private List<Preset> SelectedPresets = [];
    private bool GlamourerEnabled;
    private bool PenumbraEnabled;
    private bool ManageAutomation;

    private static int ChooseIndex(int count, bool sticky, int index)
    {
        return C.Sticky && sticky && index >= 0 && index < count ? index : Random.Shared.Next(count);
    }

    private static PenumbraAssignment? ChoosePenumbra(Preset preset)
    {
        if(preset.PenumbraType != SpecialPenumbraAssignment.Use_Named_Collection)
        {
            return new(preset.PenumbraType, null);
        }
        if(preset.Penumbra.Count == 0)
        {
            return null;
        }
        var index = ChooseIndex(preset.Penumbra.Count, C.StickyPenumbra, preset.StickyRandomP);
        return new(preset.PenumbraType, preset.Penumbra[index]);
    }

    private static void ChooseGlamourer(Preset preset, List<string> designs)
    {
        var count = preset.Glamourer.Count + preset.ComplexGlamourer.Count;
        if(count == 0)
        {
            return;
        }
        var index = ChooseIndex(count, C.StickyGlamourer, preset.StickyRandomG);
        if(index < preset.Glamourer.Count)
        {
            designs.Add(preset.Glamourer[index]);
        }
        else
        {
            var name = preset.ComplexGlamourer[index - preset.Glamourer.Count];
            var entry = C.ComplexGlamourerEntries.FirstOrDefault(x => x.Name == name);
            if(entry != null)
            {
                designs.AddRange(entry.Designs);
            }
            else
            {
                PluginLog.Warning($"Layered design not found - {name}");
            }
        }
    }

    private void SelectAppearance(Profile profile, bool changed)
    {
        var enabled = profile != null && C.Enable;
        var penumbra = enabled && C.EnablePenumbra;
        var glamourer = enabled && C.EnableGlamourer;
        if(PenumbraEnabled != penumbra || (changed && penumbra))
        {
            PenumbraEnabled = penumbra;
            PenumbraAssignment? assignment = null;
            if(penumbra)
            {
                foreach(var preset in SelectedPresets)
                {
                    assignment = ChoosePenumbra(preset) ?? assignment;
                }
                assignment ??= ChoosePenumbra(profile.FallbackPreset);
            }
            PenumbraManager.Select(assignment);
        }
        if(GlamourerEnabled != glamourer || (changed && glamourer))
        {
            GlamourerEnabled = glamourer;
            if(glamourer)
            {
                List<string> designs = [];
                List<string> fallback = [];
                foreach(var preset in SelectedPresets)
                {
                    ChooseGlamourer(preset, designs);
                }
                ChooseGlamourer(profile.FallbackPreset, fallback);
                GlamourerManager.Select(designs, fallback);
            }
            else
            {
                GlamourerManager.Select(null, null);
            }
        }
        var manage = glamourer && C.ManageGlamourerAutomation;
        if(ManageAutomation != manage)
        {
            ManageAutomation = manage;
            GlamourerManager.SetAutomationManagement(manage);
        }
    }

    private void UpdateAppearance(bool immediate = false)
    {
        if(!PenumbraManager.Api.Pending && !GlamourerManager.Api.Pending)
        {
            return;
        }
        if(AppearanceCID == 0 || AppearanceCID != Svc.PlayerState.ContentId || Svc.Objects.LocalPlayer == null)
        {
            return;
        }
        if(!immediate && (Svc.ClientState.IsGPosing || PenumbraManager.WaitingForRedraw()))
        {
            return;
        }
        if(!GlamourerManager.Prepare() && !immediate && !PenumbraManager.Restoring)
        {
            return;
        }
        if(PenumbraManager.Update())
        {
            GlamourerManager.ReapplyAfterRedraw();
        }
        var pending = PenumbraManager.Api.Ready && PenumbraManager.Api.Pending;
        if(immediate || (!pending && !PenumbraManager.WaitingForRedraw()))
        {
            GlamourerManager.Update(immediate);
        }
    }

    private void EndAppearanceSession()
    {
        TaskManager?.Abort();
        if(AppearanceCID != 0)
        {
            var cid = Svc.PlayerState.ContentId;
            if(cid == AppearanceCID && Svc.Objects.LocalPlayer != null)
            {
                SelectOtherIntegrations(null, false);
            }
            else
            {
                HonorificManager.WasSet = false;
                if(cid == 0)
                {
                    CustomizePlusManager.RestoreState();
                }
                else
                {
                    CustomizePlusManager.ClearState();
                }
                MoodleCleanupQueue.Clear();
                LociCleanupQueue.Clear();
                LastIntegrations = default;
            }
            SelectAppearance(null, false);
            UpdateAppearance(true);
            GlamourerManager.EndSession();
            PenumbraManager.EndSession();
            AppearanceCID = 0;
        }
        LastProfile = null;
        LastRule.Clear();
        SelectedPresets.Clear();
        ActiveRules.Clear();
        RuleActivationTimers.Clear();
        RuleDeactivationTimers.Clear();
        ForceUpdate = true;
    }

    private (bool Honorific, bool Customize, bool Moodles, bool Loci) LastIntegrations;

    private void SelectOtherIntegrations(Profile profile, bool changed)
    {
        var active = profile != null;
        var current = (Honorific: active && C.EnableHonorific, Customize: active && C.EnableCustomize, Moodles: active && C.EnableMoodles, Loci: active && C.EnableLoci);
        if(!changed && current == LastIntegrations)
        {
            return;
        }

        var honorific = current.Honorific && (changed || !LastIntegrations.Honorific);
        var customize = current.Customize && (changed || !LastIntegrations.Customize);
        var moodles = current.Moodles && (changed || !LastIntegrations.Moodles);
        var loci = current.Loci && (changed || !LastIntegrations.Loci);
        var noTitle = true;
        var noProfile = true;
        HashSet<Guid> moodleCleanup = [];
        HashSet<Guid> lociCleanup = [];
        if(customize)
        {
            CustomizePlusManager.ResetCache();
        }
        if(moodles)
        {
            MoodlesManager.ResetCache();
        }
        if(loci)
        {
            LociManager.ResetCache();
        }
        foreach(var preset in SelectedPresets)
        {
            if(honorific)
            {
                ApplyPresetHonorific(preset, ref noTitle);
            }
            if(customize)
            {
                ApplyPresetCustomize(preset, ref noProfile);
            }
            if(moodles)
            {
                ApplyPresetMoodles(preset, moodleCleanup);
            }
            if(loci)
            {
                ApplyPresetLoci(preset, lociCleanup);
            }
        }

        if(customize && noProfile)
        {
            ApplyPresetCustomize(profile.FallbackPreset, ref noProfile);
        }
        if(honorific && noTitle)
        {
            ApplyPresetHonorific(profile.FallbackPreset, ref noTitle);
        }
        if(noProfile && (customize || !current.Customize) && CustomizePlusManager.WasSet)
        {
            CustomizePlusManager.RestoreState();
        }
        if(noTitle && (honorific || !current.Honorific) && HonorificManager.WasSet)
        {
            HonorificManager.SetTitle();
        }

        if(moodles || !current.Moodles)
        {
            foreach(var x in MoodleCleanupQueue)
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
            MoodleCleanupQueue = moodleCleanup;
        }
        if(loci || !current.Loci)
        {
            foreach(var x in LociCleanupQueue)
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
            LociCleanupQueue = lociCleanup;
        }
        LastIntegrations = current;
    }

    private void QueueForCharacter(Action apply)
    {
        var cid = AppearanceCID;
        var profile = LastProfile;
        TaskManager.Enqueue(() =>
        {
            if(!C.Enable || Svc.Condition[ConditionFlag.LoggingOut] || Svc.PlayerState.ContentId != cid || Utils.GetProfileByCID(cid) != profile)
            {
                return true;
            }
            if(!ECommons.GameHelpers.Player.Interactable || Svc.Condition[ConditionFlag.BetweenAreas] || Svc.Condition[ConditionFlag.BetweenAreas51])
            {
                return false;
            }
            apply();
            return true;
        });
    }

    private void ApplyPresetHonorific(Preset preset, ref bool DoNullHonorific)
    {
        var hfiltered = preset.HonorificFiltered().ToArray();
        if(hfiltered.Length > 0)
        {
            DoNullHonorific = false;
            var index = ChooseIndex(hfiltered.Length, C.StickyHonorific, preset.StickyRandomH);
            var randomTitle = hfiltered[index];
            QueueForCharacter(() =>
            {
                if(C.EnableHonorific)
                {
                    HonorificManager.SetTitle(randomTitle);
                }
            });
        }
    }

    private void ApplyPresetCustomize(Preset preset, ref bool DoNullCustomize)
    {
        var cfiltered = preset.CustomizeFiltered().ToArray();
        if(cfiltered.Length > 0)
        {
            DoNullCustomize = false;
            var index = ChooseIndex(cfiltered.Length, C.StickyCustomize, preset.StickyRandomC);
            var randomCusProfile = cfiltered[index];
            QueueForCharacter(() =>
            {
                if(C.EnableCustomize)
                {
                    CustomizePlusManager.SetProfile(randomCusProfile, Player.NameWithWorld);
                }
            });
        }
    }

    private void ApplyPresetMoodles(Preset preset, HashSet<Guid> moodleCleanup)
    {
        foreach(var x in preset.Moodles)
        {
            if(MoodlesManager.GetMoodles().TryGetFirst(z => z.ID == x.Guid, out var m))
            {
                PluginLog.Debug($"Applying Moodle {m}");
                MoodlesManager.ApplyMoodle(x.Guid);
                MoodleCleanupQueue.Remove(x.Guid);
                if(x.Cancel)
                {
                    moodleCleanup.Add(x.Guid);
                }
            }
            else if(MoodlesManager.GetPresets().TryGetFirst(z => z.ID == x.Guid, out var mp))
            {
                PluginLog.Debug($"Applying Moodle preset {mp}");
                MoodlesManager.ApplyPreset(x.Guid);
                MoodleCleanupQueue.Remove(x.Guid);
                if(x.Cancel)
                {
                    moodleCleanup.Add(x.Guid);
                }
            }
        }
    }

    private void ApplyPresetLoci(Preset preset, HashSet<Guid> lociCleanup)
    {
        foreach(var x in preset.LociData)
        {
            if(LociManager.GetStatuses().TryGetFirst(z => z.ID == x.Guid, out var s))
            {
                PluginLog.Debug($"Applying Loci status {s}");
                LociManager.ApplyStatus(x.Guid);
                LociCleanupQueue.Remove(x.Guid);
                if(x.Cancel)
                {
                    lociCleanup.Add(x.Guid);
                }
            }
            else if(LociManager.GetPresets().TryGetFirst(z => z.ID == x.Guid, out var p))
            {
                PluginLog.Debug($"Applying Loci preset {p}");
                LociManager.ApplyPreset(x.Guid);
                LociCleanupQueue.Remove(x.Guid);
                if(x.Cancel)
                {
                    lociCleanup.Add(x.Guid);
                }
            }
        }
    }

    public void Dispose()
    {
        EndAppearanceSession();
        GlamourerManager?.Dispose();
        PenumbraManager?.Dispose();
        Memory?.Dispose();
        ConditionsManager?.Dispose();
        ECommonsMain.Dispose();
        P = null;
        C = null;
    }
}
