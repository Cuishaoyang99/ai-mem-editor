using System.IO;
using System.Text.Json;
using GameMemTool.Models;

namespace GameMemTool.Services;

public static class AddressListStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static string StoragePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GameMemTool",
            "address_list.json");

    public static List<AddressListItem> Load()
    {
        try
        {
            var path = StoragePath;
            if (!File.Exists(path)) return [];

            var json = File.ReadAllText(path);
            var dtos = JsonSerializer.Deserialize<List<AddressListEntryDto>>(json) ?? [];
            return dtos.Select(d => new AddressListItem
            {
                Description = d.Description,
                Address = d.Address,
                ValueType = d.ValueType,
                ValueText = d.ValueText,
                Note = d.Note,
                IsLocked = d.IsLocked
            }).ToList();
        }
        catch
        {
            return [];
        }
    }

    public static void Save(IEnumerable<AddressListItem> items)
    {
        try
        {
            var dir = Path.GetDirectoryName(StoragePath)!;
            Directory.CreateDirectory(dir);

            var dtos = items.Select(i => new AddressListEntryDto
            {
                Description = i.Description,
                Address = i.Address,
                ValueType = i.ValueType,
                ValueText = i.ValueText,
                Note = i.Note,
                IsLocked = i.IsLocked
            }).ToList();

            File.WriteAllText(StoragePath, JsonSerializer.Serialize(dtos, JsonOptions));
        }
        catch
        {
            // ignore persistence errors
        }
    }
}
