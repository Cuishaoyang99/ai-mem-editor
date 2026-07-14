namespace GameMemTool.Services;

/// <summary>模块名过滤：支持 GameAssembly 简写匹配完整路径 GameAssembly.dll。</summary>
public static class ModuleNameHelper
{
    public static string? ExtractFileName(string? modulePath) =>
        AddressKindHelper.ExtractFileName(modulePath);

    public static string Stem(string? modulePath)
    {
        var file = ExtractFileName(modulePath);
        if (string.IsNullOrWhiteSpace(file)) return "";
        var dot = file.LastIndexOf('.');
        return dot > 0 ? file[..dot] : file;
    }

    public static bool MatchesFilter(string? moduleFullPath, string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return true;
        if (string.IsNullOrWhiteSpace(moduleFullPath)) return false;

        var modFile = ExtractFileName(moduleFullPath) ?? "";
        var filtFile = ExtractFileName(filter) ?? filter.Trim();
        if (modFile.Equals(filtFile, StringComparison.OrdinalIgnoreCase)) return true;
        if (Stem(modFile).Equals(Stem(filtFile), StringComparison.OrdinalIgnoreCase)) return true;
        if (modFile.StartsWith(filtFile, StringComparison.OrdinalIgnoreCase) &&
            (modFile.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
             modFile.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
            return true;
        return false;
    }

    public static IReadOnlyList<AobHitInfo> FilterHits(
        IReadOnlyList<AobHitInfo> hits,
        string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return hits;
        return hits.Where(h => MatchesFilter(h.ModuleName, filter)).ToList();
    }
}
