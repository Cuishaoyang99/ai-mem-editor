using System.Text.RegularExpressions;
using GameMemTool.Native;

namespace GameMemTool.Services;

public sealed class InstructionHitAnalysis
{
    public bool Ok { get; set; }
    public string Verdict { get; set; } = "";
    public ulong WatchAddress { get; set; }
    public ulong FieldOffset { get; set; }
    public ulong ParentPointer { get; set; }
    public string BaseRegister { get; set; } = "";
    public string Disasm { get; set; } = "";
    public bool IsStaticRoot { get; set; }
    public string? StaticModule { get; set; }
    public ulong StaticModuleOffset { get; set; }
    public ulong? CandidateSource { get; set; }
    public string CallChainSummary { get; set; } = "";
    public string Reason { get; set; } = "";
}

public static class InstructionHitAnalyzer
{
    private static readonly Regex MemOperandRegex = new(
        @"\[(?<base>[a-zA-Z0-9]+)(?:\s*\+\s*(?<disp>0x[0-9A-Fa-f]+))?\]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex RipLineRegex = new(
        @"^(?<rip>[0-9A-Fa-f]{8,16})\s+(?<insn>.+)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static InstructionHitAnalysis AnalyzeAccess(GmeBpHitInfo hit, ulong watchAddress)
    {
        var result = new InstructionHitAnalysis { WatchAddress = watchAddress };
        result.CallChainSummary = BuildCallChainSummary(hit);

        var insnLine = FindRipLine(hit);
        if (string.IsNullOrWhiteSpace(insnLine))
        {
            result.Reason = "无法解析 RIP 处反汇编";
            return result;
        }

        result.Disasm = insnLine;
        var memMatches = MemOperandRegex.Matches(insnLine).Cast<Match>().ToList();
        if (memMatches.Count == 0)
        {
            result.Reason = "命中指令无内存操作数";
            return result;
        }

        foreach (var m in memMatches)
        {
            var baseReg = m.Groups["base"].Value;
            if (baseReg.Equals("rip", StringComparison.OrdinalIgnoreCase)) continue;

            var disp = ParseDisp(m.Groups["disp"].Value);
            if (!TryGetRegister(hit, baseReg, out var baseVal)) continue;

            var memAddr = baseVal + disp;
            if (!AddressMatchesWatch(memAddr, watchAddress, 8)) continue;

            result.BaseRegister = baseReg;
            result.FieldOffset = disp;
            result.ParentPointer = baseVal;

            if (StackPointerFilter.IsLikelyStackPointer(baseVal, hit))
            {
                result.Verdict = "stack_filtered";
                result.Reason = $"上级指针 {baseReg}=0x{baseVal:X} 疑似栈地址，已丢弃";
                continue;
            }

            if (TryGetStaticModule(baseVal, out var mod, out var modOff))
            {
                result.IsStaticRoot = true;
                result.StaticModule = mod;
                result.StaticModuleOffset = modOff;
                result.Ok = true;
                result.Verdict = "static_root";
                result.Reason = $"静态根基址 {mod}+0x{modOff:X}";
                return result;
            }

            result.Ok = true;
            result.Verdict = "level_recorded";
            result.Reason = $"末级偏移=0x{disp:X}，上级指针={baseReg}(0x{baseVal:X})";
            return result;
        }

        result.Reason = "未找到与监控地址匹配的 [reg+disp] 操作数";
        return result;
    }

    public static InstructionHitAnalysis AnalyzeWriteToDisplay(GmeBpHitInfo hit, ulong displayAddress)
    {
        var result = new InstructionHitAnalysis { WatchAddress = displayAddress };
        result.CallChainSummary = BuildCallChainSummary(hit);

        var insnLine = FindRipLine(hit);
        if (string.IsNullOrWhiteSpace(insnLine))
        {
            result.Reason = "无法解析 RIP 处反汇编";
            return result;
        }

        result.Disasm = insnLine;

        // mov [reg+disp], src — 写入 display
        foreach (Match m in MemOperandRegex.Matches(insnLine))
        {
            var baseReg = m.Groups["base"].Value;
            if (baseReg.Equals("rip", StringComparison.OrdinalIgnoreCase)) continue;
            var disp = ParseDisp(m.Groups["disp"].Value);
            if (!TryGetRegister(hit, baseReg, out var baseVal)) continue;
            if (!AddressMatchesWatch(baseVal + disp, displayAddress, 8)) continue;

            // 源可能是寄存器值或 [reg2+disp2]
            var srcMatch = Regex.Match(insnLine, @",\s*(?<src>.+)$", RegexOptions.IgnoreCase);
            if (srcMatch.Success)
            {
                var src = srcMatch.Groups["src"].Value.Trim();
                var srcMem = MemOperandRegex.Match(src);
                if (srcMem.Success)
                {
                    var srcBase = srcMem.Groups["base"].Value;
                    var srcDisp = ParseDisp(srcMem.Groups["disp"].Value);
                    if (TryGetRegister(hit, srcBase, out var srcBaseVal))
                        result.CandidateSource = srcBaseVal + srcDisp;
                }
                else if (TryGetRegister(hit, src, out var regVal))
                    result.CandidateSource = regVal;
            }

            if (result.CandidateSource == null || result.CandidateSource == 0)
                result.CandidateSource = baseVal;

            result.Ok = true;
            result.Verdict = "display_candidate";
            result.ParentPointer = result.CandidateSource.Value;
            result.Reason = $"显示写入指令：{insnLine.Trim()} → 候选源 0x{result.CandidateSource:X}";
            return result;
        }

        result.Reason = "未识别写入显示地址的 mov 指令";
        return result;
    }

    public static string FormatForAi(InstructionHitAnalysis a)
    {
        var lines = new List<string>
        {
            $"verdict={a.Verdict} | watch=0x{a.WatchAddress:X}",
            $"disasm={a.Disasm}"
        };
        if (a.FieldOffset != 0)
            lines.Add($"field_offset=0x{a.FieldOffset:X}");
        if (a.ParentPointer != 0)
            lines.Add($"parent_pointer=0x{a.ParentPointer:X} | base_reg={a.BaseRegister}");
        if (a.CandidateSource.HasValue)
            lines.Add($"candidate_source=0x{a.CandidateSource.Value:X}");
        if (a.IsStaticRoot && !string.IsNullOrWhiteSpace(a.StaticModule))
            lines.Add($"static_root={a.StaticModule}+0x{a.StaticModuleOffset:X}");
        if (!string.IsNullOrWhiteSpace(a.CallChainSummary))
            lines.Add($"call_chain={a.CallChainSummary}");
        lines.Add($"reason={a.Reason}");
        return string.Join('\n', lines);
    }

    private static string FindRipLine(GmeBpHitInfo hit)
    {
        var ripHex = hit.Rip.ToString("X");
        foreach (var line in hit.GetDisasmLines())
        {
            var m = RipLineRegex.Match(line.Trim());
            if (!m.Success) continue;
            if (m.Groups["rip"].Value.Equals(ripHex, StringComparison.OrdinalIgnoreCase) ||
                m.Groups["rip"].Value.EndsWith(ripHex, StringComparison.OrdinalIgnoreCase))
                return m.Groups["insn"].Value;
        }
        var lines = hit.GetDisasmLines();
        return lines.Length > 0 ? lines[0] : "";
    }

    private static ulong ParseDisp(string s) =>
        string.IsNullOrWhiteSpace(s) ? 0 :
        ulong.TryParse(s.Replace("0x", ""), System.Globalization.NumberStyles.HexNumber, null, out var v) ? v : 0;

    private static bool AddressMatchesWatch(ulong memAddr, ulong watch, int sizeBytes)
    {
        if (memAddr == watch) return true;
        if (sizeBytes >= 8 && memAddr <= watch && watch < memAddr + (ulong)sizeBytes) return true;
        return false;
    }

    private static bool TryGetRegister(GmeBpHitInfo hit, string name, out ulong value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(name)) return false;
        switch (name.ToLowerInvariant())
        {
            case "rax": value = hit.Rax; return true;
            case "rbx": value = hit.Rbx; return true;
            case "rcx": value = hit.Rcx; return true;
            case "rdx": value = hit.Rdx; return true;
            case "rsi": value = hit.Rsi; return true;
            case "rdi": value = hit.Rdi; return true;
            case "rsp": value = hit.Rsp; return true;
            case "rbp": value = hit.Rbp; return true;
            case "r8": value = hit.R8; return true;
            case "r9": value = hit.R9; return true;
            case "r10": value = hit.R10; return true;
            case "r11": value = hit.R11; return true;
            case "r12": value = hit.R12; return true;
            case "r13": value = hit.R13; return true;
            case "r14": value = hit.R14; return true;
            case "r15": value = hit.R15; return true;
            case "eax": value = hit.Rax & 0xFFFFFFFF; return true;
            case "ebx": value = hit.Rbx & 0xFFFFFFFF; return true;
            case "ecx": value = hit.Rcx & 0xFFFFFFFF; return true;
            case "edx": value = hit.Rdx & 0xFFFFFFFF; return true;
            case "esi": value = hit.Rsi & 0xFFFFFFFF; return true;
            case "edi": value = hit.Rdi & 0xFFFFFFFF; return true;
            default: return false;
        }
    }

    private static bool TryGetStaticModule(ulong address, out string module, out ulong offset)
    {
        module = "";
        offset = 0;
        var nameSb = new System.Text.StringBuilder(260);
        if (!GmeNative.GME_QueryModuleInfo(address, nameSb, 260, out offset)) return false;
        var file = ModuleNameHelper.ExtractFileName(nameSb.ToString());
        if (string.IsNullOrWhiteSpace(file)) return false;
        module = file;
        return offset > 0;
    }

    private static string BuildCallChainSummary(GmeBpHitInfo hit)
    {
        var frames = hit.GetStackLines();
        if (frames.Length == 0) return "";
        return string.Join(" → ", frames.Take(6));
    }
}
