using DynamicBridge.Configuration;
using DynamicBridge.IPC.Honorific;
using ECommons.Configuration;
using Newtonsoft.Json;
using System.Data;

namespace DynamicBridge.Gui;

public static class GuiPresets
{
    private static string[] Filters = ["", "", "", "", "", "", "", "", "", "", "", "", "", "", ""];
    private static bool[] OnlySelected = new bool[15];
    private static ImGuiEx.RealtimeDragDrop<Preset> DragDrop = new("MovePresetItem", (x) => x.GUID);
    private static bool Focus = false;
    private static string Open = null;
    public static void DrawUser()
    {
        if(UI.Profile != null)
        {
            DrawProfile(UI.Profile, true, true, false);
        }
        else
        {
            UI.ProfileSelectorCommon();
        }
    }

    public static void DrawGlobal()
    {
        DrawProfile(C.GlobalProfile, false, false, true);
    }

    private static void DrawProfile(Profile currentProfile, bool drawFallback, bool drawHeader, bool drawGlobalSection)
    {
        currentProfile.GetPresetsListUnion().Each(f => f.RemoveAll(x => x == null));

        void Buttons()
        {
            if(ImGuiEx.IconButton(FontAwesomeIcon.Plus))
            {
                if(Open != null && currentProfile.PresetsFolders.TryGetFirst(x => x.GUID == Open, out var open))
                {
                    open.Presets.Add(new());
                }
                else
                {
                    currentProfile.Presets.Add(new());
                }
            }
            ImGuiEx.Tooltip("Add new empty preset into default or focused folder");
            ImGui.SameLine();
            if(ImGuiEx.IconButton(FontAwesomeIcon.Paste))
            {
                try
                {
                    var folder = EzConfig.DefaultSerializationFactory.Deserialize<PresetFolder>(Paste()) ?? throw new NullReferenceException();
                    if(folder.Presets.Count == 0) throw new InvalidOperationException();
                    currentProfile.PresetsFolders.Add(folder);
                }
                catch(Exception ex)
                {
                    ex.LogDebug();
                    try
                    {
                        var str = (EzConfig.DefaultSerializationFactory.Deserialize<Preset>(Paste()));
                        if(str != null)
                        {
                            if(Open != null && currentProfile.PresetsFolders.TryGetFirst(x => x.GUID == Open, out var open))
                            {
                                open.Presets.Add(str);
                            }
                            else
                            {
                                currentProfile.Presets.Add(str);
                            }
                        }
                        else
                        {
                            Notify.Error("Could not import from clipboard");
                        }
                    }
                    catch(Exception e)
                    {
                        Notify.Error(e.Message);
                    }
                }
            }
            ImGuiEx.Tooltip($"Paste previously copied preset or folder from clipboard");
            ImGui.SameLine();

            if(ImGuiEx.IconButton(FontAwesomeIcon.FolderPlus))
            {
                currentProfile.PresetsFolders.Add(new() { Name = $"Preset folder {currentProfile.PresetsFolders.Count + 1}" });
            }
            ImGuiEx.Tooltip("Add new preset folder");

            ImGui.SameLine();

        }

        void RightButtons()
        {
            /*ImGui.PushFont(UiBuilder.IconFont);
            ImGuiEx.ButtonCheckbox(FontAwesomeIcon.SearchPlus.ToIconString(), ref Focus);
            ImGui.PopFont();
            ImGuiEx.Tooltip("Toggle focus mode. While focus mode active, only one selected folder will be visible.");
            ImGui.SameLine();*/
            UI.ForceUpdateButton();
            ImGui.SameLine();
        }

        if(drawHeader)
        {
            UI.ProfileSelectorCommon(Buttons, RightButtons);
        }
        else
        {
            ImGuiEx.RightFloat(RightButtons);
            Buttons();
            ImGui.SameLine();
            ImGuiEx.TextWrapped($"Global Presets are available for use on each of your characters.");
        }

        string newOpen = null;

        if(!Focus || Open == "" || Open == null)
        {
            if(ImGuiEx.TreeNode($"Main presets##global", ImGuiTreeNodeFlags.DefaultOpen))
            {
                CollapsingHeaderClicked(currentProfile, -1, null);
                newOpen = "";
                if(DragDrop.AcceptPayload(out var result, ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect))
                {
                    DragDropUtils.AcceptFolderDragDrop(currentProfile, result, currentProfile.Presets);
                }
                DrawPresets(currentProfile, currentProfile.Presets, out var postAction, "", false, drawGlobalSection);
                ImGui.TreePop();
                postAction?.Invoke();
            }
            else
            {
                CollapsingHeaderClicked(currentProfile, -1, null);
                if(DragDrop.AcceptPayload(out var result, ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect))
                {
                    DragDropUtils.AcceptFolderDragDrop(currentProfile, result, currentProfile.Presets);
                }
            }
        }

        for(var presetFolderIndex = 0; presetFolderIndex < currentProfile.PresetsFolders.Count; presetFolderIndex++)
        {
            var presetFolder = currentProfile.PresetsFolders[presetFolderIndex];
            if(Focus && Open != presetFolder.GUID && Open != null) continue;
            if(presetFolder.HiddenFromSelection)
            {
                ImGuiEx.RightFloat($"RFCHP{presetFolder.GUID}", () => ImGuiEx.Text(ImGuiColors.DalamudGrey, "Hidden from rules"));
            }
            if(ImGuiEx.TreeNode($"{presetFolder.Name}###presetfolder{presetFolder.GUID}"))
            {
                newOpen = presetFolder.GUID;
                CollapsingHeaderClicked(currentProfile, presetFolderIndex, presetFolder);
                if(DragDrop.AcceptPayload(out var result, ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect))
                {
                    DragDropUtils.AcceptFolderDragDrop(currentProfile, result, presetFolder.Presets);
                }
                DrawPresets(currentProfile, presetFolder.Presets, out var postAction, presetFolder.GUID, false, drawGlobalSection);
                ImGui.TreePop();
                postAction?.Invoke();
            }
            else
            {
                CollapsingHeaderClicked(currentProfile, presetFolderIndex, presetFolder);
                if(DragDrop.AcceptPayload(out var result, ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect))
                {
                    DragDropUtils.AcceptFolderDragDrop(currentProfile, result, presetFolder.Presets);
                }
            }
        }
        if(drawFallback)
        {
            if(ImGuiEx.TreeNode($"Fallback preset"))
            {
                DrawPresets(currentProfile, [currentProfile.FallbackPreset], out _, $"FallbackPreset-8c680b09-acd0-43ab-9413-26a4e38841fc", true, drawGlobalSection);
                ImGui.TreePop();
            }
        }
        Open = newOpen;
    }

