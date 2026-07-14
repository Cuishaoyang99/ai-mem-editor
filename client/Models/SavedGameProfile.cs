using System.Text.Json.Serialization;

namespace GameMemTool.Models;

public class SavedGameProfile
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "";

    [JsonPropertyName("processName")]
    public string ProcessName { get; set; } = "";

    [JsonPropertyName("processPathHint")]
    public string? ProcessPathHint { get; set; }

    [JsonPropertyName("mods")]
    public List<GameModEntry> Mods { get; set; } = [];

    [JsonPropertyName("aiExperiences")]
    public List<AiExperienceEntry> AiExperiences { get; set; } = [];
}

public class AiExperienceEntry
{
    [JsonPropertyName("category")]
    public string Category { get; set; } = "";

    [JsonPropertyName("modId")]
    public string? ModId { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = "";

    [JsonPropertyName("avoid")]
    public string? Avoid { get; set; }

    [JsonPropertyName("prefer")]
    public string? Prefer { get; set; }

    [JsonPropertyName("blockAutoHook")]
    public bool BlockAutoHook { get; set; }

    [JsonPropertyName("timestamp")]
    public long Timestamp { get; set; }
}

public class GameModEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("resolveType")]
    public string ResolveType { get; set; } = "static";

    [JsonPropertyName("valueType")]
    public string ValueType { get; set; } = "Int32";

    [JsonPropertyName("targetValue")]
    public string TargetValue { get; set; } = "";

    [JsonPropertyName("staticAddress")]
    public string? StaticAddress { get; set; }

    [JsonPropertyName("module")]
    public string Module { get; set; } = "";

    [JsonPropertyName("baseOffsetHex")]
    public string BaseOffsetHex { get; set; } = "0";

    [JsonPropertyName("offsets")]
    public List<string> Offsets { get; set; } = [];

    [JsonPropertyName("aobPattern")]
    public string? AobPattern { get; set; }

    [JsonPropertyName("aobValueOffset")]
    public int AobValueOffset { get; set; }

    [JsonPropertyName("userGoal")]
    public string? UserGoal { get; set; }

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    [JsonPropertyName("category")]
    public string Category { get; set; } = "";

    [JsonPropertyName("modKind")]
    public string ModKind { get; set; } = "value";

    [JsonPropertyName("hotkeyModifiers")]
    public int HotkeyModifiers { get; set; }

    [JsonPropertyName("hotkeyKey")]
    public int HotkeyKey { get; set; }

    [JsonPropertyName("continuousApply")]
    public bool ContinuousApply { get; set; }

    [JsonPropertyName("multiplier")]
    public float Multiplier { get; set; } = 2f;

    [JsonIgnore]
    public bool IsToggleMod => string.Equals(ModKind, "toggle", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsHookMultiplyMod =>
        string.Equals(ModKind, "hook_multiply", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsHookFuncMod =>
        string.Equals(ModKind, "hook_func", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsAnyHookMod => IsHookMultiplyMod || IsHookFuncMod;

    public static bool DefaultContinuousApply(string modKind) =>
        string.Equals(modKind, "toggle", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public string Summary => ResolveType switch
    {
        "pointer" => string.IsNullOrEmpty(Module)
            ? $"ptr 0x{BaseOffsetHex}"
            : $"ptr {Module}+0x{BaseOffsetHex}",
        "aob" => $"aob {AobPattern}",
        _ => StaticAddress ?? "?"
    };

    public static GameModEntry FromAddressListItem(AddressListItem item) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Name = string.IsNullOrWhiteSpace(item.Description) ? "" : item.Description.Trim(),
        ResolveType = "static",
        ValueType = item.ValueType.ToString(),
        TargetValue = item.ValueText,
        StaticAddress = item.AddressHex,
        ModKind = "value",
        Category = "",
        ContinuousApply = false
    };

    public static GameModEntry FromCheatProfile(CheatProfile profile, string targetValue) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Name = profile.Name,
        ResolveType = profile.ResolveType,
        ValueType = profile.ValueType,
        TargetValue = targetValue,
        StaticAddress = profile.ResolveType == "static" ? profile.Note : null,
        Module = profile.Module,
        BaseOffsetHex = profile.BaseOffsetHex,
        Offsets = profile.Offsets.ToList(),
        AobPattern = profile.AobPattern
    };
}

public class SavedGameFile
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 3;

    [JsonPropertyName("games")]
    public List<SavedGameProfile> Games { get; set; } = [];
}
