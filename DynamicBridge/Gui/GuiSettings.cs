using DynamicBridge.Configuration;
using DynamicBridge.Core;
using DynamicBridge.IPC.Conditions;

namespace DynamicBridge.Gui;
public static class GuiSettings
{
    public static Dictionary<GlamourerNoRuleBehavior, string> GlamourerNoRuleBehaviorNames = new()
    {
        [GlamourerNoRuleBehavior.RevertToNormal] = "Revert to game state",
        [GlamourerNoRuleBehavior.RevertToAutomation] = "Revert to Glamourer's automation",
        [GlamourerNoRuleBehavior.StoreRestore] = "[Beta] Restore appearance as it was before applying rule",
    };

    public static Dictionary<ImGuiComboFlags, string> ComboFlagNames = new()
    {
        [ImGuiComboFlags.HeightSmall] = "Small",
        [ImGuiComboFlags.HeightRegular] = "Standard",
        [ImGuiComboFlags.HeightLarge] = "Large",
        [ImGuiComboFlags.HeightLargest] = "Maximum possible",
    };

    public static void Draw()
    {
        ImGui.Checkbox($"Enable Plugin", ref C.Enable);
        if(ImGuiGroup.BeginGroupBox("General"))
        {
            ImGuiEx.CheckboxInverted("Hide tutorial", ref C.ShowTutorial);
            ImGui.Checkbox($"Allow applying negative conditions", ref C.AllowNegativeConditions);
            ImGuiEx.HelpMarker("If you will enable this option, you will be able to mark any condition with cross marker. If any condition marked with cross within the rule is matching, that entire rule is ignored.");
            ImGui.Checkbox("Display full path in profile editor, where available", ref C.GlamourerFullPath);
            ImGuiEx.SetNextItemWidthScaled(150f);
            ImGui.Checkbox("Reapply rules and presets on change in Glamourer dropdowns", ref C.AutoApplyOnChange);
            ImGuiEx.EnumCombo("Dropdown menu size", ref C.ComboSize, ComboFlagNames.ContainsKey, ComboFlagNames);
            if(ImGui.Checkbox($"Force update appearance on job and gearset changes", ref C.UpdateJobGSChange))
            {
                if(C.UpdateJobGSChange)
                {
                    P.Memory.EquipGearsetHook.Enable();
                }
                else
                {
                    P.Memory.EquipGearsetHook.Disable();
                }
            }

            ImGuiEx.HelpMarker("Please ensure \"Revert Manual Changes on Zone Change\" is unchecked in Glamourer Behavior Settings");
            ImGui.Checkbox($"Attempt to preserve rules", ref C.Sticky);
            if(C.Sticky)
            {
                
                ImGuiEx.SetNextItemWidthScaled(200f);
                ImGuiEx.EnumCombo($"Randomizer Setting", ref C.RandomChoosenType);
                if(C.RandomChoosenType == RandomTypes.Timer)
                {
                    ImGui.SameLine();
                    ImGui.Text("|");
                    ImGui.SameLine();
                    ImGui.Text("How often should it randomize everything in minutes:");
                    ImGui.SameLine();
                    ImGuiEx.SetNextItemWidthScaled(200f);
                    if(ImGui.InputDouble("", ref C.UserInputRandomizerTime))
                    {
                        double ReloadSpeed = 1;
                        if(!C.ForceUpdateOnRandomize)
                        {
                            ReloadSpeed = 0.1;
                        }
                        C.UserInputRandomizerTime = Math.Max(ReloadSpeed, C.UserInputRandomizerTime);
                    }
                    ;
                     
                    ImGui.Checkbox("Force update on randomize", ref C.ForceUpdateOnRandomize);
                }
                
                ImGui.Checkbox($"Attempt to preserve presets", ref C.StickyPresets);
                
                ImGui.Checkbox($"Attempt to preserve glamourer", ref C.StickyGlamourer);
                
                ImGui.Checkbox($"Attempt to preserve customize", ref C.StickyCustomize);
                
                ImGui.Checkbox($"Attempt to preserve honorific   ", ref C.StickyHonorific); //Cheaty spaces to make it all line up
                
                ImGui.Checkbox($"Attempt to preserve penumbra", ref C.StickyPenumbra);
            }

            ImGui.Checkbox($"Don't force update on territory change if applied rules don't change", ref C.DontChangeOnTerritoryChange); // Concise and clear wording?
            ImGuiEx.HelpMarker("Please ensure \"Revert Manual Changes on Zone Change\" is unchecked in Glamourer Behavior Settings");

            /*ImGui.Checkbox($"Force update appearance on manual gear changes", ref C.UpdateGearChange);
            ImGuiEx.HelpMarker("This option impacts performance", EColor.OrangeBright, FontAwesomeIcon.ExclamationTriangle.ToIconString());*/
            ImGui.Separator();
            ImGui.Checkbox($"[Beta] Enable Incognito Mode (WORK IN PROGRESS, ONLY HIDES IN SOME PLACES YET)", ref C.NoNames);
            ImGuiEx.HelpMarker($"Replaces your character name with random animal name and your world name with random fantasy world name. Same name will always generate same counterparts, for you but not for other people. Additionally, hides text in input fields and shows temporary profile/preset ID instead of name.");
            ImGuiEx.HelpMarker($"Warning! No names will be censored in Log and Debug tabs and Dalamud.log! \nWarning! If you share configuration file AND censored name, original name CAN BE RESTORED. If you need to send configuration file and ensure that you remain anonymous, click Regenerate Censor Seed button, send configuration and click the button again.", ImGuiColors.DalamudOrange);
            
            ImGui.Checkbox($"Use only replacement words with same first letter as original when possible.", ref C.LesserCensor);
            
            if(ImGui.Button("Regenerate Censor Seed"))
            {
                C.CensorSeed = Guid.NewGuid().ToString();
            }
            ImGuiEx.HelpMarker($"Censored names will change upon pressing this button.");

            ImGuiEx.CheckboxInverted($"Split base classes and jobs", ref C.UnifyJobs);

            ImGui.Checkbox("Autofill empty preset name with first selected plugin's option name upon selecting it", ref C.AutofillFromGlam);
            ImGuiGroup.EndGroupBox();
        }

        if(ImGuiGroup.BeginGroupBox("Configure rule conditions"))
        {
            ImGuiEx.TextWrapped($"Enable extra conditions or disable unused for convenience and performance boost.");
            ImGuiEx.EzTableColumns("extras", [
                () => ImGui.Checkbox($"State", ref C.Cond_State),
                () => ImGui.Checkbox($"Biome", ref C.Cond_Biome),
                () => ImGui.Checkbox($"Weather", ref C.Cond_Weather),
                () => ImGui.Checkbox($"Time", ref C.Cond_Time),
                () => ImGui.Checkbox($"Zone group", ref C.Cond_ZoneGroup),
                () => ImGui.Checkbox($"Zone", ref C.Cond_Zone),
                () => ImGui.Checkbox($"House", ref C.Cond_House),
                () => ImGui.Checkbox($"Emote", ref C.Cond_Emote),
                () => ImGui.Checkbox($"Job", ref C.Cond_Job),
                () => ImGui.Checkbox($"World", ref C.Cond_World),
                () => ImGui.Checkbox($"Gearset", ref C.Cond_Gearset),
                () => ImGui.Checkbox($"Nearby Players", ref C.Cond_Players),
                () => ImGui.Checkbox($"Online Status", ref C.Cond_OnlineStatus),
                () => ImGui.Checkbox($"Mount", ref C.Cond_Mount),
                () => ImGui.Checkbox($"Delays", ref C.Cond_Delay),
            ],
                (int)(ImGui.GetContentRegionAvail().X / 180f), ImGuiTableFlags.BordersInner);
            if(C.Cond_Time)
            {
                ImGui.Separator();
                ImGui.Checkbox("Enable Precise Time", ref C.Cond_Time_Precise);
                if(C.Cond_Time_Precise)
                {
                    ImGui.SameLine();
                    if(ImGui.Button("Convert all Simple Times to Precise Times") && ImGui.GetIO().KeyCtrl)
                    {
                        ConvertTimeRules();
                    }
                    ImGuiEx.Tooltip("Hold CTRL+Click, deletes all current Precise Times");
                }
            }
            else
            {
                C.Cond_Time_Precise = false;
            }

            if (P.ConditionsManager.conditions.Count > 0)
            {
	            ImGuiEx.TextWrapped("Enable extra conditions provided by other plugins.");
	            ImGuiEx.EzTableColumns("extrasFromPlugins", P.ConditionsManager.conditions.SelectMany(source =>
		            {
			            return source.Value.Select<KeyValuePair<string, ExtraCondition>, Action>(condition =>
			            {
				            return () =>
				            {
					            bool active = C.Extra_Conditions[source.Key][condition.Key];
					            ImGui.Checkbox(condition.Value.label, ref active);
					            C.Extra_Conditions[source.Key][condition.Key] = active;
				            };
			            });
		            }).ToArray()
	            );
            }
            ImGuiGroup.EndGroupBox();
        }

        if(ImGuiGroup.BeginGroupBox("Integrations"))
        {
            ImGuiEx.Text($"Here you can individually enable/disable plugin integrations and configure appropriate related settings.");
            //glam

            ImGui.Checkbox("Glamourer", ref C.EnableGlamourer);
            DrawApiCheck(P.GlamourerManager.Api);
            
            ImGuiEx.TextV($"DynamicBridge behavior when no Glamourer rule is found:");
            ImGui.SameLine();
            
            ImGuiEx.SetNextItemWidthScaled(200f);
            ImGuiEx.EnumCombo("##dbglamdef", ref C.GlamNoRuleBehaviour, GlamourerNoRuleBehaviorNames);
            if(C.ManageGlamourerAutomation)
            {
                if(C.GlamNoRuleBehaviour != GlamourerNoRuleBehavior.RevertToAutomation)
                {
                    ImGuiEx.HelpMarker("Revert to Automation is recommended if you are using Glamourer automation.", ImGuiColors.DalamudRed, FontAwesomeIcon.ExclamationTriangle.ToIconString());
                }
            }
            
            ImGui.Checkbox("Pause Glamourer automation sets for this character", ref C.ManageGlamourerAutomation);
            ImGuiEx.HelpMarker("While a DynamicBridge design is active, matching sets are paused for everyone in them. Keep NPCs and other characters in separate sets to keep their automation running.");
            if(C.EnableGlamourer && P.GlamourerManager.Api.Ready)
            {
                var global = P.GlamourerManager.Reflector.GetAutomationGlobalState();
                var character = global == true && !C.ManageGlamourerAutomation ? P.GlamourerManager.Reflector.GetAutomationStatusForChara() : false;
                if(global == null || character == null)
                {
                    ImGuiEx.HelpMarker("Could not verify Glamourer automation. Check the global and character settings in Glamourer.", ImGuiColors.DalamudYellow, FontAwesomeIcon.ExclamationTriangle.ToIconString());
                }
                else if(global == true && character == true && !C.ManageGlamourerAutomation)
                {
                    ImGuiEx.HelpMarker("Glamourer automation is active for this character. Enable this option to pause matching sets while using DynamicBridge designs.", ImGuiColors.DalamudRed, FontAwesomeIcon.ExclamationTriangle.ToIconString());
                }
            }
            
            ImGui.Checkbox("Revert character before restoring automation", ref C.RevertBeforeAutomationRestore);
            
            ImGui.Checkbox("Revert character before applying rule", ref C.RevertGlamourerBeforeApply);


            ImGui.Separator();

            //customize

            ImGui.Checkbox("Customize+", ref C.EnableCustomize);
            DrawPluginCheck("CustomizePlus", "2.0.2.3");

            //honorific

            ImGui.Checkbox("Honorific", ref C.EnableHonorific);
            DrawPluginCheck("Honorific", "1.4.2.0");
            
            ImGui.Checkbox($"Allow selecting titles registered for other characters", ref C.HonotificUnfiltered);

            //penumbra
            ImGui.Checkbox("Penumbra", ref C.EnablePenumbra);
            DrawApiCheck(P.PenumbraManager.Api);

            //moodles
            ImGui.Checkbox("Moodles", ref C.EnableMoodles);
            DrawPluginCheck("Moodles", "1.0.0.15");

            //loci
            ImGui.Checkbox("Loci", ref C.EnableLoci);
            DrawPluginCheck("Loci", "0.0.2.0");

            ImGuiGroup.EndGroupBox();
        }

        if(ImGuiGroup.BeginGroupBox("About"))
        {
            GuiAbout.Draw();
            ImGuiGroup.EndGroupBox();
        }
    }