    private static void CollapsingHeaderClicked(Profile profile, int presetFolderIndex, PresetFolder presetFolder)
    {
        if(ImGui.IsItemHovered() && ImGui.IsItemClicked(ImGuiMouseButton.Right)) ImGui.OpenPopup($"Folder{presetFolder?.GUID}");
        if(ImGui.BeginPopup($"Folder{presetFolder?.GUID}"))
        {
            if(presetFolder != null)
            {
                ImGuiEx.SetNextItemWidthScaled(150f);
                ImGui.InputTextWithHint("##name", "Folder name", ref presetFolder.Name, 200);
                if(ImGui.Selectable("Export to clipboard"))
                {
                    Copy(EzConfig.DefaultSerializationFactory.Serialize(presetFolder, false));
                }
                if(presetFolder.HiddenFromSelection)
                {
                    if(ImGui.Selectable("Show in Rules section")) presetFolder.HiddenFromSelection = false;
                }
                else
                {
                    if(ImGui.Selectable("Hide from Rules section")) presetFolder.HiddenFromSelection = true;
                }
                if(ImGui.Selectable("Move up", false, ImGuiSelectableFlags.DontClosePopups) && presetFolderIndex > 0)
                {
                    (profile.PresetsFolders[presetFolderIndex], profile.PresetsFolders[presetFolderIndex - 1]) = (profile.PresetsFolders[presetFolderIndex - 1], profile.PresetsFolders[presetFolderIndex]);
                }
                if(ImGui.Selectable("Move down", false, ImGuiSelectableFlags.DontClosePopups) && presetFolderIndex < profile.PresetsFolders.Count - 1)
                {
                    (profile.PresetsFolders[presetFolderIndex], profile.PresetsFolders[presetFolderIndex + 1]) = (profile.PresetsFolders[presetFolderIndex + 1], profile.PresetsFolders[presetFolderIndex]);
                }
                ImGui.Separator();

                if(ImGui.BeginMenu("Delete folder..."))
                {
                    if(ImGui.Selectable("...and move profiles to default folder (Hold CTRL)"))
                    {
                        if(ImGuiEx.Ctrl)
                        {
                            new TickScheduler(() =>
                            {
                                foreach(var x in presetFolder.Presets)
                                {
                                    profile.Presets.Add(x);
                                }
                                profile.PresetsFolders.Remove(presetFolder);
                            });
                        }
                    }
                    if(ImGui.Selectable("...and delete included profiles (Hold CTRL+SHIFT)"))
                    {
                        if(ImGuiEx.Ctrl && ImGuiEx.Shift)
                        {
                            new TickScheduler(() => profile.PresetsFolders.Remove(presetFolder));
                        }
                    }
                    ImGui.EndMenu();
                }
            }
            else
            {
                if(ImGui.Selectable("Export to clipboard"))
                {
                    Copy(EzConfig.DefaultSerializationFactory.Serialize(new PresetFolder() { Name = "Exported Default Folder", Presets = profile.Presets}, false));
                }
            }

                ImGui.EndPopup();
        }
        else
        {
            if(!ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            {
                ImGuiEx.Tooltip("Right-click to open context menu");
            }
        }
    }

    private static void SetWidthNextImGuiWithButtonToRight(FontAwesomeIcon icon)
    {
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - (ImGui.CalcTextSize(icon.ToIconString()).X + ImGui.GetStyle().ItemSpacing.X * 3));
    }

