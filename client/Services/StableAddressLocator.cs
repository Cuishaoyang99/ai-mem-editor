using System.Text;
using System.Text.Json;
using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public sealed class StableLocateOptions
{
    public uint PointerMaxLevel { get; init; } = PointerScanService.LocateDefaultMaxLevel;
    public uint PointerMaxOffset { get; init; } = PointerScanService.LocateDefaultMaxOffset;
}

public sealed class StableAddressLocateResult
{
    public string Recommended { get; set; } = "none";
    public string Reason { get; set; } = "";
    public string FailureKind { get; set; } = "";
    public string AddressKind { get; set; } = "unknown";
    public ulong OriginalAddress { get; set; }
    public bool AnchorUsed { get; set; }
    public ulong AnchorAddress { get; set; }
    public string? PointerChainSummary { get; set; }
    public string? Pattern { get; set; }
    public int AobValueOffset { get; set; }
    public string? ModuleHint { get; set; }
    public int HitCount { get; set; }
    public ulong ResolvedAddress { get; set; }
    public string Confidence { get; set; } = "none";
    public GameModEntry? ModDraft { get; set; }
    public string? NextActionJson { get; set; }
    public bool PointerScanEmpty { get; set; }
    public bool AnchorAttempted { get; set; }
    public bool AnchorFound { get; set; }
}

public static class StableAddressLocator
{
    private const int HexRadius = 128;

    public static async Task<StableAddressLocateResult> LocateAsync(
        ulong address,
        GmeValueType valueType,
        string? verifyHint = null,
        StableLocateOptions? options = null,
        CancellationToken ct = default)
    {
        options ??= new StableLocateOptions();
        var originalAddress = address;

        var result = new StableAddressLocateResult { OriginalAddress = originalAddress };
        if (!GmeNative.GME_IsAttached())
        {
            result.Reason = "未附加进程";
            result.FailureKind = "read_failed";
            return result;
        }

        var addressKind = AddressKindHelper.Classify(address, out var moduleHint, out _);
        result.ModuleHint = moduleHint;
        result.AddressKind = addressKind;

        var (ptrResult, pointerEmpty) = await TryPointerLocateAsync(
                address,
                valueType,
                verifyHint,
                moduleHint,
                addressKind,
                options.PointerMaxLevel,
                options.PointerMaxOffset,
                originalAddress,
                ct)
            .ConfigureAwait(false);
        if (ptrResult != null)
            return ApplyContext(ptrResult, originalAddress);

        ModulePointerAnchor? anchor = null;
        if (addressKind == "heap")
        {
            anchor = await ModulePointerAnchorFinder.FindAsync(address, valueType, verifyHint, ct)
                .ConfigureAwait(false);
            if (anchor != null)
            {
                var anchorPtr = BuildPointerResultFromChain(
                    anchor.Chain, valueType, verifyHint, moduleHint, addressKind, address);
                if (anchorPtr != null)
                {
                    anchorPtr.AnchorUsed = true;
                    anchorPtr.AnchorAddress = anchor.SlotAddress;
                    anchorPtr.Reason = $"堆地址已回溯模块锚点 0x{anchor.SlotAddress:X}（{anchor.ModuleName}）；" +
                                       anchorPtr.Reason;
                    return ApplyContext(anchorPtr, originalAddress);
                }
            }
        }

        var aobTarget = anchor?.SlotAddress ?? address;
        var aobKind = anchor != null ? "module" : addressKind;
        var aobModuleHint = anchor != null ? anchor.ModuleName : moduleHint;

        var (aobResult, aobFailureKind) = await TryStructuralAobLocateAsync(
                aobTarget,
                valueType,
                verifyHint,
                aobModuleHint,
                aobKind,
                originalAddress,
                anchor,
                ct)
            .ConfigureAwait(false);
        if (aobResult != null)
        {
            if (aobResult.Recommended == "none")
            {
                aobResult.PointerScanEmpty = pointerEmpty;
                aobResult.AnchorAttempted = addressKind == "heap";
                aobResult.AnchorFound = anchor != null;
                if (string.IsNullOrWhiteSpace(aobResult.NextActionJson))
                {
                    aobResult.NextActionJson = JsonSerializer.Serialize(new
                    {
                        fallback = "save_gold_mod_pack",
                        static_session = true,
                        code_hook_cross_restart = true
                    });
                }
            }
            return ApplyContext(aobResult, originalAddress, anchor);
        }

        result.Recommended = "none";
        result.FailureKind = aobFailureKind ?? (pointerEmpty ? "pointer_empty" : "aob_no_candidate");
        if (pointerEmpty && aobFailureKind is "aob_ambiguous" or "aob_no_candidate")
            result.FailureKind = aobFailureKind;
        result.PointerScanEmpty = pointerEmpty;
        result.AnchorAttempted = addressKind == "heap";
        result.AnchorFound = anchor != null;
        result.Reason = BuildFailureReason(result.FailureKind, pointerEmpty);
        result.NextActionJson = JsonSerializer.Serialize(new
        {
            fallback = "save_gold_mod_pack",
            static_session = true,
            code_hook_cross_restart = true
        });
        return result;
    }