    private static void ConvertTimeRules()
    {
        foreach(var profile in C.ProfilesL)
        {
            foreach(var rule in profile.Rules)
            {
                rule.Precise_Times = [
                    new TimelineSegment(0f / 24, 5f / 24, rule.Not.Times.Contains(ETime.Night) ? 2 : rule.Times.Contains(ETime.Night) ? 1 : 0),
                    new TimelineSegment(5f / 24, 7f / 24, rule.Not.Times.Contains(ETime.Dawn) ? 2 : rule.Times.Contains(ETime.Dawn) ? 1 : 0),
                    new TimelineSegment(7f / 24, 12f / 24, rule.Not.Times.Contains(ETime.Morning) ? 2 : rule.Times.Contains(ETime.Morning) ? 1 : 0),
                    new TimelineSegment(12f / 24, 17f / 24, rule.Not.Times.Contains(ETime.Day) ? 2 : rule.Times.Contains(ETime.Day) ? 1 : 0),
                    new TimelineSegment(17f / 24, 19f / 24, rule.Not.Times.Contains(ETime.Dusk) ? 2 : rule.Times.Contains(ETime.Dusk) ? 1 : 0),
                    new TimelineSegment(19f / 24, 22f / 24, rule.Not.Times.Contains(ETime.Evening) ? 2 : rule.Times.Contains(ETime.Evening) ? 1 : 0),
                    new TimelineSegment(22f / 24, 24f / 24, rule.Not.Times.Contains(ETime.Night) ? 2 : rule.Times.Contains(ETime.Night) ? 1 : 0)
                ];
            }
        }
    }

