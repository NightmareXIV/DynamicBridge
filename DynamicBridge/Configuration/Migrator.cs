using ECommons.Configuration;

namespace DynamicBridge.Configuration;
public class Migrator
{
    public Migrator()
    {
        DoProfileMigration();
    }

    private void DoProfileMigration()
    {
#pragma warning disable CS0612 // Type or member is obsolete
        PluginLog.Information($"Profile migration begins with {C.Profiles.Count} values");
        foreach(var x in C.Profiles)
        {
            PluginLog.Information($"Migrating profile {x.Key}/{x.Value.Name}");
            C.ProfilesL.Add(x.Value);
            var charName = x.Value.Name;
            x.Value.Name = $"Converted profile {charName}";
            x.Value.SetCharacter(x.Key);
            if(x.Value.Name != "")
            {
                C.SeenCharacters[x.Key] = charName;
            }
            foreach(var s in x.Value.Subprofiles)
            {
                PluginLog.Information($"  Migrating subprofile {s.Name}");
                C.ProfilesL.Add(s);
                s.Name = $"Converted subprofile {s.Name} / {charName}";
            }
            x.Value.Subprofiles.Clear();
        }
        C.Profiles.Clear();
        EzConfig.Save();
#pragma warning restore CS0612 // Type or member is obsolete
    }

    public void DoGlamourerMigration(GlamourerDesignInfo[] entries)
    {
        var names = entries.GroupBy(x => x.Name).Where(x => x.Count() == 1).ToDictionary(x => x.Key, x => x.First().Identifier.ToString());
        var changed = false;
        foreach(var profile in C.ProfilesL.Append(C.GlobalProfile))
        {
            foreach(var preset in profile.GetPresetsUnion(false).Append(profile.FallbackPreset))
            {
                Migrate(preset.Glamourer);
            }
        }
        foreach(var entry in C.ComplexGlamourerEntries)
        {
            Migrate(entry.Designs);
        }
        if(changed)
        {
            EzConfig.Save();
        }

        void Migrate(List<string> designs)
        {
            for(var i = 0; i < designs.Count; i++)
            {
                var name = designs[i];
                if(!string.IsNullOrEmpty(name) && !Guid.TryParse(name, out _) && names.TryGetValue(name, out var id))
                {
                    designs[i] = id;
                    changed = true;
                }
            }
        }
    }
}
