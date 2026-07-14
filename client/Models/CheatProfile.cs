using System.Text.Json;
using System.Text.Json.Serialization;
using GameMemTool.Native;

namespace GameMemTool.Models;

public class CheatProfile
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("resolveType")]
    public string ResolveType { get; set; } = "pointer";

    [JsonPropertyName("module")]
    public string Module { get; set; } = "";

    [JsonPropertyName("offsets")]
    public List<string> Offsets { get; set; } = [];

    [JsonPropertyName("aobPattern")]
    public string? AobPattern { get; set; }

    [JsonPropertyName("valueType")]
    public string ValueType { get; set; } = "Int32";

    [JsonPropertyName("note")]
    public string Note { get; set; } = "";

    public string ChainSummary =>
        string.IsNullOrEmpty(Module)
            ? $"0x{BaseOffsetHex}"
            : $"{Module}+0x{BaseOffsetHex}" + string.Join("", Offsets.Select(o => $"+{o}"));

    [JsonIgnore]
    public string BaseOffsetHex { get; set; } = "0";

    public static CheatProfile FromPointerChain(string name, GmePointerChain chain, string valueType = "Int32")
    {
        var offsets = new List<string>();
        if (chain.Offsets != null)
        {
            for (var i = 0; i < chain.OffsetCount && i < chain.Offsets.Length; i++)
                offsets.Add($"0x{chain.Offsets[i]:X}");
        }
        return new CheatProfile
        {
            Name = name,
            ResolveType = "pointer",
            Module = chain.ModuleName ?? "",
            BaseOffsetHex = chain.BaseOffset.ToString("X"),
            Offsets = offsets,
            ValueType = valueType,
            Note = $"target=0x{chain.ResolvedTarget:X}"
        };
    }

    public static CheatProfile FromAob(string name, ulong address, string module, ulong moduleOffset, string pattern)
    {
        return new CheatProfile
        {
            Name = name,
            ResolveType = "aob",
            Module = module,
            BaseOffsetHex = moduleOffset.ToString("X"),
            AobPattern = pattern,
            Note = $"hit=0x{address:X}"
        };
    }
}

public class CheatProfileFile
{
    [JsonPropertyName("profiles")]
    public List<CheatProfile> Profiles { get; set; } = [];
}