    private static void DrawApiCheck(IPC.AppearanceProvider api)
    {
        ImGui.SameLine();
        ImGuiEx.Text(api.Ready ? EColor.GreenBright : EColor.RedBright, api.Status);
        if(api.Error != null)
        {
            ImGuiEx.TextWrapped(ImGuiColors.DalamudYellow, api.Error);
        }
    }

    private static void DrawPluginCheck(string name, string minVersion = "0.0.0.0")
    {
        ImGui.SameLine();
        var plugin = Svc.PluginInterface.InstalledPlugins.FirstOrDefault(x => x.InternalName == name && x.IsLoaded);
        if(plugin == null)
        {
            ImGui.PushFont(UiBuilder.IconFont);
            ImGuiEx.Text(EColor.RedBright, "\uf00d");
            ImGui.PopFont();
            ImGui.SameLine();
            ImGuiEx.Text($"not installed");
        }
        else
        {
            if(plugin.Version < Version.Parse(minVersion))
            {
                ImGui.PushFont(UiBuilder.IconFont);
                ImGuiEx.Text(EColor.RedBright, "\uf00d");
                ImGui.PopFont();
                ImGui.SameLine();
                ImGuiEx.Text($"unsupported version");
            }
            else
            {
                ImGui.PushFont(UiBuilder.IconFont);
                ImGuiEx.Text(EColor.GreenBright, FontAwesomeIcon.Check.ToIconString());
                ImGui.PopFont();
            }
        }
    }
}