    private static StableAddressLocateResult ApplyContext(
        StableAddressLocateResult r,
        ulong originalAddress,
        ModulePointerAnchor? anchor = null)
    {
        r.OriginalAddress = originalAddress;
        if (anchor != null)
        {
            r.AnchorUsed = true;
            r.AnchorAddress = anchor.SlotAddress;
        }
        return r;
    }

    private static string BuildFailureReason(string failureKind, bool pointerEmpty = false)
    {
        var detail = failureKind switch
        {
            "pointer_empty" => "指针扫描无结果（含 8 级/32768 与模块锚点浅扫）。",
            "read_failed" => "无法读取目标地址周边内存。",
            "heap_unstable" =>
                "目标在堆/私有内存：结构型 AOB 仅为当前会话堆布局快照，重启后必失效（AOB 未命中）。" +
                "改值/锁定请 save_address_to_mod(static)；跨重启须 pointer 或换场景重扫。",
            "aob_no_candidate" => pointerEmpty
                ? "指针扫描无结果；无法生成有效的结构型 AOB 候选。"
                : "无法生成有效的结构型 AOB 候选。",
            "aob_ambiguous" => pointerEmpty
                ? "指针扫描无结果；结构型 AOB 候选均无法唯一命中目标地址（全进程或模块内多命中）。"
                : "结构型 AOB 候选均无法唯一命中目标地址（全进程或模块内多命中）。",
            _ => "定位失败。"
        };
        return detail + " 回退：改值/锁定 → save_address_to_mod(static 会话)；倍率/拦截 → 写断点 → locate_code_aob。" +
               " 勿对同一数据地址重复 locate（可用 force_retry 在换场景/改值后重试）。";
    }

    private static async Task<(StableAddressLocateResult? result, bool pointerEmpty)> TryPointerLocateAsync(
        ulong address,
        GmeValueType valueType,
        string? verifyHint,
        string? moduleHint,
        string addressKind,
        uint maxLevel,
        uint maxOffset,
        ulong verifyTargetAddress,
        CancellationToken ct)
    {
        if (!PointerScanService.StartPointerScan(address, maxLevel, maxOffset, true))
            return (null, false);

        var results = await PointerScanService.WaitForPointerResultsAsync(ct: ct).ConfigureAwait(false);
        if (results.Count == 0)
            return (null, true);

        var ranked = PointerScanService.RankLocateChains(results);
        foreach (var info in ranked)
        {
            ct.ThrowIfCancellationRequested();
            var built = BuildPointerResultFromChain(
                info, valueType, verifyHint, moduleHint, addressKind, verifyTargetAddress);
            if (built != null)
                return (built, false);
        }

        return (null, true);
    }