    private static void DrawPresets(Profile currentProfile, List<Preset> presetList, out Action postAction, string extraID, bool isFallback, bool isGlobal)
    {
        postAction = null;
        var cnt = 3;
        if(C.EnableHonorific) cnt++;
        if(C.EnableCustomize) cnt++;
        if(C.EnableGlamourer) cnt++;
        if(C.EnablePenumbra) cnt++;
        if(C.EnableMoodles) cnt++;
        if(C.EnableLoci) cnt++;
        DragDrop.Begin();
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, Utils.CellPadding);
        if(ImGui.BeginTable($"##presets{extraID}", cnt, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.Resizable | ImGuiTableFlags.Reorderable))
        {
            ImGui.TableSetupColumn("  ", ImGuiTableColumnFlags.NoResize | ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoSort);
            ImGui.TableSetupColumn("Name");
            if(C.EnableGlamourer) ImGui.TableSetupColumn("Glamourer");
            if(C.EnableCustomize) ImGui.TableSetupColumn("Customize+");
            if(C.EnableHonorific) ImGui.TableSetupColumn("Honorific");
            if(C.EnablePenumbra) ImGui.TableSetupColumn("Penumbra");
            if(C.EnableMoodles) ImGui.TableSetupColumn("Moodles");
            if(C.EnableLoci) ImGui.TableSetupColumn("Loci");
            ImGui.TableSetupColumn(" ", ImGuiTableColumnFlags.NoResize | ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableHeadersRow();

            var isStaticExists = currentProfile.IsStaticExists() && !isFallback;

            for(var i = 0; i < presetList.Count; i++)
            {
                var filterCnt = 0;

                void FiltersSelection()
                {
                    ImGui.SetWindowFontScale(0.8f);
                    ImGuiEx.SetNextItemFullWidth();
                    ImGui.InputTextWithHint($"##fltr{filterCnt}", "Filter...", ref Filters[filterCnt], 50);
                    ImGui.Checkbox($"Only selected##{filterCnt}", ref OnlySelected[filterCnt]);
                    ImGui.SetWindowFontScale(1f);
                    ImGui.Separator();
                }

                var preset = presetList[i];

                ImGui.PushID(preset.GUID);

                if(isStaticExists)
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, preset.IsStatic ? ImGuiColors.DalamudOrange : ImGuiColors.DalamudGrey);
                }
                ImGui.TableNextRow();
                DragDrop.SetRowColor(preset.GUID);
                ImGui.TableNextColumn();
                //Sorting
                if(isFallback)
                {
                    ImGuiEx.TextV(" ");
                    ImGuiEx.HelpMarker($"Values from this preset will be used as default in current profile.");
                }
                else
                {
                    DragDrop.NextRow();
                    if(ImGui.RadioButton("##static", preset.IsStatic))
                    {
                        preset.IsStatic = !preset.IsStatic;
                        if(preset.IsStatic)
                        {
                            currentProfile.SetStatic(preset);
                        }
                        P.ForceUpdate = true;
                    }
                    ImGuiEx.Tooltip("Set this preset as static, applying it unconditionally on this character disregarding any rules.");
                    ImGui.SameLine();
                    var moveIndex = i;
                    DragDrop.DrawButtonDummy(preset.GUID, (payload) =>
                    {
                        DragDropUtils.AcceptProfileDragDrop(currentProfile, payload, presetList, moveIndex);
                    });

                    ImGui.SameLine();
                    if(ImGuiEx.IconButton(FontAwesomeIcon.CaretDown))
                    {
                        ImGui.OpenPopup($"MoveTo##{preset.GUID}");
                    }
                    if(ImGui.BeginPopup($"MoveTo##{preset.GUID}"))
                    {
                        if(ImGui.Selectable("- Main folder -", currentProfile.Presets.Any(x => x.GUID == preset.GUID)))
                        {
                            DragDropUtils.MovePresetToList(currentProfile, preset.GUID, currentProfile.Presets);
                        }
                        foreach(var x in currentProfile.PresetsFolders)
                        {
                            if(ImGui.Selectable($"{x.Name}##{x.GUID}", x.Presets.Any(x => x.GUID == preset.GUID)))
                            {
                                DragDropUtils.MovePresetToList(currentProfile, preset.GUID, x.Presets);
                            }
                        }
                        ImGui.EndPopup();
                    }
                }

                ImGui.TableNextColumn();

                //name
                if(isFallback)
                {
                    ImGuiEx.TextV("Base Preset");
                }
                else
                {
                    var isEmpty = preset.Name == "";
                    var isNonUnique = currentProfile.GetPresetsUnion().Count(x => x.Name == preset.Name) > 1;
                    if(isEmpty)
                    {
                        ImGui.PushFont(UiBuilder.IconFont);
                        ImGuiEx.Text(ImGuiColors.DalamudRed, Utils.IconWarning);
                        ImGui.PopFont();
                        ImGuiEx.Tooltip("Name can not be empty");
                        ImGui.SameLine();
                    }
                    else if(isNonUnique)
                    {
                        ImGui.PushFont(UiBuilder.IconFont);
                        ImGuiEx.Text(ImGuiColors.DalamudRed, Utils.IconWarning);
                        ImGui.PopFont();
                        ImGuiEx.Tooltip("Name must be unique");
                        ImGui.SameLine();
                    }
                    ImGuiEx.SetNextItemFullWidth();
                    ImGui.InputTextWithHint("##name", "Preset name", ref preset.Name, 100, Utils.CensorFlags);
                }


                //Glamourer
                {
                    if(C.EnableGlamourer)
                    {
                        ImGui.TableNextColumn();
                        if(C.StickyGlamourer && C.Sticky)
                        {
                            SetWidthNextImGuiWithButtonToRight(FontAwesomeIcon.Dice);
                        }
                        else
                        {
                            ImGuiEx.SetNextItemFullWidth();
                        }
                        if(ImGui.BeginCombo("##glamour", ((string[])[.. preset.Glamourer.Select(P.GlamourerManager.TransformName), .. preset.ComplexGlamourer]).PrintRange(out var fullList, "- None -"), C.ComboSize))
                        {
                            if(ImGui.IsWindowAppearing()) Utils.ResetCaches();
                            FiltersSelection();
                            ImGui.PushStyleVar(ImGuiStyleVar.IndentSpacing, Utils.IndentSpacing);
                            var noresults = true;
                            // normal
                            {
                                List<(string[], Action)> items = [];
                                var designs = P.GlamourerManager.GetDesigns().OrderBy(x => P.GlamourerManager.TransformName(x.Identifier.ToString()));
                                var selected = preset.Glamourer.ToLookup(P.GlamourerManager.Resolve);
                                if(!P.GlamourerManager.Api.Ready)
                                {
                                    ImGuiEx.Text(ImGuiColors.DalamudYellow, "Glamourer designs unavailable. Saved selections are shown below.");
                                }
                                foreach(var x in designs)
                                {
                                    var name = x.Name;
                                    var id = selected[x.Identifier].FirstOrDefault() ?? x.Identifier.ToString();
                                    var fullPath = P.GlamourerManager.GetFullPath(x.Identifier.ToString());
                                    var transformedName = P.GlamourerManager.TransformName(x.Identifier.ToString());
                                    if(currentProfile.Pathes.Count > 0 && !fullPath.StartsWithAny(currentProfile.Pathes)) continue;
                                    if(Filters[filterCnt].Length > 0 && !transformedName.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                                    var contains = preset.Glamourer.Contains(id);
                                    if(OnlySelected[filterCnt] && !contains) continue;
                                    items.Add((transformedName.SplitDirectories()[0..^1], () =>
                                    {
                                        if(Utils.CollectionSelectable(contains ? Colors.TabGreen : null, $"{name}  ##{x.Identifier}", id, preset.Glamourer))
                                        {
                                            preset.StickyRandomG = Random.Shared.Next(0, preset.Glamourer.Count + preset.ComplexGlamourer.Count);
                                            if(C.AutofillFromGlam && preset.Name == "" && preset.Glamourer.Contains(id)) preset.Name = name;
                                            if(C.AutoApplyOnChange)
                                            {
                                                P.ForceUpdate = true;
                                            }
                                        }
                                        if(ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Middle))
                                        {
                                            if(contains)
                                            {
                                                preset.StickyRandomG = preset.Glamourer.IndexOf(id);
                                                P.ForceUpdate = true;
                                            }
                                        }
                                    }

                                    ));
                                    noresults = false;
                                }
                                foreach(var x in selected[null])
                                {
                                    items.Add(([], () =>
                                    {
                                        if(Utils.CollectionSelectable(P.GlamourerManager.Api.Ready ? ImGuiColors.DalamudRed : ImGuiColors.DalamudYellow, $"{x}", x, preset.Glamourer, true))
                                        {
                                            preset.StickyRandomG = Random.Shared.Next(0, preset.Glamourer.Count + preset.ComplexGlamourer.Count);
                                            if(C.AutoApplyOnChange)
                                            {
                                                P.ForceUpdate = true;
                                            }
                                        }
                                    }

                                    ));
                                }
                                Utils.DrawFolder(items);
                            }

                            //complex
                            {
                                List<(string[], Action)> items = [];
                                var designs = C.ComplexGlamourerEntries;
                                ImGui.PushStyleColor(ImGuiCol.Text, EColor.YellowBright);
                                foreach(var x in designs)
                                {
                                    var name = x.Name;
                                    if(Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                                    if(OnlySelected[filterCnt] && !preset.ComplexGlamourer.Contains(name)) continue;
                                    var contains = preset.ComplexGlamourer.Contains(name);
                                    items.Add((name.SplitDirectories()[0..^1], () =>
                                    {
                                        if(Utils.CollectionSelectable(contains ? Colors.TabYellow : null, $"{name}##{x.GUID}", name, preset.ComplexGlamourer))
                                        {
                                            preset.StickyRandomG = Random.Shared.Next(0, preset.Glamourer.Count + preset.ComplexGlamourer.Count);
                                            if(C.AutofillFromGlam && preset.Name == "" && preset.ComplexGlamourer.Contains(name)) preset.Name = name;
                                            if(C.AutoApplyOnChange)
                                            {
                                                P.ForceUpdate = true;
                                            }
                                        }
                                    }
                                    ));
                                    noresults = false;
                                }
                                ImGui.PopStyleColor();
                                foreach(var x in preset.ComplexGlamourer)
                                {
                                    if(designs.Any(d => d.Name == x)) continue;
                                    items.Add(([], () =>
                                    {
                                        if(Utils.CollectionSelectable(ImGuiColors.DalamudRed, $"{x}", x, preset.ComplexGlamourer, true))
                                        {
                                            preset.StickyRandomG = Random.Shared.Next(0, preset.Glamourer.Count + preset.ComplexGlamourer.Count);
                                            if(C.AutoApplyOnChange)
                                            {
                                                P.ForceUpdate = true;
                                            }
                                        }
                                    }

                                    ));
                                }
                                if(items.Count > 0)
                                {
                                    if(ImGuiEx.TreeNode(Colors.TabYellow, "Layered Designs"))
                                    {
                                        Utils.DrawFolder(items);
                                        ImGui.TreePop();
                                    }
                                }
                            }

                            if(noresults && Filters[filterCnt].Length == 0) OnlySelected[filterCnt] = false;
                            ImGui.PopStyleVar();

                            ImGui.EndCombo();
                        }
                        if(fullList != null) ImGuiEx.Tooltip(UI.RandomNotice + fullList);

                        //Add random Glamourer Button
                        if(C.StickyGlamourer && C.Sticky)
                        {
                            ImGui.SameLine();
                            if(ImGuiEx.IconButton(FontAwesomeIcon.Dice, "GlamourerButton"))
                            {
                                if(preset.Glamourer.Count + preset.ComplexGlamourer.Count > 1)
                                {
                                    var old = preset.StickyRandomG;
                                    preset.StickyRandomG = Random.Shared.Next(0, preset.Glamourer.Count + preset.ComplexGlamourer.Count);
                                    P.ForceUpdate = true;
                                    if(preset.StickyRandomG == old)
                                    {
                                        preset.StickyRandomG = (preset.StickyRandomG + 1) % (preset.Glamourer.Count + preset.ComplexGlamourer.Count);
                                    }
                                    ;
                                }
                                else { preset.StickyRandomG = 0; }
                            }
                            ImGuiEx.Tooltip($"Randomize Glamourer Used.");
                        }
                        filterCnt++;
                    }
                }


                //customize+
                {
                    if(C.EnableCustomize)
                    {
                        var noresults = true;
                        ImGui.TableNextColumn();
                        if(isGlobal)
                        {
                            ImGuiEx.HelpMarker("All registered profiles are displayed in global profile, but only ones that are assigned to your current character will be used.", EColor.OrangeBright, FontAwesomeIcon.ExclamationTriangle.ToIconString(), false);
                            ImGui.SameLine();
                        }
                        if(C.StickyCustomize && C.Sticky)
                        {
                            SetWidthNextImGuiWithButtonToRight(FontAwesomeIcon.Dice);
                        }
                        else
                        {
                            ImGuiEx.SetNextItemFullWidth();
                        }
                        if(ImGui.BeginCombo("##customize", preset.Customize.Select(P.CustomizePlusManager.TransformName).PrintRange(out var fullList, "- None -"), C.ComboSize))
                        {
                            ImGui.PushStyleVar(ImGuiStyleVar.IndentSpacing, Utils.IndentSpacing);
                            if(ImGui.IsWindowAppearing()) Utils.ResetCaches();
                            FiltersSelection();
                            var profiles = P.CustomizePlusManager.GetProfiles(isGlobal ? null : currentProfile.Characters.Select(Utils.GetCharaNameFromCID)).OrderBy(x => P.CustomizePlusManager.TransformName($"{x.UniqueId}")).ToArray();
                            var selected = preset.Customize.ToLookup(x => Guid.TryParse(x, out var id) ? id : (Guid?)null);
                            List<(string[], Action)> items = [];
                            foreach(var x in profiles)
                            {
                                var id = selected[x.UniqueId].FirstOrDefault() ?? x.UniqueId.ToString();
                                var name = P.CustomizePlusManager.TransformName($"{x.UniqueId}");
                                var fullPath = P.CustomizePlusManager.GetFullPath($"{x.UniqueId}");
                                if(currentProfile.CustomizePathes.Count > 0 && !fullPath.StartsWithAny(currentProfile.CustomizePathes)) continue;
                                if(Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                                var contains = preset.Customize.Contains(id);
                                if(OnlySelected[filterCnt] && !contains)
                                {
                                    continue;
                                }
                                items.Add((name.SplitDirectories()[0..^1], () =>
                                {
                                    if(Utils.CollectionSelectable(contains ? Colors.TabGreen : null, $"{name}  ##{x.UniqueId}", id, preset.Customize))
                                    {
                                        preset.StickyRandomC = Random.Shared.Next(0, preset.CustomizeFiltered().ToArray().Length);
                                        if(C.AutofillFromGlam && preset.Name == "" && preset.Customize.Contains(id))
                                        {
                                            preset.Name = name;
                                        }
                                    }
                                    if(ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Middle))
                                    {
                                        if(contains)
                                        {
                                            var index = preset.CustomizeFiltered().ToList().IndexOf(id);
                                            if(index >= 0)
                                            {
                                                preset.StickyRandomC = index;
                                                P.ForceUpdate = true;
                                            }
                                        }
                                    }
                                }

                                ));
                                noresults = false;
                            }
                            foreach(var x in preset.Customize)
                            {
                                if(Guid.TryParse(x, out var guid) && profiles.Any(d => d.UniqueId == guid))
                                {
                                    continue;
                                }
                                items.Add(([], () =>
                                {
                                    if(Utils.CollectionSelectable(ImGuiColors.DalamudRed, $"{x}", x, preset.Customize, true))
                                    {
                                        preset.StickyRandomC = Random.Shared.Next(0, preset.CustomizeFiltered().ToArray().Length);
                                    }
                                }

                                ));
                            }
                            if(noresults && Filters[filterCnt].Length == 0) OnlySelected[filterCnt] = false;
                            Utils.DrawFolder(items);
                            ImGui.PopStyleVar();
                            ImGui.EndCombo();
                        }
                        if(fullList != null) ImGuiEx.Tooltip(UI.RandomNotice + fullList);
                        //Add random Customize+ Button
                        if(C.StickyCustomize && C.Sticky)
                        {
                            ImGui.SameLine();
                            if(ImGuiEx.IconButton(FontAwesomeIcon.Dice, "CustomizeButton"))
                            {
                                if(preset.CustomizeFiltered().ToArray().Length > 1)
                                {
                                    var old = preset.StickyRandomC;
                                    preset.StickyRandomC = Random.Shared.Next(0, preset.CustomizeFiltered().ToArray().Length);
                                    P.ForceUpdate = true;
                                    if(preset.StickyRandomC == old)
                                    {
                                        preset.StickyRandomC = (preset.StickyRandomC + 1) % preset.CustomizeFiltered().ToArray().Length;
                                    }
                                    ;
                                }
                                else { preset.StickyRandomC = 0; }
                            }
                            ImGuiEx.Tooltip($"Randomize Customize Used.");
                        }
                        filterCnt++;
                    }
                }


                //Honorific
                {
                    if(C.EnableHonorific)
                    {
                        var noresults = true;
                        ImGui.TableNextColumn();
                        if(isGlobal && !C.HonotificUnfiltered)
                        {
                            ImGuiEx.HelpMarker("All registered titles are displayed in global profile, but only ones that are assigned to your current character will be used UNLESS \"Allow selecting titles registered for other characters\" is enabled in settings.", EColor.OrangeBright, FontAwesomeIcon.ExclamationTriangle.ToIconString(), false);
                            ImGui.SameLine();
                        }
                        if(C.StickyHonorific && C.Sticky)
                        {
                            SetWidthNextImGuiWithButtonToRight(FontAwesomeIcon.Dice);
                        }
                        else
                        {
                            ImGuiEx.SetNextItemFullWidth();
                        }
                        if(ImGui.BeginCombo("##honorific", preset.Honorific.PrintRange(out var fullList, "- None -"), C.ComboSize))
                        {
                            ImGui.PushStyleVar(ImGuiStyleVar.IndentSpacing, Utils.IndentSpacing);
                            if(ImGui.IsWindowAppearing()) Utils.ResetCaches();
                            FiltersSelection();
                            IEnumerable<ulong> charas = C.HonotificUnfiltered || isGlobal ? C.SeenCharacters.Keys : currentProfile.Characters;
                            List<(string[], Action)> items = [];
                            List<TitleData> allTitles = [];
                            foreach(var chara in charas)
                            {
                                var titles = P.HonorificManager.GetTitleData([chara]).OrderBy(x => x.Title);
                                allTitles.AddRange(titles);
                                foreach(var x in titles)
                                {
                                    var name = x.Title;
                                    if(Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                                    if(OnlySelected[filterCnt] && !preset.Honorific.Contains(name)) continue;
                                    var contains = preset.Honorific.Contains(x.Title);
                                    var row = items.Count;
                                    items.Add(([Utils.GetCharaNameFromCID(chara)], () =>
                                    {
                                        if(Utils.CollectionSelectable(contains ? Colors.TabGreen : null, $"{name}  ##{chara}-{row}", x.Title, preset.Honorific))
                                        {
                                            preset.StickyRandomH = Random.Shared.Next(0, preset.HonorificFiltered().ToArray().Length);
                                            if(C.AutofillFromGlam && preset.Name == "" && preset.Honorific.Contains(x.Title)) preset.Name = name;
                                        }
                                        if(ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Middle))
                                        {
                                            if(contains)
                                            {
                                                var index = preset.HonorificFiltered().ToList().IndexOf(x.Title);
                                                if(index >= 0)
                                                {
                                                    preset.StickyRandomH = index;
                                                    P.ForceUpdate = true;
                                                }
                                            }
                                        }
                                    }

                                    ));
                                    noresults = false;
                                }
                            }
                            foreach(var x in preset.Honorific)
                            {
                                if(allTitles.Any(d => d.Title == x)) continue;
                                items.Add(([], () =>
                                {
                                    if(Utils.CollectionSelectable(ImGuiColors.DalamudRed, $"{x}", x, preset.Honorific, true))
                                    {
                                        preset.StickyRandomH = Random.Shared.Next(0, preset.HonorificFiltered().ToArray().Length);
                                    }
                                }

                                ));
                            }
                            if(noresults && Filters[filterCnt].Length == 0) OnlySelected[filterCnt] = false;
                            Utils.DrawFolder(items);
                            ImGui.PopStyleVar();
                            ImGui.EndCombo();
                        }
                        if(fullList != null) ImGuiEx.Tooltip(UI.RandomNotice + fullList);
                        //Add random Honorific Button
                        if(C.StickyHonorific && C.Sticky)
                        {
                            ImGui.SameLine();
                            if(ImGuiEx.IconButton(FontAwesomeIcon.Dice, "HonorificButton"))
                            {
                                if(preset.HonorificFiltered().ToArray().Length > 1)
                                {
                                    var old = preset.StickyRandomH;
                                    preset.StickyRandomH = Random.Shared.Next(0, preset.HonorificFiltered().ToArray().Length);
                                    P.ForceUpdate = true;
                                    if(preset.StickyRandomH == old)
                                    {
                                        preset.StickyRandomH = (preset.StickyRandomH + 1) % preset.HonorificFiltered().ToArray().Length;
                                    }
                                    ;
                                }
                                else { preset.StickyRandomH = 0; }
                            }
                            ImGuiEx.Tooltip($"Randomize Honorific Used.");
                        }
                        filterCnt++;
                    }

                }

                //Penumbra
                {
                    if(C.EnablePenumbra)
                    {
                        var noresults = true;
                        ImGui.TableNextColumn();
                        if(C.StickyPenumbra && C.Sticky)
                        {
                            SetWidthNextImGuiWithButtonToRight(FontAwesomeIcon.Dice);
                        }
                        else
                        {
                            ImGuiEx.SetNextItemFullWidth();
                        }
                        string fullList = null;
                        if(ImGui.BeginCombo("##penumbra", preset.PenumbraType != SpecialPenumbraAssignment.Use_Named_Collection ? preset.PenumbraType.ToString().Replace("_", " ") : preset.Penumbra.PrintRange(out fullList, "- None -"), C.ComboSize))
                        {
                            ImGui.PushStyleVar(ImGuiStyleVar.IndentSpacing, Utils.IndentSpacing);
                            if(ImGui.IsWindowAppearing()) Utils.ResetCaches();
                            ImGuiEx.Text($"Assignment Type:");
                            ImGuiEx.EnumCombo("##asstype", ref preset.PenumbraType);
                            if(preset.PenumbraType == SpecialPenumbraAssignment.Use_Named_Collection)
                            {
                                FiltersSelection();
                                var collections = P.PenumbraManager.GetCollectionEntries().OrderBy(x => x.Value).ToArray();
                                var selected = preset.Penumbra.ToLookup(P.PenumbraManager.GetGuidForCollection);
                                var names = collections.ToLookup(x => x.Value, StringComparer.OrdinalIgnoreCase);
                                if(!P.PenumbraManager.Api.Ready)
                                {
                                    ImGuiEx.Text(ImGuiColors.DalamudYellow, "Penumbra collections unavailable. Saved selections are shown below.");
                                }
                                List<(string[], Action)> items = [];
                                foreach(var x in collections)
                                {
                                    var name = x.Value;
                                    var duplicate = names[name].Count() > 1;
                                    var value = selected[x.Key].FirstOrDefault() ?? (duplicate ? x.Key.ToString() : name);
                                    var contains = preset.Penumbra.Contains(value);
                                    if(Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase))
                                    {
                                        continue;
                                    }
                                    if(OnlySelected[filterCnt] && !contains)
                                    {
                                        continue;
                                    }
                                    items.Add(([], () =>
                                    {
                                        var label = duplicate ? $"{name} ({x.Key})" : name;
                                        if(Utils.CollectionSelectable(contains ? Colors.TabGreen : null, $"{label}  ##{x.Key}", value, preset.Penumbra))
                                        {
                                            preset.StickyRandomP = Random.Shared.Next(0, preset.Penumbra.Count);
                                            if(C.AutofillFromGlam && preset.Name == "" && preset.Penumbra.Contains(value))
                                            {
                                                preset.Name = name;
                                            }
                                        }
                                        if(contains && ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Middle))
                                        {
                                            preset.StickyRandomP = preset.Penumbra.IndexOf(value);
                                            P.ForceUpdate = true;
                                        }
                                    }));
                                    noresults = false;
                                }
                                foreach(var x in selected[null])
                                {
                                    items.Add(([], () =>
                                    {
                                        if(Utils.CollectionSelectable(P.PenumbraManager.Api.Ready ? ImGuiColors.DalamudRed : ImGuiColors.DalamudYellow, $"{x}", x, preset.Penumbra, true))
                                        {
                                            preset.StickyRandomP = Random.Shared.Next(0, preset.Penumbra.Count);
                                        }
                                    }));
                                }
                                if(noresults && Filters[filterCnt].Length == 0) OnlySelected[filterCnt] = false;
                                Utils.DrawFolder(items);
                            }
                            ImGui.PopStyleVar();
                            ImGui.EndCombo();
                        }
                        if(fullList != null) ImGuiEx.Tooltip(UI.RandomNotice + fullList);
                        if(C.StickyPenumbra && C.Sticky)
                        {
                            ImGui.SameLine();
                            if(ImGuiEx.IconButton(FontAwesomeIcon.Dice, "PenumbraButton"))
                            {
                                if(preset.Penumbra.Count > 1)
                                {
                                    var old = preset.StickyRandomP;
                                    preset.StickyRandomP = Random.Shared.Next(0, preset.Penumbra.Count);
                                    P.ForceUpdate = true;
                                    if(preset.StickyRandomP == old)
                                    {
                                        preset.StickyRandomP = (preset.StickyRandomP + 1) % preset.Penumbra.Count;
                                    }
                                    ;
                                }
                                else { preset.StickyRandomP = 0; }
                            }
                            ImGuiEx.Tooltip($"Randomize Penumbra Used.");
                        }
                        filterCnt++;
                    }
                }

