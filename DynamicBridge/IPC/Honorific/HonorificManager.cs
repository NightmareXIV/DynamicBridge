using ECommons.ExcelServices;
using ECommons.EzIpcManager;
using ECommons.GameHelpers;
using Newtonsoft.Json;

namespace DynamicBridge.IPC.Honorific;
public class HonorificManager
{
    [EzIPC] private readonly Func<string, uint, TitleData[]> GetCharacterTitleList;
    [EzIPC] private readonly Action<int> ClearCharacterTitle;
    [EzIPC] private readonly Action<int, string> SetCharacterTitle;

    public HonorificManager()
    {
        EzIPC.Init(this, "Honorific", SafeWrapper.AnyException);
    }

    public bool WasSet = false;
    public List<TitleData> GetTitleData(IEnumerable<ulong> CIDs)
    {
        try
        {
            List<TitleData> ret = [];
            CIDs ??= C.SeenCharacters.Keys;
            foreach(var c in CIDs)
            {
                var nameWithWorld = Utils.GetCharaNameFromCID(c);
                if(nameWithWorld != null)
                {
                    var parts = nameWithWorld.Split("@");
                    if(parts.Length == 2)
                    {
                        var name = parts[0];
                        var world = ExcelWorldHelper.Get(parts[1]);
                        ret.AddRange(GetCharacterTitleList(name, world?.RowId ?? 0) ?? []);
                    }
                }
            }
            return ret;
        }
        catch(Exception e)
        {
            e.Log();
            return [];
        }
    }

    public void SetTitle(string title = null)
    {
        try
        {
            if(title.IsNullOrEmpty())
            {
                WasSet = false;
                ClearCharacterTitle(Player.Object.ObjectIndex);
            }
            else
            {
                if(GetTitleData(C.HonotificUnfiltered ? null : [Player.CID]).TryGetFirst(x => x.Title == title, out var t))
                {
                    SetCharacterTitle(Player.Object.ObjectIndex, JsonConvert.SerializeObject(t));
                    WasSet = true;
                }
                else
                {
                    throw new KeyNotFoundException($"Could not find title preset {title}");
                }
            }
        }
        catch(Exception e)
        {
            e.Log();
        }
    }
}