    private static StableAddressLocateResult? BuildPointerResultFromChain(
        PointerChainInfo info,
        GmeValueType valueType,
        string? verifyHint,
        string? moduleHint,
        string addressKind,
        ulong verifyTargetAddress)
    {
        var top = info.Chain;
        var mod = new GameModEntry
        {
            ResolveType = "pointer",
            ValueType = valueType.ToString(),
            Module = top.ModuleName ?? "",
            BaseOffsetHex = top.BaseOffset.ToString("X"),
            Offsets = []
        };
        for (var i = 0; i < top.OffsetCount && i < top.Offsets.Length; i++)
            mod.Offsets.Add($"0x{top.Offsets[i]:X}");

        if (!ProfileResolveHelper.TryResolveAddress(mod, out var resolved, out _))
            return null;
        if (resolved != verifyTargetAddress)
            return null;
        if (!VerifyReadValue(resolved, valueType, verifyHint, out var readBack))
            return null;

        var nextAction = new
        {
            resolve_type = "pointer",
            module = mod.Module,
            base_offset_hex = mod.BaseOffsetHex,
            offsets = mod.Offsets
        };

        return new StableAddressLocateResult
        {
            Recommended = "pointer",
            Confidence = "high",
            AddressKind = addressKind,
            ResolvedAddress = resolved,
            HitCount = 1,
            ModuleHint = moduleHint,
            ModDraft = mod,
            PointerChainSummary = info.ChainText + " " + info.OffsetsText,
            Reason = $"指针链验证通过，读值={readBack} @0x{resolved:X}",
            NextActionJson = JsonSerializer.Serialize(nextAction)
        };
    }

    private static async Task<(StableAddressLocateResult? result, string? failureKind)> TryStructuralAobLocateAsync(
        ulong address,
        GmeValueType valueType,
        string? verifyHint,
        string? moduleHint,
        string addressKind,
        ulong originalHeapAddress,
        ModulePointerAnchor? anchor,
        CancellationToken ct)
    {
        if (address < (ulong)HexRadius)
            return (null, "read_failed");

        var start = address - (ulong)HexRadius;
        var size = (uint)(HexRadius * 2);
        var buf = new byte[size];
        if (!GmeNative.GME_ReadMemory(start, buf, size))
            return (null, "read_failed");

        var valueOffsetInBuffer = (int)(address - start);
        var patternValueType = anchor != null ? GmeValueType.Int64 : valueType;
        var candidates = StableAobPatternBuilder.BuildCandidates(buf, valueOffsetInBuffer, patternValueType)
            .OrderByDescending(c => c.LiteralBytes)
            .ThenBy(c => c.Pattern.Length)
            .ToList();

        if (candidates.Count == 0)
            return (null, "aob_no_candidate");

        var moduleArg = ExtractModuleFileName(moduleHint);
        StableAobPatternBuilder.Candidate? best = null;
        int totalHitCount = 0;
        ulong resolvedMatch = 0;
        var sawAmbiguous = false;

        foreach (var candidate in candidates)
        {
            ct.ThrowIfCancellationRequested();

            var hits = await ScanWithModuleFallbackAsync(candidate.Pattern, moduleArg, ct).ConfigureAwait(false);
            var matching = hits.Where(h => h.Address + (ulong)candidate.ValueOffset == address).ToList();

            if (matching.Count == 1)
            {
                best = candidate;
                totalHitCount = hits.Count;
                resolvedMatch = matching[0].Address + (ulong)candidate.ValueOffset;
                break;
            }

            if (matching.Count > 1)
                sawAmbiguous = true;
        }

        if (best == null || resolvedMatch == 0)
            return (null, sawAmbiguous ? "aob_ambiguous" : "aob_no_candidate");

        if (anchor != null)
        {
            if (!VerifyReadValue(originalHeapAddress, valueType, verifyHint, out _))
                return (null, "read_failed");
        }
        else
        {
            if (!VerifyReadValue(resolvedMatch, valueType, verifyHint, out _))
                return (null, "read_failed");
        }

        if (addressKind == "heap")
        {
            return (new StableAddressLocateResult
            {
                Recommended = "none",
                FailureKind = "heap_unstable",
                AddressKind = "heap",
                Pattern = best.Pattern,
                AobValueOffset = best.ValueOffset,
                HitCount = totalHitCount,
                ResolvedAddress = originalHeapAddress,
                ModuleHint = moduleHint,
                Confidence = "none",
                Reason = BuildFailureReason("heap_unstable", pointerEmpty: true)
            }, "heap_unstable");
        }

        var modDraft = new GameModEntry
        {
            ResolveType = "aob",
            ValueType = valueType.ToString(),
            AobPattern = best.Pattern,
            AobValueOffset = best.ValueOffset,
            Module = ""
        };

        var nextAction = new
        {
            resolve_type = "aob",
            aob_pattern = best.Pattern,
            aob_value_offset = best.ValueOffset,
            module = ""
        };

        var reason = anchor != null
            ? "模块锚点 AOB：定位静态指针槽（数值仍在堆上，优先 save pointer 链）"
            : addressKind == "module"
                ? "指针扫描无结果；已生成结构型 AOB（模块内数据，数值位为 ??）"
                : "指针扫描无结果；已生成结构型 AOB（数值位为 ??，非当前数值字节）";

        var result = new StableAddressLocateResult
        {
            Recommended = "aob",
            Confidence = addressKind == "module" ? "medium" : "low",
            AddressKind = addressKind,
            Pattern = best.Pattern,
            AobValueOffset = best.ValueOffset,
            HitCount = totalHitCount,
            ResolvedAddress = anchor != null ? originalHeapAddress : resolvedMatch,
            ModuleHint = moduleHint,
            ModDraft = modDraft,
            Reason = reason,
            NextActionJson = JsonSerializer.Serialize(nextAction)
        };
        return (result, null);
    }

