using System.Text;
using System.Text.Json;
using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public static class HeapTraceToolHandlers
{
    public static string InitHeapTrace(JsonElement args, MainWindow main)
    {
        if (!TryParseAddr(args, "address", out var addr)) return "address 无效";
        var type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Double"));
        var processName = GetStr(args, "process_name");
        if (string.IsNullOrWhiteSpace(processName))
        {
            var proc = main.GetAttachedProcess();
            processName = proc?.Name ?? "";
        }
        uint? pid = null;
        if (args.TryGetProperty("pid", out var p) && p.TryGetUInt32(out var pv)) pid = pv;
        var uiIneffective = args.TryGetProperty("ui_write_ineffective", out var ui) &&
                            ui.ValueKind == JsonValueKind.True;
        var result = HeapAddressInitValidator.Validate(addr, type, processName, pid, uiIneffective);
        return HeapAddressInitValidator.FormatForAi(result);
    }

    public static string StartDisplayTrace(JsonElement args)
    {
        if (!TryParseAddr(args, "address", out var addr)) return "address 无效";
        if (!PointerChainTraceSession.TryGet(out _, out _, out var type, out var role))
            PointerChainTraceSession.Init(addr, ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Double")),
                "display_proxy", "", GmeNative.GME_GetAttachedPid());
        else if (role != "display_proxy")
            PointerChainTraceSession.Init(addr, type, "display_proxy", "", GmeNative.GME_GetAttachedPid());

        type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Double"));
        return SetAccessBreakpoint(addr, GmeBpAccess.Write, type, true,
            "请在游戏中做一次金币 UI 刷新（赚钱/花钱/开背包），完成后回复「已刷新」并调用 wait_breakpoint → analyze_breakpoint_hit");
    }

    public static string TraceAccessChainStep(JsonElement args)
    {
        if (!PointerChainTraceSession.TryGet(out _, out var watch, out var type, out _))
        {
            if (!TryParseAddr(args, "address", out watch)) return "无活跃 trace 会话，请先 init_heap_trace";
            type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Double"));
            PointerChainTraceSession.Init(watch, type, "heap_dynamic", "", GmeNative.GME_GetAttachedPid());
        }
        if (args.TryGetProperty("address", out _) && TryParseAddr(args, "address", out var explicitAddr))
            watch = explicitAddr;

        if (PointerChainTraceSession.LevelCount >= PointerChainTraceSession.MaxTraceDepth)
        {
            if (GmeNative.GME_IsDebugSessionActive())
                GmeNative.GME_StopDebugSession();
            return "verdict=max_depth | 已达 7 层，请 pointer_scan_dual_snapshot 或 record_ai_experience";
        }

        return SetAccessBreakpoint(watch, GmeBpAccess.ReadWrite, type, true,
            "请在游戏中触发金币读写（买东西/打怪/开背包），完成后调用 wait_breakpoint → analyze_breakpoint_hit");
    }

    public static string AnalyzeBreakpointHit(JsonElement args)
    {
        if (!BreakpointSessionCache.TryGetLastHit(out var hit))
            return "无断点命中记录，请先 wait_breakpoint";

        if (!PointerChainTraceSession.TryGet(out var heapTarget, out var watch, out var type, out var role))
            return "无 trace 会话，请先 init_heap_trace";

        var mode = GetStr(args, "mode", role == "display_proxy" ? "display" : "access");
        InstructionHitAnalysis analysis;
        if (mode.Equals("display", StringComparison.OrdinalIgnoreCase))
            analysis = InstructionHitAnalyzer.AnalyzeWriteToDisplay(hit, watch);
        else
            analysis = InstructionHitAnalyzer.AnalyzeAccess(hit, watch);

        var sb = new StringBuilder(InstructionHitAnalyzer.FormatForAi(analysis));

        if (analysis.Verdict == "display_candidate" && analysis.CandidateSource.HasValue)
        {
            sb.AppendLine("next_action=verify_candidate");
            sb.AppendLine($"candidate_address=0x{analysis.CandidateSource.Value:X}");
            return sb.ToString().TrimEnd();
        }

        if (analysis.Verdict == "stack_filtered")
        {
            sb.AppendLine("next_action=trace_access_chain_step（换路径）或 analyze_breakpoint_hit 结合 call_chain 其他帧");
            return sb.ToString().TrimEnd();
        }

        if (analysis.Verdict == "level_recorded")
        {
            var level = new TraceLevelRecord
            {
                Level = PointerChainTraceSession.LevelCount + 1,
                WatchAddress = watch,
                FieldOffset = analysis.FieldOffset,
                ParentPointer = analysis.ParentPointer,
                Disasm = analysis.Disasm
            };
            if (!PointerChainTraceSession.RecordLevel(level, out var err))
            {
                sb.AppendLine($"verdict=trace_failed | reason={err}");
                sb.AppendLine("next_action=pointer_scan_dual_snapshot");
                return sb.ToString().TrimEnd();
            }
            sb.AppendLine($"trace_level={level.Level} | next_watch=0x{analysis.ParentPointer:X}");
            sb.AppendLine("next_action=trace_access_chain_continue");
            return sb.ToString().TrimEnd();
        }

        if (analysis.Verdict == "static_root")
        {
            var chain = PointerChainBuilder.BuildFromStaticHit(analysis, PointerChainTraceSession.Levels);
            if (chain != null)
            {
                PointerChainTraceSession.SetChain(chain);
                if (GmeNative.GME_IsDebugSessionActive())
                    GmeNative.GME_StopDebugSession();
                sb.AppendLine($"pointer_chain={PointerChainBuilder.FormatChain(chain)}");
                sb.AppendLine("next_action_json:");
                sb.AppendLine(PointerChainBuilder.ToNextActionJson(chain, type));
                sb.AppendLine("next_action=verify_pointer_chain_restart");
            }
        }

        if (analysis.Verdict == "parse_failed" && GmeNative.GME_IsDebugSessionActive())
            GmeNative.GME_StopDebugSession();

        return sb.ToString().TrimEnd();
    }

    public static string TraceAccessChainContinue(JsonElement args)
    {
        if (!PointerChainTraceSession.TryGet(out _, out var nextWatch, out var type, out _))
            return "无 trace 会话";

        if (PointerChainTraceSession.LevelCount >= PointerChainTraceSession.MaxTraceDepth)
            return "verdict=max_depth | next=pointer_scan_dual_snapshot";

        return TraceAccessChainStep(args);
    }

    public static async Task<string> VerifyCandidateAsync(JsonElement args, CancellationToken ct)
    {
        if (!TryParseAddr(args, "candidate_address", out var candidate))
            return "candidate_address 无效";

        var type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Double"));
        ulong proxy = 0;
        if (TryParseAddr(args, "proxy_address", out var p)) proxy = p;
        else if (PointerChainTraceSession.TryGet(out var heapTarget, out _, out _, out var role) &&
                 role == "display_proxy")
            proxy = heapTarget;

        var size = GmeNative.GME_GetValueTypeSize(type);
        var buf = new byte[size];
        if (!GmeNative.GME_ReadMemory(candidate, buf, size))
            return "无法读取候选地址";

        var before = FormatBytes(buf, type);
        var testValue = GetStr(args, "test_value");
        if (string.IsNullOrWhiteSpace(testValue))
            testValue = SuggestTestValue(before, type);

        var sb = new StringBuilder();
        sb.AppendLine($"candidate=0x{candidate:X} | proxy=0x{proxy:X} | value_before={before}");

        var confirmed = args.TryGetProperty("user_confirmed", out var uc) && uc.ValueKind == JsonValueKind.True;
        if (!confirmed)
        {
            sb.AppendLine($"请 write_memory(candidate, {testValue}) 后刷新 UI，再以 user_confirmed=true、test_value={testValue} 调用本工具。");
            return sb.ToString().TrimEnd();
        }

        byte[] testBytes;
        try { testBytes = GmeNative.ValueToBytes(type, testValue); }
        catch { return sb + "\ntest_value 格式无效"; }

        // 写入测试值并观察：保持=真实；恢复为 before=回弹中转；proxy 应同步
        if (!GmeNative.GME_WriteMemory(candidate, testBytes, (uint)testBytes.Length))
            return sb + $"\n写入测试值失败: {GmeNative.GetLastError()}";

        var held = 0;
        var bounced = 0;
        string? lastCand = null;
        string? lastProxy = null;
        for (var i = 0; i < 6; i++)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(350, ct).ConfigureAwait(false);
            if (!GmeNative.GME_ReadMemory(candidate, buf, size)) continue;
            lastCand = FormatBytes(buf, type);
            if (ValuesEqual(lastCand, testValue, type)) held++;
            if (ValuesEqual(lastCand, before, type)) bounced++;

            if (proxy != 0)
            {
                var proxyBuf = new byte[size];
                if (GmeNative.GME_ReadMemory(proxy, proxyBuf, size))
                    lastProxy = FormatBytes(proxyBuf, type);
            }
        }

        // 还原原值，避免污染游戏
        try
        {
            var restore = GmeNative.ValueToBytes(type, before);
            GmeNative.GME_WriteMemory(candidate, restore, (uint)restore.Length);
        }
        catch { /* ignore */ }

        sb.AppendLine($"test_value={testValue} | held_samples={held}/6 | bounced_samples={bounced}/6 | last={lastCand}");
        if (proxy != 0)
            sb.AppendLine($"proxy_last={lastProxy}");

        if (bounced >= 3 && held <= 1)
        {
            sb.AppendLine($"verdict=bounced | 写入后回弹为原值 → 中转地址");
            sb.AppendLine($"next_action=start_display_trace 或对 0x{candidate:X} 再写断点找上游");
            return sb.ToString().TrimEnd();
        }

        if (held >= 3)
        {
            var proxySynced = proxy == 0 ||
                              (lastProxy != null && ValuesEqual(lastProxy, testValue, type));
            PointerChainTraceSession.SetConfirmedReal(candidate);
            sb.AppendLine(proxySynced
                ? "verdict=real_confirmed | 测试值保持" + (proxy != 0 ? "且 proxy 同步" : "")
                : "verdict=real_confirmed | 测试值保持（proxy 未同步，仍可作为真实堆继续溯源）");
            sb.AppendLine("next_action=trace_access_chain_step");
            return sb.ToString().TrimEnd();
        }

        sb.AppendLine("verdict=inconclusive | 数值在波动，请换更大差异的 test_value 或暂停游戏后再试");
        sb.AppendLine("next_action=verify_candidate(user_confirmed=true) 或 start_display_trace");
        return sb.ToString().TrimEnd();
    }

    private static string SuggestTestValue(string before, GmeValueType type) => type switch
    {
        GmeValueType.Float or GmeValueType.Double =>
            double.TryParse(before, out var d) ? (d + 12345).ToString("G") : "99999",
        _ => long.TryParse(before, out var n) ? (n + 12345).ToString() : "99999"
    };

    private static bool ValuesEqual(string a, string b, GmeValueType type)
    {
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
        if (type is GmeValueType.Float or GmeValueType.Double &&
            double.TryParse(a, out var da) && double.TryParse(b, out var db))
            return Math.Abs(da - db) < 1e-4;
        return false;
    }

    public static string VerifyPointerChainRestart(JsonElement args)
    {
        var chain = PointerChainTraceSession.Chain;
        if (chain == null)
            return "无已整理指针链，请先 analyze_breakpoint_hit 至 static_root 或 pointer_scan_dual_snapshot";

        if (!PointerChainTraceSession.TryGet(out var heapTarget, out _, out var type, out _))
            heapTarget = 0;

        var expect = heapTarget;
        if (TryParseAddr(args, "expected_address", out var exp)) expect = exp;

        if (!PointerChainBuilder.TryVerifyChain(chain, type, expect, out var resolved, out var err))
        {
            return $"verdict=verify_failed | reason={err}\n" +
                   "请重启游戏后重试，或重新 trace_access_chain_step。";
        }

        var round = GetStr(args, "round", "1");
        return $"verdict=verify_ok | round={round} | resolved=0x{resolved:X} | expected=0x{expect:X}\n" +
               $"pointer_chain={PointerChainBuilder.FormatChain(chain)}\n" +
               (round == "1"
                   ? "next_action=请切换场景/消耗金币后 round=2 再验证，然后 export_pointer_chain_archive + save_game_mod"
                   : "next_action=export_pointer_chain_archive + save_game_mod(pointer, enabled=false)");
    }

    public static async Task<string> PointerScanDualSnapshotAsync(JsonElement args, CancellationToken ct)
    {
        if (!TryParseAddr(args, "address", out var addr)) return "address 无效";
        var phase = GetStr(args, "phase", "snapshot_a").ToLowerInvariant();
        var maxLevel = (uint)(args.TryGetProperty("max_level", out var ml) && ml.TryGetInt32(out var mlv) ? Math.Min(mlv, 7) : 7);
        var maxOffset = (uint)(args.TryGetProperty("max_offset", out var mo) && mo.TryGetInt32(out var mov) ? mov : 0xFF);

        if (phase is "snapshot_a" or "a")
        {
            var (ok, _, msg) = await PointerScanCompareService.CaptureSnapshotAAsync(addr, maxLevel, maxOffset, ct)
                .ConfigureAwait(false);
            return ok
                ? $"{msg}\n请重启游戏、重新附加并找到同数值堆地址，再 phase=snapshot_b 调用本工具。"
                : msg;
        }

        var (okB, stable, msgB) = await PointerScanCompareService.CompareWithSnapshotBAsync(addr, maxLevel, maxOffset, ct)
            .ConfigureAwait(false);
        if (!okB) return msgB;
        if (stable.Count == 0) return msgB + "\nverdict=no_stable_chain";

        var purpose = GetStr(args, "user_goal", GetStr(args, "category", "heap_dual_snapshot"));
        var ranked = PointerScanService.RankTopN(stable, 10, null, purpose);
        var sb = new StringBuilder(msgB + "\n");
        foreach (var r in ranked)
            sb.AppendLine($"[score={r.Score}] {r.Info.ChainText} {r.Info.OffsetsText}");
        var top = ranked.Count > 0 ? ranked[0].Info : stable[0];

        if (PointerScanCompareService.TryBuildMod(top,
                ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Float")), out var mod))
        {
            var draft = new PointerChainDraft
            {
                Module = mod.Module ?? "",
                BaseOffsetHex = mod.BaseOffsetHex ?? "",
                TraceDepth = mod.Offsets.Count
            };
            draft.Offsets.AddRange(mod.Offsets);
            PointerChainTraceSession.SetChain(draft);
            sb.AppendLine("next_action=verify_pointer_chain_restart");
        }
        return sb.ToString().TrimEnd();
    }

    public static string ExportPointerChainArchive(JsonElement args)
    {
        var chain = PointerChainTraceSession.Chain;
        if (chain == null) return "无指针链，请先完成 trace 或 dual_snapshot";

        var type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Float"));
        var sb = new StringBuilder();
        sb.AppendLine("verdict=archive_ready");
        sb.AppendLine($"address_type=heap_dynamic | trace_depth={chain.TraceDepth}");
        sb.AppendLine($"static_root={chain.Module}+0x{chain.BaseOffsetHex}");
        sb.AppendLine($"offsets=[{string.Join(", ", chain.Offsets)}]");
        sb.AppendLine($"formula={PointerChainBuilder.FormatChain(chain)}");
        sb.AppendLine("next_action_json:");
        sb.AppendLine(PointerChainBuilder.ToNextActionJson(chain, type));
        sb.AppendLine("--- lua ---");
        sb.AppendLine(PointerChainBuilder.BuildLuaScript(chain, type.ToString()));
        return sb.ToString().TrimEnd();
    }

    private static string SetAccessBreakpoint(ulong addr, GmeBpAccess access, GmeValueType type, bool oneShot, string userHint)
    {
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        if (!GmeNative.GME_IsDebugSessionActive() && !GmeNative.GME_StartDebugSession())
            return $"调试会话启动失败: {GmeNative.GetLastError()}";

        var size = type is GmeValueType.Double or GmeValueType.Int64 ? 8u : 4u;
        var accessStr = access switch
        {
            GmeBpAccess.Read => "read",
            GmeBpAccess.ReadWrite => "readwrite",
            _ => "write"
        };
        if (!GmeNative.GME_SetHwBreakpointEx(addr, access, 0, size, oneShot))
            return $"设置断点失败: {GmeNative.GetLastError()}";

        PointerChainTraceSession.SetCurrentWatch(addr);
        return $"已在 0x{addr:X} 设置 {accessStr} 断点（one_shot, {size}字节）。\n{userHint}\n" +
               "然后 wait_breakpoint → analyze_breakpoint_hit";
    }

    private static bool TryParseAddr(JsonElement args, string name, out ulong addr)
    {
        addr = 0;
        if (!args.TryGetProperty(name, out var el)) return false;
        var s = el.GetString()?.Trim() ?? "";
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return ulong.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out addr);
    }

    private static string GetStr(JsonElement args, string name, string def = "")
    {
        if (!args.TryGetProperty(name, out var el)) return def;
        return el.ValueKind == JsonValueKind.String ? el.GetString() ?? def : el.ToString();
    }

    private static string FormatBytes(byte[] buf, GmeValueType type) => type switch
    {
        GmeValueType.Float => buf.Length >= 4 ? BitConverter.ToSingle(buf, 0).ToString("G") : "?",
        GmeValueType.Double => buf.Length >= 8 ? BitConverter.ToDouble(buf, 0).ToString("G") : "?",
        GmeValueType.Int64 => buf.Length >= 8 ? BitConverter.ToInt64(buf, 0).ToString() : "?",
        _ => buf.Length >= 4 ? BitConverter.ToInt32(buf, 0).ToString() : "?"
    };
}
