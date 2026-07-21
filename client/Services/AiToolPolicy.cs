using System.Globalization;

using System.Text.Json;

using GameMemTool.Ai;

using GameMemTool.Models;

using GameMemTool.Native;



namespace GameMemTool.Services;



/// <summary>AI 工具全局安全策略 G1–G11。</summary>

public sealed class AiToolPolicy

{

    private static readonly HashSet<string> BlockedLiveHookTools = new(StringComparer.Ordinal)

    {

        "inject_hook_dll", "hook_set_multiply", "hook_set_intercept"

    };



    private static readonly HashSet<string> ForceDisabledSaveTools = new(StringComparer.Ordinal)

    {

        "save_game_mod", "save_gold_mod_pack", "save_address_to_mod", "save_stable_mod", "save_speed_mod"

    };



    private readonly MainWindow _main;

    private bool _locateStableSucceeded;

    private bool _saveStableSucceeded;



    public AiToolPolicy(MainWindow main) => _main = main;



    public void RecordLocateStableSuccess() => _locateStableSucceeded = true;



    public void RecordSaveStableSuccess() => _saveStableSucceeded = true;



    /// <summary>返回非 null 表示拒绝执行，字符串为返回给模型的错误/指引。</summary>

    public string? Validate(string toolName, JsonElement args)

    {

        if (BlockedLiveHookTools.Contains(toolName))

        {

            return "【G1 禁止 AI 即时 Hook】不得调用 inject_hook_dll / hook_set_*。" +

                   "请改用 save_game_mod 或 save_gold_mod_pack（mod_kind=hook_func，enabled=false），" +

                   "并告知用户在修改器页手动勾选启用。";

        }



        if (toolName == "scan_memory" && GmeNative.GME_IsDebugSessionActive())

        {

            return "【G5 调试会话】调试会话进行中，请先调用 stop_debug_session 后再 scan_memory。";

        }



        if (toolName == "save_game_mod" &&

            string.Equals(GetStr(args, "mod_kind"), "hook_multiply", StringComparison.OrdinalIgnoreCase))

        {

            if (TryParseDataAddress(args, "static_address", out var addr) && IsKnownDataAddress(addr))

            {

                return "【G2 禁止余额 Hook】不得对 scan/地址列表确认的数据地址 save hook_multiply（Unity/IL2CPP 易闪退）。" +

                       "收入/经验倍率请用 hook_func + AOB 或写断点溯源后 save hook_func（enabled=false）。";

            }

        }



        if (ForceDisabledSaveTools.Contains(toolName) &&

            args.TryGetProperty("enabled", out var en) &&

            (en.ValueKind == JsonValueKind.True))

        {

            return "【G3 save 永不自动启用】AI 保存修改项时 enabled 必须为 false，请用户在修改器手动启用。";

        }



        if (ForceDisabledSaveTools.Contains(toolName))

        {

            var goalErr = ValidateUserGoal(args);

            if (goalErr != null) return goalErr;

        }



        if (toolName == "save_game_mod" &&

            string.Equals(GetStr(args, "resolve_type", "static"), "static", StringComparison.OrdinalIgnoreCase) &&

            TryParseDataAddress(args, "static_address", out var staticAddr) &&

            IsKnownDataAddress(staticAddr))

        {

            return "【G9 禁止 static 保存动态地址】Found/地址列表中的地址会随重启变化。" +

                   "请改用 locate_stable_address + save_stable_mod。";

        }



        if (toolName == "save_game_mod")

        {

            if (StableLocateResolutionHelper.WantsUseLastLocate(args))

            {

                if (!TryParseDataAddress(args, "address", out var cacheAddr))

                    return "【use_last_locate】须传 address 参数";

                var cacheType = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Int32"));

                if (!StableLocateSessionCache.TryGet(cacheAddr, cacheType, out _))

                    return "【use_last_locate】无 locate 缓存，请先对同一 address 调用 locate_stable_address";

            }

            else

            {

                var resolveErr = ValidateResolveFields(args);

                if (resolveErr != null) return resolveErr;



                var aobErr = ValidateAobSave(args);

                if (aobErr != null) return aobErr;

            }

        }



        if (toolName == "locate_stable_address")

        {

            var forceRetry = args.TryGetProperty("force_retry", out var fr) &&

                             fr.ValueKind == JsonValueKind.True;

            if (!forceRetry && TryParseDataAddress(args, "address", out var locateAddr))

            {

                if (BreakpointSessionCache.IsBreakpointOnAddress(locateAddr))

                {

                    return "【断点已命中该数据地址】勿再 locate_stable_address。" +

                           "下一步：locate_code_aob → save_gold_mod_pack 或 save_game_mod(hook_func, enabled=false)。";

                }

                var locateType = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Float"));

                if (StableLocateFailureCache.HasFailed(locateAddr, locateType))

                {

                    return "【G11 禁止重复 locate】该 address 已 locate 失败，勿重复调用。" +

                           "改值/锁定 → save_gold_mod_pack(static 会话+code hook)；倍率/拦截 → locate_code_aob（断点 RIP）。" +

                           "换场景或改金币后可用 force_retry=true 并说明原因。";

                }

            }

        }



        if (toolName == "pointer_scan" && TryParseDataAddress(args, "address", out var ptrAddr))

        {

            if (BreakpointSessionCache.IsBreakpointOnAddress(ptrAddr))

            {

                return "【断点已命中该数据地址】勿再 pointer_scan。下一步：locate_code_aob → save_gold_mod_pack。";

            }

        }



        if (toolName == "locate_stable_address" &&

            TryParseDataAddress(args, "address", out var heapLocateAddr) &&

            AddressKindHelper.Classify(heapLocateAddr, out _, out _) == "heap")

        {

            var forceRetry = args.TryGetProperty("force_retry", out var frHeap) &&

                             frHeap.ValueKind == JsonValueKind.True;

            if (!forceRetry)

            {

                return "【堆地址禁止 locate】请 init_heap_trace → trace_access_chain_step / start_display_trace；" +

                       "完成指针链后 save_game_mod(pointer)。确需 locate 时须 force_retry=true 并说明原因。";

            }

        }



        if (toolName is "trace_access_chain_step" or "trace_access_chain_continue" &&

            PointerChainTraceSession.IsDisplayProxy &&

            PointerChainTraceSession.ConfirmedReal == null)

        {

            return "【显示地址分支】须先 start_display_trace → wait_breakpoint → analyze_breakpoint_hit → verify_candidate 确认真实堆地址。";

        }



        if (toolName is "trace_access_chain_step" or "trace_access_chain_continue" or

            "analyze_breakpoint_hit" or "verify_pointer_chain_restart" or "export_pointer_chain_archive")

        {

            if (!PointerChainTraceSession.TryGet(out _, out _, out _, out _))

                return "【堆溯源会话】请先 init_heap_trace 初始化目标地址与类型。";

        }



        return null;

    }