    private static async Task<IReadOnlyList<AobHitInfo>> ScanWithModuleFallbackAsync(
        string pattern,
        string? moduleArg,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(moduleArg))
        {
            var modHits = await AobScanCacheService.GetOrScanAsync(pattern, moduleArg, ct: ct).ConfigureAwait(false);
            if (modHits.Count > 0)
                return modHits;
        }

        return await AobScanCacheService.GetOrScanAsync(pattern, null, ct: ct).ConfigureAwait(false);
    }

    private static string? ExtractModuleFileName(string? module) =>
        AddressKindHelper.ExtractFileName(module);

    public static bool VerifyReadValuePublic(
        ulong address,
        GmeValueType type,
        string? verifyHint,
        out string readBack) =>
        VerifyReadValue(address, type, verifyHint, out readBack);

    private static bool VerifyReadValue(
        ulong address,
        GmeValueType type,
        string? verifyHint,
        out string readBack)
    {
        readBack = "";
        var buf = new byte[GmeNative.GME_GetValueTypeSize(type)];
        if (!GmeNative.GME_ReadMemory(address, buf, (uint)buf.Length))
            return false;

        readBack = FormatValue(buf, type);
        if (string.IsNullOrWhiteSpace(verifyHint))
            return true;

        if (type == GmeValueType.Float &&
            double.TryParse(verifyHint, out var expectedF) &&
            double.TryParse(readBack, out var actualF))
            return Math.Abs(expectedF - actualF) < Math.Max(0.01, Math.Abs(expectedF) * 0.001);

        return string.Equals(readBack.Trim(), verifyHint.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatValue(byte[] buf, GmeValueType type) => type switch
    {
        GmeValueType.Byte => buf.Length > 0 ? buf[0].ToString() : "0",
        GmeValueType.Int16 => buf.Length >= 2 ? BitConverter.ToInt16(buf, 0).ToString() : "?",
        GmeValueType.Int64 => buf.Length >= 8 ? BitConverter.ToInt64(buf, 0).ToString() : "?",
        GmeValueType.Float => buf.Length >= 4 ? BitConverter.ToSingle(buf, 0).ToString("G") : "?",
        GmeValueType.Double => buf.Length >= 8 ? BitConverter.ToDouble(buf, 0).ToString("G") : "?",
        _ => buf.Length >= 4 ? BitConverter.ToInt32(buf, 0).ToString() : "?"
    };

    public static string FormatForAi(StableAddressLocateResult r)
    {
        var sb = new StringBuilder();
        sb.AppendLine(BuildVerdictLine(r));
        sb.AppendLine($"recommended={r.Recommended} | confidence={r.Confidence}");
        if (r.OriginalAddress != 0)
            sb.AppendLine($"original_address=0x{r.OriginalAddress:X}");
        if (r.AnchorUsed)
            sb.AppendLine($"anchor_used=true | anchor_address=0x{r.AnchorAddress:X}");
        else
            sb.AppendLine("anchor_used=false");
        if (!string.IsNullOrWhiteSpace(r.AddressKind))
            sb.AppendLine($"address_kind={r.AddressKind}");
        if (!string.IsNullOrWhiteSpace(r.FailureKind))
            sb.AppendLine($"failure_kind={r.FailureKind}");
        if (!string.IsNullOrWhiteSpace(r.PointerChainSummary))
            sb.AppendLine($"pointer_chain={r.PointerChainSummary}");
        sb.AppendLine($"reason={r.Reason}");
        if (r.ResolvedAddress != 0)
            sb.AppendLine($"resolved_address=0x{r.ResolvedAddress:X}");
        if (!string.IsNullOrWhiteSpace(r.Pattern))
            sb.AppendLine($"pattern={r.Pattern} | value_offset={r.AobValueOffset} | hits={r.HitCount}");
        if (!string.IsNullOrWhiteSpace(r.ModuleHint))
            sb.AppendLine($"module_hint={r.ModuleHint}");
        if (!string.IsNullOrWhiteSpace(r.NextActionJson))
        {
            sb.AppendLine("next_action (save_stable_mod / save_game_mod 参数参考):");
            sb.AppendLine(r.NextActionJson);
        }
        if (r.Recommended == "none")
        {
            sb.AppendLine("勿用当前数值 hex 作 AOB；勿对同一数据地址重复 locate。");
            if (r.FailureKind is "heap_unstable" or "pointer_empty")
            {
                sb.AppendLine("堆/动态地址跨重启 → 写断点 → locate_code_aob → save_gold_mod_pack（static 改值+锁定 + code hook）。");
                sb.AppendLine("勿 save_game_mod(aob) 声称跨重启稳定数据 AOB。");
            }
            else
                sb.AppendLine("改值/锁定 → save_address_to_mod(static)；倍率/拦截 → locate_code_aob（断点 RIP）。");
        }
        else
            sb.AppendLine("save 时须 use_last_locate=true + address，或完整 next_action；save 前会验证 AOB/pointer 可解析。");
        return sb.ToString().TrimEnd();
    }

    private static string BuildVerdictLine(StableAddressLocateResult r)
    {
        if (r.Recommended != "none")
            return $"verdict={r.Recommended} | cross_restart_data=yes | next=save_game_mod(use_last_locate=true)";

        var verdict = r.FailureKind switch
        {
            "heap_unstable" => "heap_unstable",
            "pointer_empty" => "pointer_empty",
            "aob_ambiguous" => "aob_ambiguous",
            "aob_no_candidate" => "aob_no_candidate",
            "read_failed" => "read_failed",
            _ => "locate_failed"
        };

        var ptrStep = r.PointerScanEmpty ? "0" : "?";
        var anchorStep = r.AnchorAttempted ? (r.AnchorFound ? "1" : "0") : "n/a";
        var next = r.FailureKind is "heap_unstable" or "pointer_empty"
            ? "breakpoint_code_path"
            : "static_session_or_force_retry";

        return $"verdict={verdict} | cross_restart_data=no | steps=pointer:{ptrStep},anchor:{anchorStep} | next={next}";
    }
}