                //Moodles
                {
                    if(C.EnableMoodles)
                    {
                        var noresults = true;
                        ImGui.TableNextColumn();
                        ImGuiEx.SetNextItemFullWidth();
                        if(ImGui.BeginCombo("##moodles", preset.Moodles.Select(Utils.GetName).PrintRange(out var fullList, "- None -"), C.ComboSize))
                        {
                            ImGui.PushStyleVar(ImGuiStyleVar.IndentSpacing, Utils.IndentSpacing);
                            if(ImGui.IsWindowAppearing()) Utils.ResetCaches();
                            void ToggleMoodle(Vector4 selectedCol, Guid id, string name)
                            {
                                var cont = preset.Moodles.Any(x => x.Guid == id);
                                ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, Vector2.Zero);
                                if(ImGui.BeginTable($"{id}Moodle", 2, ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.SizingFixedFit))
                                {
                                    ImGui.PushFont(UiBuilder.IconFont);
                                    var size = ImGuiHelpers.GetButtonSize(FontAwesomeIcon.Link.ToIconString());
                                    ImGui.PopFont();
                                    ImGui.TableSetupColumn("Moodle", ImGuiTableColumnFlags.WidthStretch);
                                    ImGui.TableSetupColumn("Button", ImGuiTableColumnFlags.WidthFixed, size.X);
                                    ImGui.TableNextRow();
                                    ImGui.TableNextColumn();
                                    if(ImGuiEx.SelectableNode(cont ? selectedCol : null, name + "      ", ref cont, cont ? ImGuiTreeNodeFlags.Bullet : ImGuiTreeNodeFlags.Leaf))
                                    {
                                        if(cont)
                                        {
                                            preset.Moodles.Add(new(id, false));
                                            if(C.AutofillFromGlam && preset.Name == "") preset.Name = name;
                                        }
                                        else
                                        {
                                            new TickScheduler(() => preset.Moodles.RemoveAll(z => z.Guid == id));
                                        }
                                    }
                                    ImGui.TableNextColumn();
                                    if(cont)
                                    {
                                        var e = preset.Moodles.First(x => x.Guid == id);
                                        ImGui.PushFont(UiBuilder.IconFont);
                                        ImGuiEx.ButtonCheckbox(FontAwesomeIcon.Link.ToIconString(), ref e.Cancel, true);
                                        ImGui.PopFont();
                                        ImGuiEx.Tooltip($"Cancel this moodle(s) once preset is no longer applied");
                                    }
                                    ImGui.EndTable();
                                }
                                ImGui.PopStyleVar();
                            }

                            FiltersSelection();
                            var moodles = P.MoodlesManager.GetMoodles().OrderBy(x => x.FullPath);
                            var moodlePresets = P.MoodlesManager.GetPresets().OrderBy(x => x.FullPath);
                            if(ImGuiEx.TreeNode(Colors.TabGreen, "Moodles", ImGuiTreeNodeFlags.DefaultOpen))
                            {
                                List<(string[], Action)> items = [];
                                foreach(var x in moodles)
                                {
                                    var name = x.FullPath;
                                    if(Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                                    if(OnlySelected[filterCnt] && !preset.Moodles.Any(z => z.Guid == x.ID)) continue;
                                    if(currentProfile.MoodlesPathes.Count > 0 && !name.StartsWithAny(currentProfile.MoodlesPathes)) continue;
                                    var parts = name.SplitDirectories();
                                    items.Add((parts[0..^1], () => ToggleMoodle(Colors.TabGreen, x.ID, parts[^1])));
                                    noresults = false;
                                }
                                Utils.DrawFolder(items);
                                ImGui.TreePop();
                            }
                            if(ImGuiEx.TreeNode(Colors.TabYellow, "Moodle Presets", ImGuiTreeNodeFlags.DefaultOpen))
                            {
                                List<(string[], Action)> items = [];
                                foreach(var x in moodlePresets)
                                {
                                    var name = x.FullPath;
                                    if(Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                                    if(OnlySelected[filterCnt] && !preset.Moodles.Any(z => z.Guid == x.ID)) continue;
                                    if(currentProfile.MoodlesPathes.Count > 0 && !name.StartsWithAny(currentProfile.MoodlesPathes)) continue;
                                    var parts = name.SplitDirectories();
                                    items.Add((parts[0..^1], () => ToggleMoodle(Colors.TabYellow, x.ID, parts[^1])));
                                    noresults = false;
                                }
                                Utils.DrawFolder(items);
                                ImGui.TreePop();
                            }
                            foreach(var x in preset.Moodles)
                            {
                                if(moodles.Any(z => z.ID == x.Guid)) continue;
                                if(moodlePresets.Any(z => z.ID == x.Guid)) continue;
                                Utils.CollectionSelectable(ImGuiColors.DalamudRed, $"{x}", x, preset.Moodles, true);
                            }
                            if(noresults && Filters[filterCnt].Length == 0) OnlySelected[filterCnt] = false;
                            ImGui.PopStyleVar();
                            ImGui.EndCombo();
                        }
                        if(fullList != null) ImGuiEx.Tooltip("All of these Moodles/Presets will be applied:\n" + fullList);
                        filterCnt++;
                    }
                }

                //Loci
                {
                    if(C.EnableLoci)
                    {
                        var noresults = true;
                        ImGui.TableNextColumn();
                        ImGuiEx.SetNextItemFullWidth();
                        if(ImGui.BeginCombo("##loci", preset.LociData.Select(Utils.GetLociName).PrintRange(out var fullList, "- None -"), C.ComboSize))
                        {
                            ImGui.PushStyleVar(ImGuiStyleVar.IndentSpacing, Utils.IndentSpacing);
                            if(ImGui.IsWindowAppearing()) Utils.ResetCaches();
                            void ToggleLociData(Vector4 selectedCol, Guid id, string name)
                            {
                                var cont = preset.LociData.Any(x => x.Guid == id);
                                ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, Vector2.Zero);
                                if(ImGui.BeginTable($"{id}LociData", 2, ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.SizingFixedFit))
                                {
                                    ImGui.PushFont(UiBuilder.IconFont);
                                    var size = ImGuiHelpers.GetButtonSize(FontAwesomeIcon.Link.ToIconString());
                                    ImGui.PopFont();
                                    ImGui.TableSetupColumn("LociData", ImGuiTableColumnFlags.WidthStretch);
                                    ImGui.TableSetupColumn("Button", ImGuiTableColumnFlags.WidthFixed, size.X);
                                    ImGui.TableNextRow();
                                    ImGui.TableNextColumn();
                                    if(ImGuiEx.SelectableNode(cont ? selectedCol : null, name + "      ", ref cont, cont ? ImGuiTreeNodeFlags.Bullet : ImGuiTreeNodeFlags.Leaf))
                                    {
                                        if(cont)
                                        {
                                            preset.LociData.Add(new(id, false));
                                            if(C.AutofillFromGlam && preset.Name == "") preset.Name = name;
                                        }
                                        else
                                        {
                                            new TickScheduler(() => preset.LociData.RemoveAll(z => z.Guid == id));
                                        }
                                    }
                                    ImGui.TableNextColumn();
                                    if(cont)
                                    {
                                        var e = preset.LociData.First(x => x.Guid == id);
                                        ImGui.PushFont(UiBuilder.IconFont);
                                        ImGuiEx.ButtonCheckbox(FontAwesomeIcon.Link.ToIconString(), ref e.Cancel, true);
                                        ImGui.PopFont();
                                        ImGuiEx.Tooltip($"Cancel this LociData(s) once preset is no longer applied");
                                    }
                                    ImGui.EndTable();
                                }
                                ImGui.PopStyleVar();
                            }

                            FiltersSelection();
                            var statuses = P.LociManager.GetStatuses().OrderBy(x => x.FSPath);
                            var lociPresets = P.LociManager.GetPresets().OrderBy(x => x.FSPath);
                            if(ImGuiEx.TreeNode(Colors.TabGreen, "Loci Statuses", ImGuiTreeNodeFlags.DefaultOpen))
                            {
                                List<(string[], Action)> items = [];
                                foreach(var x in statuses)
                                {
                                    var name = x.FSPath;
                                    if(Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                                    if(OnlySelected[filterCnt] && !preset.LociData.Any(z => z.Guid == x.ID)) continue;
                                    if(currentProfile.LociPathes.Count > 0 && !name.StartsWithAny(currentProfile.LociPathes)) continue;
                                    var parts = name.SplitDirectories();
                                    items.Add((parts[0..^1], () => ToggleLociData(Colors.TabGreen, x.ID, parts[^1])));
                                    noresults = false;
                                }
                                Utils.DrawFolder(items);
                                ImGui.TreePop();
                            }
                            if(ImGuiEx.TreeNode(Colors.TabYellow, "Loci Presets", ImGuiTreeNodeFlags.DefaultOpen))
                            {
                                List<(string[], Action)> items = [];
                                foreach(var x in lociPresets)
                                {
                                    var name = x.FSPath;
                                    if(Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                                    if(OnlySelected[filterCnt] && !preset.LociData.Any(z => z.Guid == x.ID)) continue;
                                    if(currentProfile.LociPathes.Count > 0 && !name.StartsWithAny(currentProfile.LociPathes)) continue;
                                    var parts = name.SplitDirectories();
                                    items.Add((parts[0..^1], () => ToggleLociData(Colors.TabYellow, x.ID, parts[^1])));
                                    noresults = false;
                                }
                                Utils.DrawFolder(items);
                                ImGui.TreePop();
                            }
                            // Could add event control here...

                            foreach(var x in preset.LociData)
                            {
                                if(statuses.Any(z => z.ID == x.Guid)) continue;
                                if(lociPresets.Any(z => z.ID == x.Guid)) continue;
                                Utils.CollectionSelectable(ImGuiColors.DalamudRed, $"{x}", x, preset.LociData, true);
                            }
                            if(noresults && Filters[filterCnt].Length == 0) OnlySelected[filterCnt] = false;
                            ImGui.PopStyleVar();
                            ImGui.EndCombo();
                        }
                        if(fullList != null) ImGuiEx.Tooltip("All of these Statuses/Presets will be applied:\n" + fullList);
                        filterCnt++;

                        // Could do events here but can also save this for later.
                    }
                }


                ImGui.TableNextColumn();

                //Delete
                if(ImGuiEx.IconButton(FontAwesomeIcon.Copy))
                {
                    Safe(() => Copy(JsonConvert.SerializeObject(preset)));
                }
                ImGuiEx.Tooltip("Copy to clipboard");
                if(!isFallback)
                {
                    ImGui.SameLine();
                    if(ImGuiEx.IconButton(FontAwesomeIcon.Trash) && ImGui.GetIO().KeyCtrl)
                    {
                        new TickScheduler(() => presetList.RemoveAll(x => x.GUID == preset.GUID));
                    }
                    ImGuiEx.Tooltip("Hold CTRL+Click to delete");
                }

                if(isStaticExists) ImGui.PopStyleColor();
                ImGui.PopID();
            }
            ImGui.EndTable();
            postAction = () => DragDrop.End();
        }
        ImGui.PopStyleVar();
    }
}