using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameMemTool.Native;

namespace GameMemTool.Services;

public sealed class CodeAobLocateResult
{
    public bool Ok { get; set; }
    public string Reason { get; set; } = "";
    public ulong FunctionEntry { get; set; }
    public ulong Rip { get; set; }
    public string? Pattern { get; set; }
    public string? Module { get; set; }
    public ulong ModuleOffset { get; set; }
    public int HitCount { get; set; }
    public string? NextActionJson { get; set; }
}

public static class CodeAobLocator
{
    private const int PrologueSearchBack = 256;
    private const int PatternByteCount = 32;

    public static async Task<CodeAobLocateResult> LocateFromRipAsync(
        ulong rip,
        string? moduleHint = null,
        CancellationToken ct = default)
    {
        var result = new CodeAobLocateResult { Rip = rip };
        if (!GmeNative.GME_IsAttached())
        {
            result.Reason = "未附加进程";
            return result;
        }

        var funcEntry = FindFunctionEntry(rip);
        if (funcEntry == 0)
        {
            result.Reason = "无法从 RIP 回溯函数入口";
            return result;
        }

        result.FunctionEntry = funcEntry;

        var nameSb = new StringBuilder(260);
        string? module = moduleHint;
        ulong moduleOffset = 0;
        if (GmeNative.GME_QueryModuleInfo(funcEntry, nameSb, 260, out moduleOffset))
            module = string.IsNullOrWhiteSpace(module) ? nameSb.ToString() : module;
        else if (string.IsNullOrWhiteSpace(module) &&
                 GmeNative.GME_QueryAddressInfo(funcEntry, nameSb, 260, out moduleOffset, out _))
            module = nameSb.ToString();

        result.Module = module;
        result.ModuleOffset = moduleOffset;

        var buf = new byte[PatternByteCount];
        if (!GmeNative.GME_ReadMemory(funcEntry, buf, (uint)buf.Length))
        {
            result.Reason = $"无法读取函数入口 0x{funcEntry:X}";
            return result;
        }

        var pattern = string.Join(" ", buf.Select(b => b.ToString("X2")));
        result.Pattern = pattern;

        var modArg = ModuleNameHelper.ExtractFileName(module);
        var hits = await AobScanCacheService.GetOrScanAsync(pattern, modArg, ct: ct).ConfigureAwait(false);
        if (hits.Count == 0 && !string.IsNullOrWhiteSpace(modArg))
        {
            var allHits = await AobScanCacheService.GetOrScanAsync(pattern, null, ct: ct).ConfigureAwait(false);
            hits = ModuleNameHelper.FilterHits(allHits, modArg);
        }

        result.HitCount = hits.Count;

        if (hits.Count == 0)
        {
            var modLabel = ModuleNameHelper.ExtractFileName(module) ?? modArg ?? "全进程";
            result.Reason = $"代码 AOB 未命中（module={modLabel}）";
            return result;
        }

        var nextAction = new
        {
            resolve_type = "aob",
            aob_pattern = pattern,
            aob_value_offset = 0,
            module = modArg ?? "",
            mod_kind = "hook_func",
            static_address = $"0x{funcEntry:X}"
        };

        result.Ok = true;
        result.NextActionJson = JsonSerializer.Serialize(nextAction);
        result.Reason =
            $"已从 RIP=0x{rip:X} 回溯函数入口 0x{funcEntry:X}，生成代码 AOB（用于 hook_func，勿再对数据地址 locate_stable_address）";
        return result;
    }

    public static ulong FindFunctionEntry(ulong rip)
    {
        if (rip < 32) return 0;

        var back = (ulong)Math.Min(PrologueSearchBack, (long)rip);
        var start = rip - back;
        var size = (uint)(back + 32);
        var buf = new byte[size];
        if (!GmeNative.GME_ReadMemory(start, buf, size))
            return rip & ~0xFu;

        ulong? best = null;
        for (var i = 0; i < buf.Length - 5; i++)
        {
            if (buf[i] == 0x40 && buf[i + 1] == 0x53)
            {
                var addr = start + (ulong)i;
                if (best == null || addr < best) best = addr;
            }
            if (buf[i] == 0x48 && buf[i + 1] == 0x89 && buf[i + 2] == 0x5C && buf[i + 3] == 0x24)
            {
                var addr = start + (ulong)i;
                if (best == null || addr < best) best = addr;
            }
        }

        return best ?? (rip & ~0xFu);
    }

    public static ulong? ParseRipFromDisasmLine(string line)
    {
        var m = Regex.Match(line.Trim(), @"^([0-9A-Fa-f]{8,16})\s+");
        if (!m.Success) return null;
        if (ulong.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out var rip))
            return rip;
        return null;
    }

    public static string FormatForAi(CodeAobLocateResult r)
    {
        var sb = new StringBuilder();
        if (r.Ok)
        {
            sb.AppendLine($"func_entry=0x{r.FunctionEntry:X} | rip=0x{r.Rip:X}");
            if (!string.IsNullOrWhiteSpace(r.Module) && r.ModuleOffset != 0)
            {
                var modFile = ModuleNameHelper.ExtractFileName(r.Module) ?? r.Module;
                sb.AppendLine($"module_offset={modFile}+0x{r.ModuleOffset:X}");
            }
            sb.AppendLine($"pattern={r.Pattern} | hits={r.HitCount} | module={r.Module}");
            sb.AppendLine($"reason={r.Reason}");
            if (!string.IsNullOrWhiteSpace(r.NextActionJson))
            {
                sb.AppendLine("next_action (save_game_mod / save_gold_mod_pack hook_func 参考):");
                sb.AppendLine(r.NextActionJson);
            }
            sb.AppendLine("适用于倍率/写入拦截；bundle 改值+锁定 → save_gold_mod_pack（static 会话 + hook 跨重启）。");
        }
        else
        {
            sb.AppendLine($"locate_code_aob 失败: {r.Reason}");
            if (r.Rip != 0)
                sb.AppendLine($"rip=0x{r.Rip:X}");
            if (r.FunctionEntry != 0)
            {
                sb.AppendLine($"func_entry=0x{r.FunctionEntry:X}");
                if (!string.IsNullOrWhiteSpace(r.Module) && r.ModuleOffset != 0)
                {
                    var modFile = ModuleNameHelper.ExtractFileName(r.Module) ?? r.Module;
                    sb.AppendLine($"module_offset={modFile}+0x{r.ModuleOffset:X}");
                }
            }
            sb.AppendLine("可尝试 aob_scan 同 pattern 不传 module，或传完整模块名 GameAssembly.dll。");
        }
        return sb.ToString().TrimEnd();
    }
}