    private string? ValidateUserGoal(JsonElement args)

    {

        var goal = GetStr(args, "user_goal").Trim();

        if (goal.Length < 4)

        {

            return "【保存前须确认用户意图】请先向用户询问：功能名称、效果类型（锁定/改值/倍率）、目标值；" +

                   "待用户回复后再 save，并在 user_goal 中填写用户原话摘要（≥4 字）。";

        }

        return null;

    }



    private string? ValidateAobSave(JsonElement args)

    {

        var resolveType = GetStr(args, "resolve_type", "static").ToLowerInvariant();

        if (resolveType != "aob") return null;



        var pattern = GetStr(args, "aob_pattern");

        byte[]? valueBytes = null;

        if (GmeNative.GME_IsAttached())

        {

            ulong addr = 0;

            if (TryParseDataAddress(args, "static_address", out addr) ||

                (TryParseDataAddress(args, "address", out addr) && IsKnownDataAddress(addr)))

            {

                var type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Int32"));

                var size = GmeNative.GME_GetValueTypeSize(type);

                var buf = new byte[size];

                if (GmeNative.GME_ReadMemory(addr, buf, size))

                    valueBytes = buf;

            }

        }



        if (StableAobPatternBuilder.IsValueLiteralPattern(pattern) ||

            (valueBytes != null && StableAobPatternBuilder.PatternMatchesValueBytes(pattern, valueBytes)))

        {

            return "【G10 禁止数值型 AOB】当前特征码嵌入运行时数值（如金币 Float 字节 C0 0E C3 47），重启后必失效。" +

                   "请先 locate_stable_address 获取带 ?? 的结构型特征，再 save_game_mod/save_stable_mod。";

        }



        if (StableLocateResolutionHelper.WantsUseLastLocate(args) &&

            TryParseDataAddress(args, "address", out var cacheAddr))

        {

            var cacheType = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Int32"));

            if (StableLocateSessionCache.TryGet(cacheAddr, cacheType, out _))

                return null;

        }



        if (pattern.Contains('?'))

            return null;



        if (!_locateStableSucceeded && !_saveStableSucceeded)

        {

            return "【G10 须先稳定定位】save_game_mod(aob) 前请先调用 locate_stable_address 或 save_stable_mod 完成定位。";

        }



        return null;

    }



    public static string? ValidateResolveFields(JsonElement args)

    {

        var resolveType = GetStr(args, "resolve_type", "static").ToLowerInvariant();

        if (resolveType == "pointer")

        {

            if (string.IsNullOrWhiteSpace(GetStr(args, "base_offset_hex")))

                return "save_game_mod(pointer) 缺少 base_offset_hex";

            if (!args.TryGetProperty("offsets", out var off) || off.ValueKind != JsonValueKind.Array || off.GetArrayLength() == 0)

                return "save_game_mod(pointer) 缺少 offsets 数组";

        }

        if (resolveType == "aob" && string.IsNullOrWhiteSpace(GetStr(args, "aob_pattern")))

            return "save_game_mod(aob) 缺少 aob_pattern";

        return null;

    }



    public static bool IsSaveTool(string toolName) => ForceDisabledSaveTools.Contains(toolName);



    public static bool RequiresWriteConfirm(string toolName) =>

        string.Equals(toolName, "write_memory", StringComparison.Ordinal);



    private bool IsKnownDataAddress(ulong addr)

    {

        foreach (var item in _main.GetAddressListItems())

        {

            if (item.Address == addr) return true;

        }

        foreach (var item in _main.GetFoundResults())

        {

            if (item.Address == addr) return true;

        }

        return false;

    }



    private static bool TryParseDataAddress(JsonElement args, string key, out ulong addr)

    {

        addr = 0;

        var s = GetStr(args, key);

        return AiResponseParser.TryParseAddress(s, out addr);

    }



    private static string GetStr(JsonElement args, string key, string defaultValue = "") =>

        args.TryGetProperty(key, out var p)

            ? p.ValueKind == JsonValueKind.String ? p.GetString() ?? defaultValue : p.ToString()

            : defaultValue;

}

