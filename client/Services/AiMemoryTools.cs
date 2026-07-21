using System.Text;
using System.Text.Json;
using GameMemTool.Ai;
using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public class AiMemoryTools
{
    private readonly MainWindow _main;
    private GmeValueType? _lastScanValueType;
    private readonly AiToolPolicy _policy;

    public AiMemoryTools(MainWindow main)
    {
        _main = main;
        _policy = new AiToolPolicy(main);
    }

    public string? LastUserMessage { get; set; }

    public static object[] GetToolDefinitions() =>
    [
        Tool("read_memory", "读取指定地址的内存值", new
        {
            address = Prop("string", "十六进制地址，如 0x12345678"),
            value_type = Prop("string", "Byte/Int16/Int32/Int64/Float/Double", "Int32")
        }, ["address"]),
        Tool("batch_read_memory", "一次读取基址及多个偏移处的值（避免逐个 read_memory）", new
        {
            address = Prop("string", "基址十六进制"),
            value_type = Prop("string", "Byte/Int16/Int32/Int64/Float/Double", "Float"),
            offsets = Prop("array", "相对偏移列表，如 [\"0x0\",\"0x8\",\"-0x10\"]", "[]")
        }, ["address"]),
        Tool("write_memory", "写入指定地址", new
        {
            address = Prop("string", "十六进制地址"),
            value_type = Prop("string", "数值类型", "Int32"),
            value = Prop("string", "要写入的值")
        }, ["address", "value"]),
        Tool("query_address_info", "查询地址模块归属、保护属性、周边hex", new
        {
            address = Prop("string", "十六进制地址")
        }, ["address"]),
        Tool("diagnose_write_failure", "诊断为什么无法写入某地址", new
        {
            address = Prop("string", "十六进制地址"),
            value_type = Prop("string", "数值类型", "Int32"),
            value = Prop("string", "尝试写入的值")
        }, ["address", "value"]),
        Tool("scan_memory", "启动内存扫描（首扫或下一扫）", new
        {
            mode = Prop("string", "Exact/Fuzzy/Encrypted/NextExact/NextFuzzy", "Exact"),
            value_type = Prop("string", "Byte/Int16/Int32/Int64/Float/Double/All", "Int32"),
            value = Prop("string", "扫描数值（模糊扫描可留空）", ""),
            fuzzy_filter = Prop("string", "下一扫模糊过滤: Changed/Unchanged/Increased/Decreased/All", "Changed")
        }),
        Tool("list_found", "列出当前 Found 扫描结果摘要", new { limit = Prop("integer", "最多返回条数", 20) }),
        Tool("list_address_list", "列出地址列表摘要", new { }),
        Tool("pointer_scan", "对已知地址做指针链扫描", new
        {
            address = Prop("string", "目标地址"),
            max_level = Prop("integer", "最大层级", 4),
            max_offset = Prop("integer", "最大偏移", 4096),
            purpose = Prop("string", "用途标签（category/user_goal）", ""),
            category = Prop("string", "分组/用途", ""),
            user_goal = Prop("string", "用户意图", "")
        }, ["address"]),
        Tool("aob_scan", "按特征码扫描模块", new
        {
            pattern = Prop("string", "AOB 模式，如 48 8B ?? ??"),
            module = Prop("string", "模块名，可留空", "")
        }, ["pattern"]),
        Tool("inject_hook_dll", "注入 GameMemHook.dll（Hook 倍率前需调用）", new { }),
        Tool("hook_set_multiply", "对地址设置写入倍率 Hook", new
        {
            address = Prop("string", "十六进制地址"),
            value_type = Prop("string", "Float/Int32 等", "Float"),
            multiplier = Prop("number", "倍率，如 2 或 10", 2)
        }, ["address", "multiplier"]),
        Tool("hook_remove", "移除指定地址的 Hook", new
        {
            address = Prop("string", "十六进制地址")
        }, ["address"]),
        Tool("hook_set_intercept", "对函数入口设置倍率 Hook（写断点溯源后的 func 地址）", new
        {
            func_address = Prop("string", "函数入口十六进制地址"),
            multiplier = Prop("number", "倍率", 2),
            return_type = Prop("string", "Float/Int32", "Float")
        }, ["func_address"]),
        Tool("start_debug_session", "启动调试会话（写断点 Find what writes 前需调用）", new { }),
        Tool("stop_debug_session", "停止调试会话并清除断点", new { }),
        Tool("set_hw_breakpoint", "设置硬件断点（默认 OneShot，命中后自动清除）", new
        {
            address = Prop("string", "监控地址十六进制"),
            access = Prop("string", "write/readwrite（read 等同 readwrite）", "write"),
            slot = Prop("integer", "断点槽 0-3", 0),
            one_shot = Prop("boolean", "命中后清除，默认 true", true),
            size_bytes = Prop("integer", "1/2/4/8，默认按类型 4", 4),
            value_type = Prop("string", "用于推断 size：Float/Double/Int32", "")
        }, ["address"]),
        Tool("wait_breakpoint", "等待断点命中（提示用户先在游戏中触发写入）", new
        {
            timeout_ms = Prop("integer", "超时毫秒", 30000)
        }),
        Tool("init_heap_trace", "堆动态地址溯源初始化：校验 PID/堆段，设定 pointer 链目标", new
        {
            address = Prop("string", "堆目标地址"),
            value_type = Prop("string", "Float/Double/Int32", "Double"),
            process_name = Prop("string", "进程名，可留空", ""),
            pid = Prop("integer", "附加 PID 校验", 0),
            ui_write_ineffective = Prop("boolean", "写入成功但 UI 不变", false)
        }, ["address"]),
        Tool("start_display_trace", "显示地址写断点溯源（找真实堆地址）", new
        {
            address = Prop("string", "显示/代理地址"),
            value_type = Prop("string", "Float/Double", "Double")
        }, ["address"]),
        Tool("trace_access_chain_step", "方案一：对当前 watch 地址下访问断点（逐层回溯）", new
        {
            address = Prop("string", "可选，默认 session 当前 watch", "")
        }),
        Tool("analyze_breakpoint_hit", "解析断点命中：汇编偏移+上级指针+调用栈", new
        {
            mode = Prop("string", "access/display，默认按 session", "")
        }),
        Tool("trace_access_chain_continue", "继续向静态基址回溯（等同 trace_access_chain_step）", new { }),
        Tool("verify_candidate", "验证候选真实地址：写入测试值后观察是否保持/回弹，并核对 proxy", new
        {
            candidate_address = Prop("string", "候选地址"),
            proxy_address = Prop("string", "显示地址，可留空", ""),
            value_type = Prop("string", "Float/Double", "Double"),
            test_value = Prop("string", "测试写入值，可留空自动生成", ""),
            user_confirmed = Prop("boolean", "true 时执行写入保持检测", false)
        }, ["candidate_address"]),
        Tool("verify_pointer_chain_restart", "重启后验证指针链", new
        {
            expected_address = Prop("string", "期望堆地址", ""),
            round = Prop("string", "1 或 2", "1")
        }),
        Tool("pointer_scan_dual_snapshot", "方案二：双快照指针扫描对比", new
        {
            address = Prop("string", "堆目标地址"),
            phase = Prop("string", "snapshot_a / snapshot_b", "snapshot_a"),
            value_type = Prop("string", "Float/Double", "Double"),
            max_level = Prop("integer", "最大层级", 7),
            max_offset = Prop("integer", "最大偏移", 255)
        }, ["address"]),
        Tool("export_pointer_chain_archive", "导出指针链归档+Lua", new
        {
            value_type = Prop("string", "Float/Double", "Double")
        }),
        Tool("locate_code_aob", "从断点 RIP 回溯函数入口并生成代码 AOB（用于 hook_func，勿用于数据 locate）", new
        {
            rip = Prop("string", "RIP 十六进制，留空则用最近一次 wait_breakpoint", ""),
            module_hint = Prop("string", "模块提示", "")
        }),
        Tool("continue_debug", "断点命中后继续运行目标进程", new { }),
        Tool("save_gold_mod_pack", "一键保存金币包：static 改值+锁定（本次会话）+ code AOB hook（跨重启），全部默认关闭", new
        {
            user_goal = Prop("string", "用户确认的功能意图原话摘要（≥4字）"),
            address = Prop("string", "金币地址十六进制"),
            value_type = Prop("string", "Float/Int32", "Float"),
            aob_pattern = Prop("string", "代码 AOB，可留空则从 locate_code_aob 缓存读取"),
            value_target = Prop("string", "改值目标", "999999999"),
            multiplier = Prop("number", "收入倍率（hook_func）", 5),
            include_hook = Prop("boolean", "有 code AOB 时保存 hook_func", true),
            category = Prop("string", "分组", "资源"),
            toggle_target_value = Prop("string", "锁定目标值（toggle）", "999999999")
        }, ["address", "user_goal"]),
        Tool("save_game_mod", "保存修改项到游戏修改器（重启后自动定位）", new
        {
            name = Prop("string", "修改项名称"),
            user_goal = Prop("string", "用户确认的功能意图原话摘要（≥4字，须先询问用户）"),
            resolve_type = Prop("string", "static/pointer/aob"),
            value_type = Prop("string", "Int32 等", "Int32"),
            target_value = Prop("string", "目标数值"),
            static_address = Prop("string", "静态地址（resolve_type=static）"),
            module = Prop("string", "模块名（pointer/aob）"),
            base_offset_hex = Prop("string", "基址偏移十六进制"),
            offsets = Prop("array", "指针偏移列表，如 [\"0x10\",\"0x20\"]"),
            aob_pattern = Prop("string", "AOB 特征码"),
            aob_value_offset = Prop("integer", "AOB 命中后数值相对偏移", 0),
            use_last_locate = Prop("boolean", "复用同 address 的 locate 缓存", false),
            address = Prop("string", "十六进制地址（use_last_locate 时必填）", ""),
            category = Prop("string", "分组名，如 玩家/资源/战斗", ""),
            mod_kind = Prop("string", "value/toggle/hook_multiply/hook_func", "value"),
            multiplier = Prop("number", "hook_multiply 倍率", 2),
            continuous_apply = Prop("boolean", "是否持续定时写入", false),
            hotkey_modifiers = Prop("integer", "热键修饰键 Win32 MOD_* 组合，0 无", 0),
            hotkey_key = Prop("integer", "热键虚拟键码 VK，0 无", 0)
        }, ["name", "user_goal", "resolve_type", "target_value"]),
        Tool("apply_game_mods", "对当前进程应用已保存游戏的已启用修改项", new
        {
            process_name = Prop("string", "进程名，留空则用当前附加进程")
        }),
        Tool("list_game_mods", "列出游戏修改器中已保存的修改项", new
        {
            process_name = Prop("string", "进程名，留空则用当前附加进程"),
            include_technical = Prop("boolean", "是否包含地址/指针等技术字段", false)
        }),
        Tool("update_game_mod", "更新已有修改项", new
        {
            mod_id = Prop("string", "修改项 id"),
            name = Prop("string", "按名称查找（mod_id 为空时使用）"),
            new_name = Prop("string", "新功能名称"),
            category = Prop("string", "分组"),
            mod_kind = Prop("string", "toggle/value"),
            target_value = Prop("string", "目标值"),
            enabled = Prop("boolean", "是否启用"),
            continuous_apply = Prop("boolean", "持续定时写入"),
            hotkey_modifiers = Prop("integer", "热键修饰", 0),
            hotkey_key = Prop("integer", "热键 VK", 0),
            process_name = Prop("string", "进程名")
        }),
        Tool("delete_game_mod", "删除修改项", new
        {
            mod_id = Prop("string", "修改项 id"),
            name = Prop("string", "按名称删除"),
            process_name = Prop("string", "进程名")
        }),
        Tool("save_address_to_mod", "将地址原样 static 保存到修改器（仅当前会话有效；跨重启请 locate + save_game_mod/save_stable_mod）", new
        {
            name = Prop("string", "功能名称"),
            user_goal = Prop("string", "用户确认的功能意图原话摘要（≥4字）"),
            address = Prop("string", "十六进制地址，留空则用地址列表选中行"),
            value_type = Prop("string", "Int32 等", "Int32"),
            target_value = Prop("string", "目标值"),
            category = Prop("string", "分组", ""),
            mod_kind = Prop("string", "toggle/value", "toggle"),
            continuous_apply = Prop("boolean", "持续写入", true),
            process_name = Prop("string", "进程名")
        }, ["name", "user_goal"]),
        Tool("locate_stable_address", "一键稳定定位：pointer 优先，失败则生成结构型 AOB（数值位通配符）", new
        {
            address = Prop("string", "十六进制地址"),
            value_type = Prop("string", "Byte/Int16/Int32/Int64/Float/Double", "Float"),
            verify_hint = Prop("string", "当前已知值，用于校验读回", ""),
            force_retry = Prop("boolean", "已失败地址强制重试（换场景/改值后）", false),
            pointer_max_level = Prop("integer", "指针扫描最大层级，默认 8", 8),
            pointer_max_offset = Prop("integer", "指针扫描最大偏移，默认 32768", 32768)
        }, ["address"]),
        Tool("save_stable_mod", "稳定入库：可 use_last_locate 复用缓存，或传 resolve 参数；否则自动 locate", new
        {
            name = Prop("string", "功能名称"),
            user_goal = Prop("string", "用户确认的功能意图原话摘要（≥4字，须先询问用户）"),
            address = Prop("string", "十六进制地址"),
            value_type = Prop("string", "Int32/Float 等", "Int32"),
            target_value = Prop("string", "目标值"),
            category = Prop("string", "分组", ""),
            mod_kind = Prop("string", "toggle/value", "toggle"),
            continuous_apply = Prop("boolean", "持续写入", true),
            use_last_locate = Prop("boolean", "复用同 address 的 locate 缓存，跳过重复扫描", false),
            resolve_type = Prop("string", "pointer/aob，与 locate 结果一致时可传入", ""),
            aob_pattern = Prop("string", "结构型 AOB（来自 locate next_action）", ""),
            aob_value_offset = Prop("integer", "AOB 数值偏移", 0),
            module = Prop("string", "模块名", ""),
            base_offset_hex = Prop("string", "pointer 基址偏移", ""),
            offsets = Prop("array", "pointer 偏移链"),
            process_name = Prop("string", "进程名")
        }, ["name", "user_goal", "address"]),
        Tool("record_ai_experience", "记录本游戏失败经验（Hook 闪退、策略不可用等），供下次同进程加载时参考", new
        {
            category = Prop("string", "如 hook_inject / hook_multiply / scan_strategy"),
            message = Prop("string", "失败摘要"),
            mod_id = Prop("string", "关联修改项 id，可留空"),
            avoid = Prop("string", "应避免的工具或策略，逗号分隔"),
            prefer = Prop("string", "建议替代方案，逗号分隔"),
            block_auto_hook = Prop("boolean", "是否禁止 Hook 自动注入", true),
            process_name = Prop("string", "进程名，留空则用当前附加进程")
        }, ["category", "message"]),
        Tool("infer_struct_layout", "根据多个地址/类型推断结构体布局（相对最小地址的偏移）", new
        {
            addresses = Prop("array", "元素: {address, type, fieldName?}", "[]"),
            template_name = Prop("string", "可选模板名", ""),
            save = Prop("boolean", "是否保存为 struct 模板", false),
            process_name = Prop("string", "进程名")
        }, ["addresses"]),
        Tool("save_struct_template", "保存结构体字段模板到 structs.json", new
        {
            name = Prop("string", "模板名称"),
            fields = Prop("array", "字段列表 {name, offset, type}", "[]"),
            notes = Prop("string", "备注", ""),
            process_name = Prop("string", "进程名")
        }, ["name", "fields"]),
        Tool("list_struct_templates", "列出已保存的结构体模板", new
        {
            process_name = Prop("string", "进程名")
        }),
        Tool("read_struct_fields", "按模板批量读取结构体字段", new
        {
            template_name = Prop("string", "模板名或 id"),
            base_address = Prop("string", "结构体基址十六进制"),
            process_name = Prop("string", "进程名")
        }, ["template_name", "base_address"]),
        Tool("write_struct_field", "写入结构体某字段", new
        {
            template_name = Prop("string", "模板名或 id"),
            base_address = Prop("string", "基址"),
            field_name = Prop("string", "字段名"),
            value = Prop("string", "写入值"),
            process_name = Prop("string", "进程名")
        }, ["template_name", "base_address", "field_name", "value"]),
        Tool("save_coord", "保存坐标点（XYZ 偏移或显式地址）", new
        {
            name = Prop("string", "坐标名称"),
            template_name = Prop("string", "结构体模板，可留空", ""),
            base_address = Prop("string", "基址，可留空", ""),
            x_offset = Prop("string", "X 偏移", "0x0"),
            y_offset = Prop("string", "Y 偏移", "0x4"),
            z_offset = Prop("string", "Z 偏移", "0x8"),
            x_address = Prop("string", "X 绝对地址，可留空", ""),
            y_address = Prop("string", "Y 绝对地址，可留空", ""),
            z_address = Prop("string", "Z 绝对地址，可留空", ""),
            process_name = Prop("string", "进程名")
        }, ["name"]),
        Tool("teleport_to_coord", "写入 XYZ 浮点到已保存坐标或显式地址", new
        {
            coord_name = Prop("string", "已保存坐标名，可留空"),
            x = Prop("number", "目标 X"),
            y = Prop("number", "目标 Y"),
            z = Prop("number", "目标 Z"),
            x_address = Prop("string", "X 地址，coord_name 为空时使用", ""),
            y_address = Prop("string", "Y 地址", ""),
            z_address = Prop("string", "Z 地址", ""),
            process_name = Prop("string", "进程名")
        }, ["x", "y", "z"]),
        Tool("save_speed_mod", "保存 timeScale 类 hook_func 修改项（默认 disabled，不即时注入）", new
        {
            name = Prop("string", "功能名，如 加速"),
            user_goal = Prop("string", "用户意图摘要"),
            aob_pattern = Prop("string", "函数 AOB"),
            module = Prop("string", "模块名", ""),
            multiplier = Prop("number", "timeScale 倍率", 2),
            category = Prop("string", "分组", "系统"),
            process_name = Prop("string", "进程名")
        }, ["name", "user_goal", "aob_pattern"])
    ];

    public async Task<string> ExecuteAsync(string toolName, string argumentsJson, CancellationToken ct)
    {
        FileLogger.LogTool(toolName);
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            var args = doc.RootElement;
            var policyError = _policy.Validate(toolName, args);
            if (policyError != null)
            {
                FileLogger.LogError($"工具 {toolName} 策略拒绝: {policyError}");
                return policyError;
            }
            var result = toolName switch
            {
                "read_memory" => ReadMemory(args),
                "batch_read_memory" => BatchReadMemory(args),
                "write_memory" => WriteMemory(args),
                "query_address_info" => QueryAddressInfo(args),
                "diagnose_write_failure" => DiagnoseWriteFailure(args),
                "scan_memory" => await ScanMemoryAsync(args, ct).ConfigureAwait(false),
                "list_found" => await ListFoundAsync(args, ct).ConfigureAwait(false),
                "list_address_list" => ListAddressList(),
                "pointer_scan" => await PointerScanAsync(args, ct).ConfigureAwait(false),
                "aob_scan" => await AobScanAsync(args, ct).ConfigureAwait(false),
                "inject_hook_dll" => InjectHookDll(),
                "hook_set_multiply" => HookSetMultiply(args),
                "hook_set_intercept" => HookSetIntercept(args),
                "hook_remove" => HookRemove(args),
                "start_debug_session" => StartDebugSession(),
                "stop_debug_session" => StopDebugSession(),
                "set_hw_breakpoint" => SetHwBreakpoint(args),
                "wait_breakpoint" => WaitBreakpoint(args),
                "init_heap_trace" => HeapTraceToolHandlers.InitHeapTrace(args, _main),
                "start_display_trace" => HeapTraceToolHandlers.StartDisplayTrace(args),
                "trace_access_chain_step" => HeapTraceToolHandlers.TraceAccessChainStep(args),
                "analyze_breakpoint_hit" => HeapTraceToolHandlers.AnalyzeBreakpointHit(args),
                "trace_access_chain_continue" => HeapTraceToolHandlers.TraceAccessChainContinue(args),
                "verify_candidate" => await HeapTraceToolHandlers.VerifyCandidateAsync(args, ct).ConfigureAwait(false),
                "verify_pointer_chain_restart" => HeapTraceToolHandlers.VerifyPointerChainRestart(args),
                "pointer_scan_dual_snapshot" => await HeapTraceToolHandlers.PointerScanDualSnapshotAsync(args, ct).ConfigureAwait(false),
                "export_pointer_chain_archive" => HeapTraceToolHandlers.ExportPointerChainArchive(args),
                "locate_code_aob" => await LocateCodeAobAsync(args, ct).ConfigureAwait(false),
                "continue_debug" => ContinueDebug(),
                "save_gold_mod_pack" => SaveGoldModPack(args),
                "save_game_mod" => SaveGameMod(args),
                "apply_game_mods" => ApplyGameMods(args),
                "list_game_mods" => ListGameMods(args),
                "update_game_mod" => UpdateGameMod(args),
                "delete_game_mod" => DeleteGameMod(args),
                "save_address_to_mod" => await SaveAddressToModAsync(args, ct).ConfigureAwait(false),
                "locate_stable_address" => await LocateStableAddressAsync(args, ct).ConfigureAwait(false),
                "save_stable_mod" => await SaveStableModAsync(args, ct).ConfigureAwait(false),
                "record_ai_experience" => RecordAiExperience(args),
                "infer_struct_layout" => InferStructLayout(args),
                "save_struct_template" => SaveStructTemplate(args),
                "list_struct_templates" => ListStructTemplates(args),
                "read_struct_fields" => ReadStructFields(args),
                "write_struct_field" => WriteStructField(args),
                "save_coord" => SaveCoord(args),
                "teleport_to_coord" => TeleportToCoord(args),
                "save_speed_mod" => SaveSpeedMod(args),
                _ => $"未知工具: {toolName}"
            };
            return result;
        }
        catch (Exception ex)
        {
            FileLogger.LogError($"工具 {toolName} 执行异常", ex);
            return $"工具执行错误: {ex.Message}";
        }
    }

    private string ReadMemory(JsonElement args)
    {
        if (!TryParseAddress(args, "address", out var addr)) return "地址无效";
        var type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Int32"));
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        var buf = new byte[GmeNative.GME_GetValueTypeSize(type)];
        if (!GmeNative.GME_ReadMemory(addr, buf, (uint)buf.Length))
            return $"读取失败: {GmeNative.GetLastError()}";

        var sb = new StringBuilder($"0x{addr:X} ({type}) = {FormatBytes(buf, type)}");
        if (type == GmeValueType.Float && buf.Length >= 4)
        {
            var f = Math.Abs(BitConverter.ToSingle(buf, 0));
            var asInt = BitConverter.ToInt32(buf, 0);
            if (f > 0 && f < 1e-20 && Math.Abs(asInt) > 100)
            {
                sb.AppendLine();
                sb.Append($"提示: Float 读值极小，同地址 Int32={asInt}；可能类型不匹配，请确认 scan 用的 value_type。");
            }
        }
        return sb.ToString();
    }

    private string WriteMemory(JsonElement args)
    {
        if (!TryParseAddress(args, "address", out var addr)) return "地址无效";
        var type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Int32"));
        var value = GetStr(args, "value");
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        byte[] bytes;
        try { bytes = GmeNative.ValueToBytes(type, value); }
        catch { return "数值格式无效"; }
        if (GmeNative.GME_WriteMemory(addr, bytes, (uint)bytes.Length))
            return $"写入成功: 0x{addr:X} = {value}";
        return $"写入失败: {GmeNative.GetLastError()}";
    }

    private string QueryAddressInfo(JsonElement args)
    {
        if (!TryParseAddress(args, "address", out var addr)) return "地址无效";
        var sb = new StringBuilder();
        var ctx = new AiContextBuilder();
        sb.Append(ctx.BuildKnownAddressPrompt(
            _main.GetAttachedProcess(), addr,
            ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Int32")),
            null, "简要查询"));
        return sb.ToString();
    }

    private string DiagnoseWriteFailure(JsonElement args)
    {
        if (!TryParseAddress(args, "address", out var addr)) return "地址无效";
        var type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Int32"));
        var value = GetStr(args, "value", "0");
        var sb = new StringBuilder();
        sb.AppendLine($"目标: 0x{addr:X}, 类型: {type}, 值: {value}");

        if (!GmeNative.GME_IsAttached())
        {
            sb.AppendLine("诊断: 未附加进程");
            return sb.ToString();
        }

        var nameSb = new StringBuilder(260);
        if (GmeNative.GME_QueryAddressInfo(addr, nameSb, 260, out var modOff, out var protect))
        {
            sb.AppendLine($"模块: {nameSb}, 偏移: +0x{modOff:X}, 保护: {GmeNative.FormatProtect(protect)}");
            if ((protect & 0x02) == 0)
                sb.AppendLine("可能原因: 内存为只读，需找真实数据源或使用 pointer/aob 定位可写副本");
        }
        else
            sb.AppendLine("无法查询模块/保护，地址可能已失效（动态地址）");

        byte[] bytes;
        try { bytes = GmeNative.ValueToBytes(type, value); }
        catch { return sb + "数值格式无效"; }

        var readBuf = new byte[Math.Max(8, bytes.Length)];
        if (GmeNative.GME_ReadMemory(addr, readBuf, (uint)readBuf.Length))
            sb.AppendLine($"当前值: {FormatBytes(readBuf, type)}");
        else
            sb.AppendLine($"读取失败: {GmeNative.GetLastError()}");

        var writeOk = GmeNative.GME_WriteMemory(addr, bytes, (uint)bytes.Length);
        if (writeOk)
            sb.AppendLine("写入测试: 成功");
        else
        {
            sb.AppendLine($"写入测试: 失败 — {GmeNative.GetLastError()}");
            sb.AppendLine("classification=readonly_or_protected");
            sb.AppendLine("建议: 使用 pointer_scan 找稳定指针链，或 aob_scan 找特征码后 save_game_mod");
        }

        if (writeOk)
        {
            var verifyBuf = new byte[bytes.Length];
            if (GmeNative.GME_ReadMemory(addr, verifyBuf, (uint)verifyBuf.Length))
            {
                var same = verifyBuf.AsSpan().SequenceEqual(bytes);
                if (!same)
                {
                    sb.AppendLine("classification=rebound");
                    sb.AppendLine($"读回值: {FormatBytes(verifyBuf, type)}（与写入不一致，可能被游戏回滚）");
                    sb.AppendLine("建议: 启用 continuous_apply 锁定，或 locate_stable_address 找真实数据源");
                }
                else if (type is GmeValueType.Int32 or GmeValueType.Float or GmeValueType.Int16)
                {
                    if (TryParseNumericCap(value, type, verifyBuf, out var capHint))
                    {
                        sb.AppendLine("classification=cap-suggest");
                        sb.AppendLine($"cap_hint: {capHint}");
                        sb.AppendLine("建议: 目标值可能超过游戏上限，尝试更小的 target_value");
                    }
                }
            }
        }

        if (writeOk && AddressKindHelper.Classify(addr, out _, out _) == "heap")
        {
            sb.AppendLine("判定: 可能是 UI 显示副本（堆地址写入成功但游戏/UI 可能不变）");
            sb.AppendLine("next_action=init_heap_trace(ui_write_ineffective=true) → start_display_trace");
        }
        return sb.ToString();
    }

    private async Task<string> ScanMemoryAsync(JsonElement args, CancellationToken ct)
    {
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        var modeStr = GetStr(args, "mode", "Exact");
        var typeStr = GetStr(args, "value_type", "Int32");
        var value = GetStr(args, "value");
        var fuzzy = GetStr(args, "fuzzy_filter", "Changed");
        var isNextScan = modeStr.Equals("NextExact", StringComparison.OrdinalIgnoreCase)
                         || modeStr.Equals("NextFuzzy", StringComparison.OrdinalIgnoreCase);
        var type = ScanValueTypeInferrer.Infer(typeStr, value, LastUserMessage, _lastScanValueType, isNextScan);
        var scanType = type == GmeValueType.All ? GmeValueType.Int32 : type;
        var scanFlags = _main.GetScanFlagsForValue(scanType, value);
        if (modeStr.Equals("ExactGt", StringComparison.OrdinalIgnoreCase) ||
            modeStr.Equals("Greater", StringComparison.OrdinalIgnoreCase))
            scanFlags |= (uint)GmeScanFlags.CompareGreater;
        else if (modeStr.Equals("ExactLt", StringComparison.OrdinalIgnoreCase) ||
                 modeStr.Equals("Less", StringComparison.OrdinalIgnoreCase))
            scanFlags |= (uint)GmeScanFlags.CompareLess;
        if (GetBool(args, "exclude_system_modules", true))
            scanFlags |= (uint)GmeScanFlags.ExcludeSystemModules;
        if (GetBool(args, "writable_only", false))
            scanFlags |= (uint)GmeScanFlags.Writable;
        if (GetBool(args, "private_only", false))
            scanFlags |= (uint)GmeScanFlags.Private;
        if (GetBool(args, "image_only", false))
            scanFlags |= (uint)GmeScanFlags.Image;

        await _main.Dispatcher.InvokeAsync(() => _main.ApplyScanUiState(type, value));

        if (modeStr.Equals("NextFuzzy", StringComparison.OrdinalIgnoreCase))
        {
            var filter = fuzzy.ToLowerInvariant() switch
            {
                "all" => GmeFuzzyFilter.All,
                "unchanged" => GmeFuzzyFilter.Unchanged,
                "increased" => GmeFuzzyFilter.Increased,
                "decreased" => GmeFuzzyFilter.Decreased,
                _ => GmeFuzzyFilter.Changed
            };
            if (!GmeNative.GME_NextScanEx(filter, type, Array.Empty<byte>(), 0, 0))
                return $"下一扫失败: {GmeNative.GetLastError()}";
            await _main.WaitForScanCompleteAsync(ct).ConfigureAwait(false);
            await _main.ReloadScanResultsAsync(ct).ConfigureAwait(false);
            _lastScanValueType = type;
            RecordScanHistoryFromTool("NextFuzzy", type, value, 0);
            return FormatScanCompleteSummary("模糊下一扫", type);
        }

        byte[] valueBytes;
        if (modeStr.Equals("Fuzzy", StringComparison.OrdinalIgnoreCase))
            valueBytes = new byte[GmeNative.GME_GetValueTypeSize(scanType)];
        else
        {
            try { valueBytes = GmeNative.ValueToBytes(scanType, value); }
            catch { return "数值格式无效"; }
        }

        if (modeStr.Equals("NextExact", StringComparison.OrdinalIgnoreCase))
        {
            if (!GmeNative.GME_NextScanEx(GmeFuzzyFilter.Changed, type, valueBytes, (uint)valueBytes.Length, scanFlags))
                return $"精确下一扫失败: {GmeNative.GetLastError()}";
            await _main.WaitForScanCompleteAsync(ct).ConfigureAwait(false);
            await _main.ReloadScanResultsAsync(ct).ConfigureAwait(false);
            _lastScanValueType = type;
            RecordScanHistoryFromTool("NextExact", type, value, scanFlags);
            return FormatScanCompleteSummary("精确下一扫", type);
        }

        var scanMode = modeStr.ToLowerInvariant() switch
        {
            "fuzzy" => GmeScanMode.Fuzzy,
            "encrypted" => GmeScanMode.Encrypted,
            _ => GmeScanMode.Exact
        };
        if (!GmeNative.GME_StartScan(scanMode, type, valueBytes, (uint)valueBytes.Length, 0, scanFlags))
            return $"扫描启动失败: {GmeNative.GetLastError()}";

        await _main.WaitForScanCompleteAsync(ct).ConfigureAwait(false);
        await _main.ReloadScanResultsAsync(ct).ConfigureAwait(false);
        _lastScanValueType = type;
        RecordScanHistoryFromTool(modeStr, type, value, scanFlags);
        return FormatScanCompleteSummary($"{scanMode} 扫描 ({type}, 值={value})", type);
    }

    private void RecordScanHistoryFromTool(string modeStr, GmeValueType type, string value, uint flags)
    {
        var proc = _main.GetAttachedProcess();
        if (proc == null) return;
        var count = _main.GetEngineScanResultCount();
        GameDataStore.RecordScanHistory(proc.Name, new ScanHistoryEntry
        {
            Mode = modeStr,
            ValueType = type.ToString(),
            Value = value,
            Flags = flags,
            ResultCount = count
        });
    }

    private string FormatScanCompleteSummary(string label, GmeValueType scanType)
    {
        var total = _main.GetEngineScanResultCount();
        if (total == 0)
            return $"{label}完成，Found 0 条（可换 value_type 如 Float，或先用 list_found 查看用户已扫结果）";

        var preview = _main.ReadEngineScanResults(3).ToList();
        if (preview.Count == 0)
            preview = _main.GetFoundResults().Take(3).ToList();

        var sb = new StringBuilder($"{label}完成，共 {total} 条。前 {preview.Count} 条:\n");
        foreach (var item in preview)
            sb.AppendLine($"0x{item.Address:X} | {item.ValueText} | {item.TypeText} | {item.ModuleName}{item.ModuleOffsetHex}");
        sb.AppendLine("可用 list_found 查看更多。");
        sb.AppendLine($"扫描类型={scanType}；数值变动时请 mode=NextExact 并保持 value_type={scanType}。");
        sb.AppendLine("若地址已确认：跨重启用 locate_stable_address → save_game_mod；仅本次会话试玩用 save_address_to_mod（static）。");
        return sb.ToString().TrimEnd();
    }

    private async Task<string> ListFoundAsync(JsonElement args, CancellationToken ct)
    {
        var limit = args.TryGetProperty("limit", out var l) && l.TryGetInt32(out var n) ? n : 20;
        await _main.ReloadScanResultsAsync(ct).ConfigureAwait(false);

        var items = _main.GetFoundResults().ToList();
        var source = "Found UI（已同步引擎）";
        if (items.Count == 0)
        {
            items = _main.ReadEngineScanResults(limit).ToList();
            source = "引擎直读";
        }

        if (items.Count == 0) return "Found 列表为空（请先 scan_memory 或手动 CE 扫描）";

        var total = _main.GetEngineScanResultCount();
        if (total == 0) total = (uint)items.Count;
        var sb = new StringBuilder($"Found 共 {total} 条（{source}），显示前 {Math.Min(limit, items.Count)} 条:\n");
        foreach (var item in items.Take(limit))
            sb.AppendLine($"0x{item.Address:X} | {item.ValueText} | {item.TypeText} | {item.ModuleName}{item.ModuleOffsetHex}");
        return sb.ToString();
    }

    private string ListAddressList()
    {
        var items = _main.GetAddressListItems();
        if (items.Count == 0) return "地址列表为空";
        var sb = new StringBuilder($"地址列表共 {items.Count} 条:\n");
        foreach (var item in items.Take(30))
            sb.AppendLine($"{item.DescriptionOrAddress} | 0x{item.Address:X} | {item.TypeText} | {item.ValueText}");
        return sb.ToString();
    }

    private async Task<string> PointerScanAsync(JsonElement args, CancellationToken ct)
    {
        if (!TryParseAddress(args, "address", out var addr)) return "地址无效";
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        var maxLevel = args.TryGetProperty("max_level", out var lv) && lv.TryGetInt32(out var l) && l > 0
            ? (uint)Math.Min(l, 8)
            : PointerScanService.LocateDefaultMaxLevel;
        var maxOffset = args.TryGetProperty("max_offset", out var mo) && mo.TryGetInt32(out var o) && o > 0
            ? (uint)o
            : PointerScanService.LocateDefaultMaxOffset;
        if (!PointerScanService.StartPointerScan(addr, maxLevel, maxOffset, true))
            return $"指针扫描启动失败: {GmeNative.GetLastError()}";
        var results = await PointerScanService.WaitForPointerResultsAsync(ct: ct).ConfigureAwait(false);
        if (results.Count == 0) return "指针扫描完成，未找到链";
        var proc = _main.GetAttachedProcess();
        var purpose = GetStr(args, "purpose", GetStr(args, "category", GetStr(args, "user_goal")));
        var ranked = PointerScanService.RankTopN(results, 10, proc?.Name, purpose);
        if (ranked.Count == 0) return "指针扫描完成，无有效模块链";
        var sb = new StringBuilder($"找到 {results.Count} 条指针链，Top {ranked.Count}（purpose={purpose}）:\n");
        foreach (var r in ranked)
            sb.AppendLine($"[score={r.Score}] {r.Info.ChainText} {r.Info.OffsetsText} | {r.PurposeLabel}");
        sb.AppendLine("推荐 locate_stable_address 或 save_stable_mod；禁止用当前数值 hex 作 AOB。");
        AppendPointerSaveJson(sb, ranked[0].Info);
        return sb.ToString();
    }

    private static void AppendPointerSaveJson(StringBuilder sb, PointerChainInfo top)
    {
        var chain = top.Chain;
        var offsets = new List<string>();
        for (var i = 0; i < chain.OffsetCount && i < chain.Offsets.Length; i++)
            offsets.Add($"0x{chain.Offsets[i]:X}");

        var payload = new
        {
            resolve_type = "pointer",
            module = chain.ModuleName ?? "",
            base_offset_hex = chain.BaseOffset.ToString("X"),
            offsets
        };
        sb.AppendLine("save_game_mod 参数 JSON:");
        sb.AppendLine(JsonSerializer.Serialize(payload));
    }

    private async Task<string> AobScanAsync(JsonElement args, CancellationToken ct)
    {
        var pattern = GetStr(args, "pattern");
        if (string.IsNullOrWhiteSpace(pattern)) return "AOB 模式不能为空";
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        var module = GetStr(args, "module");
        var modArg = string.IsNullOrWhiteSpace(module) ? null : module;
        var results = await PointerScanService.RunAobScanAsync(pattern, modArg, ct: ct).ConfigureAwait(false);
        if (results.Count == 0)
        {
            var scopeHint = string.IsNullOrWhiteSpace(modArg)
                ? "（未指定 module 时扫描全进程，较慢；建议传 module 如 Game.exe）"
                : "";
            return "AOB 扫描完成，未命中" + scopeHint;
        }
        var sb = new StringBuilder($"命中 {results.Count} 处，前 5 条:\n");
        foreach (var r in results.Take(5))
            sb.AppendLine($"0x{r.Address:X} | {r.ModuleName}+0x{r.ModuleOffset:X}");
        sb.AppendLine("命中后请 locate_stable_address 验证，再 save_stable_mod；勿用纯数值特征 save_game_mod(aob)。");
        return sb.ToString();
    }

    private string BatchReadMemory(JsonElement args)
    {
        if (!TryParseAddress(args, "address", out var baseAddr)) return "地址无效";
        var type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Float"));
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        var size = (int)GmeNative.GME_GetValueTypeSize(type);
        var sb = new StringBuilder($"基址 0x{baseAddr:X} ({type}):\n");

        if (!args.TryGetProperty("offsets", out var offArr) || offArr.ValueKind != JsonValueKind.Array)
        {
            var buf = new byte[size];
            if (!GmeNative.GME_ReadMemory(baseAddr, buf, (uint)size))
                return $"读取失败: {GmeNative.GetLastError()}";
            sb.AppendLine($"  +0x0 → {FormatBytes(buf, type)}");
            return sb.ToString().TrimEnd();
        }

        foreach (var offEl in offArr.EnumerateArray())
        {
            var offStr = offEl.GetString() ?? offEl.ToString();
            if (!TryParseOffset(offStr, out var delta)) continue;
            var addr = (ulong)((long)baseAddr + delta);
            var buf = new byte[size];
            if (!GmeNative.GME_ReadMemory(addr, buf, (uint)size))
                sb.AppendLine($"  {offStr} → 读取失败");
            else
                sb.AppendLine($"  {offStr} (0x{addr:X}) → {FormatBytes(buf, type)}");
        }
        return sb.ToString().TrimEnd();
    }

    private static bool TryParseOffset(string text, out long delta)
    {
        delta = 0;
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return long.TryParse(text[2..], System.Globalization.NumberStyles.HexNumber, null, out delta);
        return long.TryParse(text, out delta);
    }

    private string InjectHookDll()
    {
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        if (GmeNative.GME_IsHookDllInjected()) return "Hook DLL 已注入";
        var path = GmeNative.ResolveHookDllPath();
        if (GmeNative.GME_InjectHookDll(path)) return "Hook DLL 注入成功";
        var err = $"注入失败: {GmeNative.GetLastError()}";
        var profile = _main.ResolveModifierProfile();
        if (profile != null)
            AiExperienceService.RecordHookFailure(profile, null, "hook_inject", err);
        return err;
    }

    private string HookSetMultiply(JsonElement args)
    {
        if (!TryParseAddress(args, "address", out var addr)) return "地址无效";
        var type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Float"));
        var mult = 2f;
        if (args.TryGetProperty("multiplier", out var m))
        {
            if (m.ValueKind == JsonValueKind.Number) mult = (float)m.GetDouble();
            else float.TryParse(m.GetString(), out mult);
        }
        if (mult <= 0) mult = 2f;

        var inject = InjectHookDll();
        if (inject.StartsWith("注入失败")) return inject;

        if (GmeNative.GME_HookSetMultiply(addr, type, mult))
            return $"已对 0x{addr:X} 设置 {type} ×{mult} Hook";
        var hookErr = $"Hook 设置失败: {GmeNative.GetLastError()}";
        var profile = _main.ResolveModifierProfile();
        if (profile != null)
            AiExperienceService.RecordHookFailure(profile, null, "hook_multiply", hookErr);
        return hookErr;
    }

    private string HookSetIntercept(JsonElement args)
    {
        if (!TryParseAddress(args, "func_address", out var funcAddr) &&
            !TryParseAddress(args, "address", out funcAddr))
            return "func_address 无效";
        var mult = 2f;
        if (args.TryGetProperty("multiplier", out var m))
        {
            if (m.ValueKind == JsonValueKind.Number) mult = (float)m.GetDouble();
            else float.TryParse(m.GetString(), out mult);
        }
        if (mult <= 0) mult = 2f;
        var inject = InjectHookDll();
        if (inject.StartsWith("注入失败")) return inject;
        var retType = GetStr(args, "return_type", "Float");
        var ok = string.Equals(retType, "Float", StringComparison.OrdinalIgnoreCase)
            ? GmeNative.GME_HookSetInterceptFloat(funcAddr, mult)
            : GmeNative.GME_HookSetIntercept(funcAddr, mult);
        if (ok) return $"已对函数 0x{funcAddr:X} 设置 ×{mult} Hook（{retType} 返回）";
        var hookErr = $"Hook 设置失败: {GmeNative.GetLastError()}";
        var profile = _main.ResolveModifierProfile();
        if (profile != null)
            AiExperienceService.RecordHookFailure(profile, null, "hook_func", hookErr);
        return hookErr;
    }

    private string StartDebugSession()
    {
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        if (GmeNative.GME_StartDebugSession()) return "调试会话已启动";
        return $"启动失败: {GmeNative.GetLastError()}";
    }

    private string StopDebugSession()
    {
        if (GmeNative.GME_StopDebugSession()) return "调试会话已停止";
        return $"停止失败: {GmeNative.GetLastError()}";
    }

    private string SetHwBreakpoint(JsonElement args)
    {
        if (!TryParseAddress(args, "address", out var addr)) return "地址无效";
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        if (!GmeNative.GME_IsDebugSessionActive() && !GmeNative.GME_StartDebugSession())
            return $"调试会话启动失败: {GmeNative.GetLastError()}";
        var accessStr = GetStr(args, "access", "write").ToLowerInvariant();
        // x86 HW BP 无纯 read；read → readwrite，避免误设为执行断点
        var access = accessStr switch
        {
            "read" or "readwrite" => GmeBpAccess.ReadWrite,
            _ => GmeBpAccess.Write
        };
        if (accessStr == "read") accessStr = "readwrite";
        var slot = args.TryGetProperty("slot", out var s) && s.TryGetUInt32(out var sv) ? sv : 0u;
        if (slot > 3) return "slot 须为 0-3";
        var oneShot = !args.TryGetProperty("one_shot", out var os) || os.ValueKind != JsonValueKind.False;
        uint sizeBytes = 4;
        if (args.TryGetProperty("size_bytes", out var sz) && sz.TryGetUInt32(out var szv) &&
            szv is 1 or 2 or 4 or 8)
            sizeBytes = szv;
        else
        {
            var vt = GetStr(args, "value_type");
            if (!string.IsNullOrWhiteSpace(vt))
            {
                var type = ProfileResolveHelper.ParseValueType(vt);
                sizeBytes = type is GmeValueType.Double or GmeValueType.Int64 ? 8u : 4u;
            }
        }
        if (GmeNative.GME_SetHwBreakpointEx(addr, access, slot, sizeBytes, oneShot))
            return $"已在 slot {slot} 设置 {accessStr} 断点 @ 0x{addr:X}（{sizeBytes}字节, one_shot={oneShot}）。" +
                   "请让用户在游戏中触发一次，再调用 wait_breakpoint。";
        return $"设置断点失败: {GmeNative.GetLastError()}";
    }

    private string WaitBreakpoint(JsonElement args)
    {
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        var timeout = args.TryGetProperty("timeout_ms", out var t) && t.TryGetInt32(out var ms) ? (uint)ms : 30000u;
        if (!GmeNative.GME_WaitBreakpoint(out var info, timeout))
        {
            var msg = $"等待断点超时（{timeout}ms）。请确认已 set_hw_breakpoint 且用户已在游戏中触发得金币/卖物品。";
            var profile = _main.ResolveModifierProfile();
            if (profile != null)
            {
                AiExperienceService.Record(profile, new AiExperienceEntry
                {
                    Category = "breakpoint_timeout",
                    Message = msg,
                    Avoid = "hook_set_intercept 无函数地址",
                    Prefer = "save toggle/value, save hook_func after AOB",
                    BlockAutoHook = false
                });
            }
            return msg + " 已记录经验；可改用 save toggle 锁金币或 aob_scan→save hook_func。" +
                   (PointerChainTraceSession.TryGet(out _, out _, out _, out _)
                       ? " 堆溯源可改 pointer_scan_dual_snapshot。"
                       : "");
        }

        // 堆溯源：OneShot 已清 DR，勿 StopDebugSession，避免多层反复 DebugActiveProcess
        WriteWatchLogService.LogBreakpointHit(_main.GetAttachedProcess()?.Name, info);
        return FormatBreakpointHit(info);
    }

    private string ContinueDebug()
    {
        if (GmeNative.GME_ContinueDebug()) return "已继续运行";
        return $"继续失败: {GmeNative.GetLastError()}";
    }

    private static string FormatBreakpointHit(GmeBpHitInfo info)
    {
        BreakpointSessionCache.Store(info);
        var sb = new StringBuilder();
        if (PointerChainTraceSession.TryGet(out _, out _, out _, out _))
            sb.AppendLine("next_action=analyze_breakpoint_hit（堆指针链溯源，勿 locate_code_aob / pointer_scan 原数据地址）");
        else
            sb.AppendLine("next_action=locate_code_aob（勿 locate_stable_address / pointer_scan 原数据地址）");
        sb.AppendLine($"断点命中 slot={info.Slot} 监控地址=0x{info.Address:X}");
        sb.AppendLine($"RIP=0x{info.Rip:X} （写入指令地址）");
        var funcEntry = CodeAobLocator.FindFunctionEntry(info.Rip);
        if (funcEntry != 0)
        {
            sb.AppendLine($"func_entry=0x{funcEntry:X} （下一步：locate_code_aob 或 save_gold_mod_pack）");
            var nameSb = new StringBuilder(260);
            if (GmeNative.GME_QueryModuleInfo(funcEntry, nameSb, 260, out var modOff) && modOff != 0)
            {
                var modFile = ModuleNameHelper.ExtractFileName(nameSb.ToString()) ?? nameSb.ToString();
                sb.AppendLine($"module_offset={modFile}+0x{modOff:X}");
            }
        }
        sb.AppendLine($"寄存器: RAX=0x{info.Rax:X} RCX=0x{info.Rcx:X} RDX=0x{info.Rdx:X} R8=0x{info.R8:X} R9=0x{info.R9:X}");
        var disasm = info.GetDisasmLines();
        if (disasm.Length > 0)
        {
            sb.AppendLine("反汇编:");
            foreach (var line in disasm.Take(8))
                sb.AppendLine("  " + line);
        }
        var stack = info.GetStackLines();
        if (stack.Length > 0)
        {
            sb.AppendLine("调用栈:");
            foreach (var line in stack.Take(8))
                sb.AppendLine("  " + line);
        }
        if (PointerChainTraceSession.TryGet(out _, out _, out _, out _))
        {
            sb.AppendLine("堆溯源：调用 analyze_breakpoint_hit；勿 locate/pointer_scan 原数据地址；整段结束再 stop_debug_session。");
        }
        else
        {
            sb.AppendLine("勿再对原数据地址调用 locate_stable_address；改值/锁定 → save_gold_mod_pack（static 会话 + code hook 跨重启）。");
            sb.AppendLine("倍率/拦截 → locate_code_aob → save_game_mod(mod_kind=hook_func, resolve_type=aob, enabled=false)。");
        }
        return sb.ToString().TrimEnd();
    }

    private async Task<string> LocateCodeAobAsync(JsonElement args, CancellationToken ct)
    {
        if (!GmeNative.GME_IsAttached()) return "未附加进程";

        ulong rip;
        if (TryParseAddress(args, "rip", out var ripArg))
            rip = ripArg;
        else if (BreakpointSessionCache.TryGetLastHit(out var hit))
            rip = hit.Rip;
        else
            return "须传 rip 或先 wait_breakpoint";

        var moduleHint = GetStr(args, "module_hint");
        var result = await CodeAobLocator.LocateFromRipAsync(rip, moduleHint, ct).ConfigureAwait(false);
        if (result.Ok && !string.IsNullOrWhiteSpace(result.Pattern))
            BreakpointSessionCache.StoreCodeAob(result.FunctionEntry, result.Pattern, result.Module);
        return CodeAobLocator.FormatForAi(result);
    }

    private string SaveGoldModPack(JsonElement args)
    {
        if (!TryParseAddress(args, "address", out var addr)) return "address 无效";
        if (!GmeNative.GME_IsAttached()) return "未附加进程";

        var valueType = GetStr(args, "value_type", "Float");
        var aobPattern = GetStr(args, "aob_pattern");
        if (string.IsNullOrWhiteSpace(aobPattern) &&
            BreakpointSessionCache.TryGetCodeAob(out var cachedPattern, out _, out _))
            aobPattern = cachedPattern;

        var includeHook = !args.TryGetProperty("include_hook", out var ih) ||
                          ih.ValueKind != JsonValueKind.False;
        var category = GetStr(args, "category", "资源");
        var mult = 5f;
        if (args.TryGetProperty("multiplier", out var m))
        {
            if (m.ValueKind == JsonValueKind.Number) mult = (float)m.GetDouble();
            else float.TryParse(m.GetString(), out mult);
        }
        if (mult <= 0) mult = 5f;

        var valueTarget = GetStr(args, "value_target", "999999999");
        var toggleVal = GetStr(args, "toggle_target_value", valueTarget);
        var userGoal = GetStr(args, "user_goal").Trim();

        var proc = _main.GetAttachedProcess();
        var processName = proc?.Name ?? "";
        if (string.IsNullOrWhiteSpace(processName)) return "未附加进程";

        var games = SavedGameStorage.LoadAll();
        var profile = SaveToModService.GetOrCreateProfile(
            games, processName, proc?.WindowTitle, proc?.Path, _main.ActiveModifierProfileId);

        var saved = new List<string>();
        var staticAddr = $"0x{addr:X}";

        var valueMod = new GameModEntry
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = ModNameHelper.NormalizeStoredName("金币-改值"),
            ResolveType = "static",
            ValueType = valueType,
            TargetValue = valueTarget,
            StaticAddress = staticAddr,
            Category = category,
            ModKind = "value",
            Enabled = false,
            ContinuousApply = false,
            UserGoal = userGoal
        };
        SaveToModService.PersistMod(_main, profile, valueMod, games);
        saved.Add(valueMod.Name);

        var lockMod = new GameModEntry
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = ModNameHelper.NormalizeStoredName("金币-锁定"),
            ResolveType = "static",
            ValueType = valueType,
            TargetValue = toggleVal,
            StaticAddress = staticAddr,
            Category = category,
            ModKind = "toggle",
            Enabled = false,
            ContinuousApply = true,
            UserGoal = userGoal
        };
        SaveToModService.PersistMod(_main, profile, lockMod, games);
        saved.Add(lockMod.Name);

        var hasCodeAob = !string.IsNullOrWhiteSpace(aobPattern);
        if (includeHook && hasCodeAob)
        {
            var hookFuncMod = new GameModEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = ModNameHelper.NormalizeStoredName("金币写入-Hook"),
                ResolveType = "aob",
                ValueType = valueType,
                TargetValue = valueTarget,
                AobPattern = aobPattern,
                Category = category,
                ModKind = "hook_func",
                Multiplier = mult,
                Enabled = false,
                ContinuousApply = false,
                UserGoal = userGoal
            };
            SaveToModService.PersistMod(_main, profile, hookFuncMod, games);
            saved.Add(hookFuncMod.Name);
        }

        _policy.RecordSaveStableSuccess();

        var sessionNote = "本次会话：static 改值+锁定（重启后需重扫地址或重新 attach）";
        var hookNote = includeHook && hasCodeAob
            ? "跨重启：hook_func + code AOB（拦截/倍率写入路径，非直接写堆地址）"
            : "⚠ 无 code AOB，未建跨重启 Hook；请先写断点 → locate_code_aob 后再 save 或传 aob_pattern";

        return $"已一键保存 {saved.Count} 项到「{profile.DisplayName}」: {string.Join("、", saved)}。\n" +
               $"{sessionNote}\n{hookNote}\n全部 enabled=false，请在修改器手动启用。";
    }

    private string HookRemove(JsonElement args)
    {
        if (!TryParseAddress(args, "address", out var addr)) return "地址无效";
        if (GmeNative.GME_HookRemove(addr)) return $"已移除 0x{addr:X} 的 Hook";
        return $"移除失败: {GmeNative.GetLastError()}";
    }

    private string SaveGameMod(JsonElement args)
    {
        var name = GetStr(args, "name");
        var resolveType = GetStr(args, "resolve_type", "static").ToLowerInvariant();
        var targetValue = GetStr(args, "target_value");
        if (string.IsNullOrWhiteSpace(name) || ModNameHelper.LooksLikeAddress(name))
            return "请提供功能名称（如：无限金钱），不要使用地址";

        var mod = new GameModEntry
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = ModNameHelper.NormalizeStoredName(name),
            ResolveType = resolveType,
            ValueType = GetStr(args, "value_type", "Int32"),
            TargetValue = targetValue,
            Enabled = false,
            StaticAddress = GetStr(args, "static_address"),
            Module = GetStr(args, "module"),
            BaseOffsetHex = GetStr(args, "base_offset_hex", "0"),
            AobPattern = GetStr(args, "aob_pattern"),
            Category = GetStr(args, "category"),
            ModKind = NormalizeModKind(GetStr(args, "mod_kind", "value")),
            UserGoal = GetStr(args, "user_goal").Trim(),
            HotkeyModifiers = args.TryGetProperty("hotkey_modifiers", out var hm) && hm.TryGetInt32(out var hmv) ? hmv : 0,
            HotkeyKey = args.TryGetProperty("hotkey_key", out var hk) && hk.TryGetInt32(out var hkv) ? hkv : 0
        };
        if (args.TryGetProperty("multiplier", out var multEl))
        {
            if (multEl.ValueKind == JsonValueKind.Number) mod.Multiplier = (float)multEl.GetDouble();
            else if (float.TryParse(multEl.GetString(), out var mf)) mod.Multiplier = mf;
        }
        if (mod.Multiplier <= 0) mod.Multiplier = 2f;
        if (args.TryGetProperty("aob_value_offset", out var avo) && avo.TryGetInt32(out var avoi))
            mod.AobValueOffset = avoi;
        if (args.TryGetProperty("continuous_apply", out var ca) &&
            (ca.ValueKind == JsonValueKind.True || ca.ValueKind == JsonValueKind.False))
            mod.ContinuousApply = ca.GetBoolean();
        else
            mod.ContinuousApply = GameModEntry.DefaultContinuousApply(mod.ModKind);

        if (args.TryGetProperty("offsets", out var offArr) && offArr.ValueKind == JsonValueKind.Array)
        {
            mod.Offsets = offArr.EnumerateArray()
                .Select(e => e.GetString() ?? "")
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();
        }

        var valueType = ProfileResolveHelper.ParseValueType(mod.ValueType);
        TryParseAddress(args, "address", out var resolveAddr);

        if (StableLocateResolutionHelper.WantsUseLastLocate(args))
        {
            if (resolveAddr == 0) return "use_last_locate=true 时须传 address";
            if (!StableLocateResolutionHelper.TryResolveFromArgs(args, resolveAddr, valueType, out var locate, out var cacheErr))
                return cacheErr ?? "无法复用 locate 缓存";
            StableLocateResolutionHelper.ApplyToMod(mod, locate!);
        }
        else if (args.TryGetProperty("resolve_type", out var rtProp) &&
                 rtProp.ValueKind == JsonValueKind.String &&
                 rtProp.GetString() is { } rts &&
                 (rts.Equals("pointer", StringComparison.OrdinalIgnoreCase) ||
                  rts.Equals("aob", StringComparison.OrdinalIgnoreCase)))
        {
            if (StableLocateResolutionHelper.TryResolveFromArgs(args, resolveAddr, valueType, out var locate, out var explicitErr))
                StableLocateResolutionHelper.ApplyToMod(mod, locate!);
            else if (explicitErr != null)
                return explicitErr;
        }

        resolveType = mod.ResolveType?.ToLowerInvariant() ?? "static";
        if (resolveType == "aob" && string.IsNullOrWhiteSpace(mod.AobPattern))
            return "save_game_mod(aob) 缺少 aob_pattern（或 use_last_locate=true）";
        if (resolveType == "pointer" &&
            (string.IsNullOrWhiteSpace(mod.BaseOffsetHex) || mod.Offsets.Count == 0))
            return "save_game_mod(pointer) 缺少 base_offset_hex 或 offsets";

        if (resolveType is "aob" or "pointer" && !mod.IsHookFuncMod)
        {
            var dataAddr = resolveAddr;
            if (dataAddr == 0 && TryParseAddress(args, "static_address", out var staticAddr))
                dataAddr = staticAddr;

            if (resolveType == "aob" && dataAddr != 0 && AddressKindHelper.IsHeapDataAddress(dataAddr))
            {
                return "【堆地址禁止跨重启 AOB】该地址在堆/私有内存，重启后 AOB 必未命中。" +
                       "请 save_address_to_mod(static) 做本次会话改值；跨重启须 pointer 或每次启动重扫。";
            }

            if (!ProfileResolveHelper.TryResolveAddress(mod, out var resolved, out var resolveErr))
                return $"保存前定位验证失败: {resolveErr}。请 use_last_locate=true + address 复用 locate 缓存。";

            if (string.IsNullOrWhiteSpace(mod.Module))
                mod.Module = "";
        }

        var proc = _main.GetAttachedProcess();
        var processName = ResolveProcessName(args);
        if (string.IsNullOrWhiteSpace(processName))
            processName = proc?.Name ?? "";
        if (string.IsNullOrWhiteSpace(processName))
            return "未附加进程且未指定 process_name";

        var games = SavedGameStorage.LoadAll();
        var profile = SaveToModService.GetOrCreateProfile(
            games, processName, proc?.WindowTitle, proc?.Path, _main.ActiveModifierProfileId);
        SaveToModService.PersistMod(_main, profile, mod, games);
        if (resolveType is "pointer" or "aob")
            _policy.RecordSaveStableSuccess();
        var kindHint = mod.IsHookFuncMod ? $"函数Hook×{mod.Multiplier}"
            : mod.IsHookMultiplyMod ? $"Hook×{mod.Multiplier}"
            : mod.IsToggleMod ? "开关型" : "数值型";
        var catHint = string.IsNullOrWhiteSpace(mod.Category) ? "" : $"，分组 {mod.Category}";
        var cacheHint = StableLocateResolutionHelper.WantsUseLastLocate(args) ? "，复用 locate 缓存" : "";
        return $"已保存「{mod.Name}」到游戏「{profile.DisplayName}」修改器（{resolveType}{cacheHint}，{kindHint}{catHint}，目标值 {targetValue}，默认未启用，请在修改器勾选）";
    }

    private static string NormalizeModKind(string kind) => kind.ToLowerInvariant() switch
    {
        "toggle" => "toggle",
        "hook_multiply" => "hook_multiply",
        "hook_func" => "hook_func",
        _ => "value"
    };

    public string BuildModifierContextPrefix()
    {
        var proc = _main.GetAttachedProcess();
        if (proc == null) return "";
        var profile = _main.ResolveModifierProfile(proc.Name);
        if (profile == null) return "";
        var sb = new StringBuilder();
        var experience = AiExperienceService.FormatForPrompt(profile);
        if (!string.IsNullOrWhiteSpace(experience))
        {
            sb.AppendLine(experience);
            sb.AppendLine();
        }
        if (profile.Mods == null || profile.Mods.Count == 0)
            return sb.Length > 0 ? sb.ToString().TrimEnd() : "";
        sb.AppendLine("## 当前游戏修改器");
        foreach (var m in profile.Mods.Take(30))
        {
            sb.Append($"- id={m.Id} | {ModNameHelper.GetDisplayLabel(m.Name)} | {m.Category} | ");
            sb.Append($"{m.ModKind} | enabled={m.Enabled} | continuous={m.ContinuousApply}");
            if (AiExperienceService.IsHookBlocked(profile, m))
                sb.Append(" | hook_blocked");
            if (m.IsHookMultiplyMod)
                sb.Append($" | ×{m.Multiplier}");
            if (m.IsHookFuncMod)
                sb.Append($" | func×{m.Multiplier}");
            if (m.HotkeyKey > 0)
                sb.Append($" | 热键={HotkeyFormatHelper.FormatHotkey(m.HotkeyModifiers, m.HotkeyKey)}");
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    private string RecordAiExperience(JsonElement args)
    {
        var category = GetStr(args, "category");
        var message = GetStr(args, "message");
        if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(message))
            return "请提供 category 与 message";

        var profile = FindProfile(args, out var error);
        if (profile == null) return error!;

        var blockHook = true;
        if (args.TryGetProperty("block_auto_hook", out var bh) &&
            (bh.ValueKind == JsonValueKind.True || bh.ValueKind == JsonValueKind.False))
            blockHook = bh.GetBoolean();

        AiExperienceService.Record(profile, new AiExperienceEntry
        {
            Category = category,
            ModId = GetStr(args, "mod_id"),
            Message = message,
            Avoid = GetStr(args, "avoid"),
            Prefer = GetStr(args, "prefer"),
            BlockAutoHook = blockHook
        });
        return $"已记录失败经验 [{category}]，下次加载「{profile.DisplayName}」时将自动注入 AI 上下文";
    }

    private string ListGameMods(JsonElement args)
    {
        var processName = ResolveProcessName(args);
        if (string.IsNullOrWhiteSpace(processName)) return "未指定进程且未附加";
        var profile = SavedGameStorage.FindByProcessOrDisplayName(processName, _main.ActiveModifierProfileId);
        if (profile == null)
        {
            var attached = _main.GetAttachedProcess()?.Name;
            var hint = string.IsNullOrWhiteSpace(attached)
                ? ""
                : $"（提示：请用 process_name={attached}，勿用窗口标题）";
            return $"未找到进程 {processName} 的修改器{hint}";
        }
        if (profile.Mods.Count == 0) return $"「{profile.DisplayName}」修改器为空（process_name={profile.ProcessName}）";
        var includeTech = args.TryGetProperty("include_technical", out var it) &&
                          it.ValueKind == JsonValueKind.True;
        var sb = new StringBuilder($"「{profile.DisplayName}」process_name={profile.ProcessName} 共 {profile.Mods.Count} 项:\n");
        foreach (var m in profile.Mods)
        {
            sb.Append($"id={m.Id} | {ModNameHelper.GetDisplayLabel(m.Name)} | 分组={m.Category} | ");
            sb.Append($"resolve={m.ResolveType} | {m.ModKind} | enabled={m.Enabled} | continuous={m.ContinuousApply} | 值={m.TargetValue}");
            sb.Append($" | loc={m.Summary}");
            if (!string.IsNullOrWhiteSpace(m.UserGoal))
                sb.Append($" | 意图={m.UserGoal}");
            if (GmeNative.GME_IsAttached())
            {
                if (ProfileResolveHelper.TryResolveAddress(m, out _, out _))
                    sb.Append(" | resolve_ok");
                else
                    sb.Append(" | resolve_fail");
            }
            if (m.HotkeyKey > 0)
                sb.Append($" | 热键={HotkeyFormatHelper.FormatHotkey(m.HotkeyModifiers, m.HotkeyKey)}");
            if (includeTech)
                sb.Append($" | tech={m.Summary}");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private string UpdateGameMod(JsonElement args)
    {
        var profile = FindProfile(args, out var error);
        if (profile == null) return error!;
        var mod = FindMod(profile, args, out error);
        if (mod == null) return error!;

        if (args.TryGetProperty("new_name", out var nn) && nn.ValueKind == JsonValueKind.String)
        {
            var newName = ModNameHelper.NormalizeStoredName(nn.GetString());
            if (string.IsNullOrWhiteSpace(newName) || ModNameHelper.LooksLikeAddress(newName))
                return "new_name 无效";
            mod.Name = newName;
        }
        if (args.TryGetProperty("category", out var cat) && cat.ValueKind == JsonValueKind.String)
            mod.Category = cat.GetString() ?? "";
        if (args.TryGetProperty("mod_kind", out _))
            mod.ModKind = NormalizeModKind(GetStr(args, "mod_kind"));
        if (args.TryGetProperty("target_value", out _))
            mod.TargetValue = GetStr(args, "target_value");
        if (args.TryGetProperty("enabled", out var en) && (en.ValueKind == JsonValueKind.True || en.ValueKind == JsonValueKind.False))
            mod.Enabled = en.GetBoolean();
        if (args.TryGetProperty("continuous_apply", out var ca) && (ca.ValueKind == JsonValueKind.True || ca.ValueKind == JsonValueKind.False))
            mod.ContinuousApply = ca.GetBoolean();
        if (args.TryGetProperty("hotkey_modifiers", out var hm) && hm.TryGetInt32(out var hmv))
            mod.HotkeyModifiers = hmv;
        if (args.TryGetProperty("hotkey_key", out var hk) && hk.TryGetInt32(out var hkv))
            mod.HotkeyKey = hkv;

        PersistProfile(profile);
        return $"已更新「{ModNameHelper.GetDisplayLabel(mod.Name)}」";
    }

    private string DeleteGameMod(JsonElement args)
    {
        var profile = FindProfile(args, out var error);
        if (profile == null) return error!;
        var mod = FindMod(profile, args, out error);
        if (mod == null) return error!;
        var label = ModNameHelper.GetDisplayLabel(mod.Name);
        profile.Mods.Remove(mod);
        PersistProfile(profile);
        return $"已删除「{label}」";
    }

    private async Task<string> SaveAddressToModAsync(JsonElement args, CancellationToken ct)
    {
        var name = GetStr(args, "name");
        if (string.IsNullOrWhiteSpace(name) || ModNameHelper.LooksLikeAddress(name))
            return "请提供功能名称（如：无限金钱）";

        ulong addr;
        if (TryParseAddress(args, "address", out addr)) { }
        else
        {
            var item = _main.GetSelectedAddressListItem();
            if (item == null) return "请提供 address 或在地址列表选中一行";
            addr = item.Address;
        }

        if (!GmeNative.GME_IsAttached()) return "未附加进程";

        var modKind = NormalizeModKind(GetStr(args, "mod_kind", "toggle"));
        var mod = new GameModEntry
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = ModNameHelper.NormalizeStoredName(name),
            ResolveType = "static",
            ValueType = GetStr(args, "value_type", "Int32"),
            TargetValue = GetStr(args, "target_value"),
            Category = GetStr(args, "category"),
            ModKind = modKind,
            Enabled = false,
            UserGoal = GetStr(args, "user_goal").Trim(),
            StaticAddress = $"0x{addr:X}",
            ContinuousApply = args.TryGetProperty("continuous_apply", out var ca) &&
                              (ca.ValueKind == JsonValueKind.True || ca.ValueKind == JsonValueKind.False)
                ? ca.GetBoolean()
                : GameModEntry.DefaultContinuousApply(modKind)
        };

        if (string.IsNullOrWhiteSpace(mod.TargetValue))
        {
            var type = ProfileResolveHelper.ParseValueType(mod.ValueType);
            var buf = new byte[GmeNative.GME_GetValueTypeSize(type)];
            if (GmeNative.GME_ReadMemory(addr, buf, (uint)buf.Length))
                mod.TargetValue = FormatBytes(buf, type);
        }

        var proc = _main.GetAttachedProcess();
        var processName = ResolveProcessName(args);
        if (string.IsNullOrWhiteSpace(processName)) processName = proc?.Name ?? "";
        if (string.IsNullOrWhiteSpace(processName))
            return "未附加进程且未指定 process_name";

        var games = SavedGameStorage.LoadAll();
        var profile = SaveToModService.GetOrCreateProfile(
            games, processName, proc?.WindowTitle, proc?.Path, _main.ActiveModifierProfileId);
        SaveToModService.PersistMod(_main, profile, mod, games);

        var isKnownDynamic = IsKnownDataAddress(addr);
        var warn = isKnownDynamic
            ? " ⚠ 此为会话 static mod（Found/地址列表地址），重启后失效；跨重启请 locate_stable_address + save_game_mod。"
            : " ⚠ 仅 static，重启后失效；跨重启请 locate_stable_address + save_game_mod。";
        return $"已保存「{mod.Name}」({mod.ResolveType}，{mod.ModKind}，continuous={mod.ContinuousApply}，loc={mod.Summary}){warn}";
    }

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

    private async Task<string> LocateStableAddressAsync(JsonElement args, CancellationToken ct)
    {
        if (!TryParseAddress(args, "address", out var addr)) return "address 无效";
        if (!GmeNative.GME_IsAttached()) return "未附加进程";

        var type = ProfileResolveHelper.ParseValueType(GetStr(args, "value_type", "Float"));
        var verifyHint = GetStr(args, "verify_hint");
        var forceRetry = args.TryGetProperty("force_retry", out var fr) &&
                         fr.ValueKind == JsonValueKind.True;
        if (forceRetry)
            StableLocateFailureCache.ClearFailure(addr, type);

        var maxLevel = args.TryGetProperty("pointer_max_level", out var pl) && pl.TryGetInt32(out var plv) && plv > 0
            ? (uint)Math.Min(plv, 8)
            : PointerScanService.LocateDefaultMaxLevel;
        var maxOffset = args.TryGetProperty("pointer_max_offset", out var po) && po.TryGetInt32(out var pov) && pov > 0
            ? (uint)pov
            : PointerScanService.LocateDefaultMaxOffset;

        var locateOptions = new StableLocateOptions
        {
            PointerMaxLevel = maxLevel,
            PointerMaxOffset = maxOffset
        };

        var result = await StableAddressLocator.LocateAsync(addr, type, verifyHint, locateOptions, ct)
            .ConfigureAwait(false);
        if (result.Recommended != "none")
        {
            StableLocateSessionCache.Store(addr, type, result);
            StableLocateFailureCache.ClearFailure(addr, type);
            _policy.RecordLocateStableSuccess();
        }
        else
            StableLocateFailureCache.RecordFailure(addr, type);
        return StableAddressLocator.FormatForAi(result);
    }

    private async Task<string> SaveStableModAsync(JsonElement args, CancellationToken ct)
    {
        var name = GetStr(args, "name");
        if (string.IsNullOrWhiteSpace(name) || ModNameHelper.LooksLikeAddress(name))
            return "请提供功能名称";

        if (!TryParseAddress(args, "address", out var addr)) return "address 无效";
        if (!GmeNative.GME_IsAttached()) return "未附加进程";

        var modKind = NormalizeModKind(GetStr(args, "mod_kind", "toggle"));
        var continuous = args.TryGetProperty("continuous_apply", out var ca) &&
                         (ca.ValueKind == JsonValueKind.True || ca.ValueKind == JsonValueKind.False)
            ? ca.GetBoolean()
            : GameModEntry.DefaultContinuousApply(modKind);

        var valueTypeStr = GetStr(args, "value_type", "Int32");
        var valueType = ProfileResolveHelper.ParseValueType(valueTypeStr);

        StableAddressLocateResult? prelocated = null;
        if (StableLocateResolutionHelper.TryResolveFromArgs(args, addr, valueType, out var resolved, out var resolveErr))
        {
            if (resolved == null || resolved.Recommended == "none")
                return resolveErr ?? "定位参数无效";
            prelocated = resolved;
        }
        else if (StableLocateResolutionHelper.WantsUseLastLocate(args))
            return resolveErr ?? "无 locate 缓存，请先 locate_stable_address";

        var (ok, mod, detail) = await StableModSaveHelper.TryBuildStableModAsync(
            addr,
            valueTypeStr,
            GetStr(args, "target_value"),
            name,
            modKind,
            continuous,
            GetStr(args, "category"),
            GetStr(args, "user_goal"),
            prelocated,
            ct).ConfigureAwait(false);

        if (!ok || mod == null) return detail;

        var proc = _main.GetAttachedProcess();
        var processName = ResolveProcessName(args);
        if (string.IsNullOrWhiteSpace(processName)) processName = proc?.Name ?? "";
        if (string.IsNullOrWhiteSpace(processName))
            return "未附加进程且未指定 process_name";

        var games = SavedGameStorage.LoadAll();
        var profile = SaveToModService.GetOrCreateProfile(
            games, processName, proc?.WindowTitle, proc?.Path, _main.ActiveModifierProfileId);
        SaveToModService.PersistMod(_main, profile, mod, games);
        _policy.RecordSaveStableSuccess();
        return $"已稳定保存「{mod.Name}」到「{profile.DisplayName}」：{detail}（默认未启用，请在修改器勾选）";
    }

    private string ResolveProcessName(JsonElement args)
    {
        var processName = GetStr(args, "process_name");
        if (!string.IsNullOrWhiteSpace(processName)) return processName;
        return _main.GetAttachedProcess()?.Name ?? "";
    }

    private SavedGameProfile? FindProfile(JsonElement args, out string? error)
    {
        error = null;
        var processName = ResolveProcessName(args);
        if (string.IsNullOrWhiteSpace(processName))
        {
            error = "未指定进程且未附加";
            return null;
        }
        var profile = SavedGameStorage.FindByProcessOrDisplayName(processName, _main.ActiveModifierProfileId);
        if (profile == null)
        {
            error = $"未找到进程 {processName} 的修改器（请用 exe 名如 {_main.GetAttachedProcess()?.Name ?? "Game.exe"}，勿用窗口标题）";
            return null;
        }
        return profile;
    }

    private static GameModEntry? FindMod(SavedGameProfile profile, JsonElement args, out string? error)
    {
        error = null;
        var modId = GetStr(args, "mod_id");
        if (!string.IsNullOrWhiteSpace(modId))
        {
            var byId = profile.Mods.FirstOrDefault(m => m.Id == modId);
            if (byId == null) { error = $"未找到 id={modId}"; return null; }
            return byId;
        }
        var name = GetStr(args, "name");
        if (!string.IsNullOrWhiteSpace(name))
        {
            var byName = profile.Mods.FirstOrDefault(m =>
                string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ModNameHelper.GetDisplayLabel(m.Name), name, StringComparison.OrdinalIgnoreCase));
            if (byName == null) { error = $"未找到「{name}」"; return null; }
            return byName;
        }
        error = "请提供 mod_id 或 name";
        return null;
    }

    private void PersistProfile(SavedGameProfile profile) =>
        SaveToModService.SaveProfile(profile, _main);

    private string ApplyGameMods(JsonElement args)
    {
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        var processName = GetStr(args, "process_name");
        if (string.IsNullOrWhiteSpace(processName))
            processName = _main.GetAttachedProcess()?.Name ?? "";
        var profile = SavedGameStorage.FindByProcessOrDisplayName(processName, _main.ActiveModifierProfileId);
        if (profile == null) return $"未找到进程 {processName} 的修改器配置";
        var result = SavedGameApplyService.ApplyEnabled(profile);
        _main.NotifyModFreeze(profile.Id);
        return $"应用完成: 成功 {result.SuccessCount}，失败 {result.FailCount}\n" +
               string.Join("\n", result.Messages.Take(10));
    }

    private string InferStructLayout(JsonElement args)
    {
        if (!args.TryGetProperty("addresses", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return "addresses 须为非空数组";
        var entries = new List<(ulong Addr, GmeValueType Type, string Name)>();
        foreach (var el in arr.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            if (!TryParseAddress(el, "address", out var addr)) continue;
            var type = ProfileResolveHelper.ParseValueType(GetStr(el, "type", "Int32"));
            var name = GetStr(el, "fieldName", GetStr(el, "name", $"field_{entries.Count}"));
            entries.Add((addr, type, name));
        }
        if (entries.Count == 0) return "无有效地址条目";
        var minAddr = entries.Min(e => e.Addr);
        var fields = entries
            .OrderBy(e => e.Addr)
            .Select(e => new StructFieldDef
            {
                Name = e.Name,
                Offset = $"0x{(long)(e.Addr - minAddr):X}",
                Type = e.Type.ToString()
            })
            .ToList();
        var sb = new StringBuilder($"基址建议: 0x{minAddr:X}\n");
        sb.AppendLine("| 字段 | 偏移 | 类型 |");
        foreach (var f in fields)
            sb.AppendLine($"| {f.Name} | {f.Offset} | {f.Type} |");

        var save = args.TryGetProperty("save", out var s) && s.ValueKind == JsonValueKind.True;
        if (save)
        {
            var proc = ResolveProcessNameWithError(args, out var err);
            if (proc == null) return err ?? "进程无效";
            var templateName = GetStr(args, "template_name", "inferred_struct");
            SaveStructTemplateInternal(proc, templateName, fields, "infer_struct_layout");
            sb.AppendLine($"已保存模板「{templateName}」到 structs.json");
        }
        return sb.ToString().TrimEnd();
    }

    private string SaveStructTemplate(JsonElement args)
    {
        var name = GetStr(args, "name");
        if (string.IsNullOrWhiteSpace(name)) return "name 不能为空";
        var proc = ResolveProcessNameWithError(args, out var err);
        if (proc == null) return err ?? "进程无效";
        if (!args.TryGetProperty("fields", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return "fields 须为数组";
        var fields = ParseStructFields(arr);
        if (fields.Count == 0) return "fields 为空";
        SaveStructTemplateInternal(proc, name, fields, GetStr(args, "notes"));
        return $"已保存结构体模板「{name}」（{fields.Count} 字段）";
    }

    private static void SaveStructTemplateInternal(string processName, string name, List<StructFieldDef> fields, string notes)
    {
        var list = GameDataStore.LoadStructTemplates(processName);
        var existing = list.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.Fields = fields;
            existing.Notes = notes;
        }
        else
        {
            list.Add(new StructTemplate { Name = name, Fields = fields, Notes = notes });
        }
        GameDataStore.SaveStructTemplates(processName, list);
    }

    private static List<StructFieldDef> ParseStructFields(JsonElement arr)
    {
        var fields = new List<StructFieldDef>();
        foreach (var el in arr.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            var name = GetStr(el, "name");
            if (string.IsNullOrWhiteSpace(name)) continue;
            fields.Add(new StructFieldDef
            {
                Name = name,
                Offset = GetStr(el, "offset", "0x0"),
                Type = GetStr(el, "type", "Int32")
            });
        }
        return fields;
    }

    private string ListStructTemplates(JsonElement args)
    {
        var proc = ResolveProcessNameWithError(args, out var err);
        if (proc == null) return err ?? "进程无效";
        var list = GameDataStore.LoadStructTemplates(proc);
        if (list.Count == 0) return "无结构体模板";
        var sb = new StringBuilder($"共 {list.Count} 个模板:\n");
        foreach (var t in list)
            sb.AppendLine($"- {t.Name} (id={t.Id}, {t.Fields.Count} 字段) {t.Notes}");
        return sb.ToString().TrimEnd();
    }

    private string ReadStructFields(JsonElement args)
    {
        if (!TryParseAddress(args, "base_address", out var baseAddr)) return "base_address 无效";
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        var proc = ResolveProcessNameWithError(args, out var err);
        if (proc == null) return err ?? "进程无效";
        var template = FindStructTemplate(proc, GetStr(args, "template_name"), out var findErr);
        if (template == null) return findErr ?? "模板未找到";
        var sb = new StringBuilder($"模板 {template.Name} @ 0x{baseAddr:X}:\n");
        foreach (var field in template.Fields)
        {
            if (!TryParseStructOffset(field.Offset, out var delta))
            {
                sb.AppendLine($"{field.Name}: 偏移无效");
                continue;
            }
            var addr = (ulong)((long)baseAddr + delta);
            var type = ProfileResolveHelper.ParseValueType(field.Type);
            var size = (int)GmeNative.GME_GetValueTypeSize(type);
            var buf = new byte[size];
            if (!GmeNative.GME_ReadMemory(addr, buf, (uint)size))
                sb.AppendLine($"{field.Name} ({field.Offset}): 读取失败");
            else
                sb.AppendLine($"{field.Name} ({field.Offset}) = {FormatBytes(buf, type)}");
        }
        return sb.ToString().TrimEnd();
    }

    private string WriteStructField(JsonElement args)
    {
        if (!TryParseAddress(args, "base_address", out var baseAddr)) return "base_address 无效";
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        var proc = ResolveProcessNameWithError(args, out var err);
        if (proc == null) return err ?? "进程无效";
        var fieldName = GetStr(args, "field_name");
        var value = GetStr(args, "value");
        var template = FindStructTemplate(proc, GetStr(args, "template_name"), out var findErr);
        if (template == null) return findErr ?? "模板未找到";
        var field = template.Fields.FirstOrDefault(f =>
            string.Equals(f.Name, fieldName, StringComparison.OrdinalIgnoreCase));
        if (field == null) return $"字段「{fieldName}」不存在";
        if (!TryParseStructOffset(field.Offset, out var delta)) return "字段偏移无效";
        var addr = (ulong)((long)baseAddr + delta);
        var type = ProfileResolveHelper.ParseValueType(field.Type);
        byte[] bytes;
        try { bytes = GmeNative.ValueToBytes(type, value); }
        catch { return "数值格式无效"; }
        if (GmeNative.GME_WriteMemory(addr, bytes, (uint)bytes.Length))
            return $"已写入 {field.Name} @ 0x{addr:X} = {value}";
        return $"写入失败: {GmeNative.GetLastError()}";
    }

    private string SaveCoord(JsonElement args)
    {
        var name = GetStr(args, "name");
        if (string.IsNullOrWhiteSpace(name)) return "name 不能为空";
        var proc = ResolveProcessNameWithError(args, out var err);
        if (proc == null) return err ?? "进程无效";
        var entry = new SavedCoordEntry
        {
            Name = name,
            TemplateId = GetStr(args, "template_name"),
            BaseAddress = NullIfEmpty(GetStr(args, "base_address")),
            XOffset = GetStr(args, "x_offset", "0x0"),
            YOffset = GetStr(args, "y_offset", "0x4"),
            ZOffset = GetStr(args, "z_offset", "0x8"),
            XAddress = NullIfEmpty(GetStr(args, "x_address")),
            YAddress = NullIfEmpty(GetStr(args, "y_address")),
            ZAddress = NullIfEmpty(GetStr(args, "z_address"))
        };
        var list = GameDataStore.LoadCoords(proc);
        list.RemoveAll(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, entry);
        GameDataStore.SaveCoords(proc, list);
        return $"已保存坐标「{name}」";
    }

    private string TeleportToCoord(JsonElement args)
    {
        if (!GmeNative.GME_IsAttached()) return "未附加进程";
        var x = GetDouble(args, "x");
        var y = GetDouble(args, "y");
        var z = GetDouble(args, "z");
        var proc = ResolveProcessNameWithError(args, out var err);
        if (proc == null) return err ?? "进程无效";

        ulong xAddr = 0, yAddr = 0, zAddr = 0;
        var coordName = GetStr(args, "coord_name");
        if (!string.IsNullOrWhiteSpace(coordName))
        {
            var coord = GameDataStore.LoadCoords(proc).FirstOrDefault(c =>
                string.Equals(c.Name, coordName, StringComparison.OrdinalIgnoreCase));
            if (coord == null) return $"未找到坐标「{coordName}」";
            if (!TryResolveCoordAddresses(proc, coord, out xAddr, out yAddr, out zAddr))
                return "无法解析坐标地址（需 base_address+偏移 或 x/y/z_address）";
        }
        else
        {
            if (!TryParseAddress(args, "x_address", out xAddr) ||
                !TryParseAddress(args, "y_address", out yAddr) ||
                !TryParseAddress(args, "z_address", out zAddr))
                return "请提供 coord_name 或 x/y/z_address";
        }

        var xf = BitConverter.GetBytes((float)x);
        var yf = BitConverter.GetBytes((float)y);
        var zf = BitConverter.GetBytes((float)z);
        if (!GmeNative.GME_WriteMemory(xAddr, xf, 4) ||
            !GmeNative.GME_WriteMemory(yAddr, yf, 4) ||
            !GmeNative.GME_WriteMemory(zAddr, zf, 4))
            return $"写入失败: {GmeNative.GetLastError()}";
        return $"已传送 ({x:G}, {y:G}, {z:G}) → X=0x{xAddr:X} Y=0x{yAddr:X} Z=0x{zAddr:X}";
    }

    private string SaveSpeedMod(JsonElement args)
    {
        var name = GetStr(args, "name");
        var userGoal = GetStr(args, "user_goal");
        var aob = GetStr(args, "aob_pattern");
        if (string.IsNullOrWhiteSpace(name)) return "name 不能为空";
        if (string.IsNullOrWhiteSpace(userGoal) || userGoal.Length < 4) return "user_goal 须 ≥4 字";
        if (string.IsNullOrWhiteSpace(aob)) return "aob_pattern 不能为空";
        var proc = ResolveProcessNameWithError(args, out var err);
        if (proc == null) return err ?? "进程无效";
        var mult = GetDouble(args, "multiplier");
        if (mult <= 0) mult = 2;

        var games = SavedGameStorage.LoadAll();
        var profile = SaveToModService.GetOrCreateProfile(
            games, proc, null, null, _main.ActiveModifierProfileId);
        var mod = new GameModEntry
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            UserGoal = userGoal,
            ResolveType = "aob",
            ModKind = "hook_func",
            ValueType = "Float",
            TargetValue = mult.ToString("G"),
            Multiplier = (float)mult,
            AobPattern = aob,
            Module = GetStr(args, "module"),
            Category = GetStr(args, "category", "系统"),
            Enabled = false,
            ContinuousApply = false
        };
        profile.Mods.Add(mod);
        SaveToModService.PersistMod(_main, profile, mod, games);
        GameDataStore.LinkModsProfile(proc, profile.Id);
        return $"已保存加速修改「{name}」（hook_func, enabled=false, timeScale×{mult:G}）。请在修改器页手动启用。";
    }

    private static bool TryResolveCoordAddresses(string processName, SavedCoordEntry coord, out ulong x, out ulong y, out ulong z)
    {
        x = y = z = 0;
        if (!string.IsNullOrWhiteSpace(coord.XAddress) &&
            AddressParser.TryParse(coord.XAddress, out x) &&
            !string.IsNullOrWhiteSpace(coord.YAddress) &&
            AddressParser.TryParse(coord.YAddress, out y) &&
            !string.IsNullOrWhiteSpace(coord.ZAddress) &&
            AddressParser.TryParse(coord.ZAddress, out z))
            return true;

        if (string.IsNullOrWhiteSpace(coord.BaseAddress) ||
            !AddressParser.TryParse(coord.BaseAddress, out var baseAddr))
            return false;
        if (!TryParseStructOffset(coord.XOffset, out var dx) ||
            !TryParseStructOffset(coord.YOffset, out var dy) ||
            !TryParseStructOffset(coord.ZOffset, out var dz))
            return false;
        x = (ulong)((long)baseAddr + dx);
        y = (ulong)((long)baseAddr + dy);
        z = (ulong)((long)baseAddr + dz);
        return true;
    }

    private static StructTemplate? FindStructTemplate(string processName, string nameOrId, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(nameOrId))
        {
            error = "template_name 不能为空";
            return null;
        }
        var list = GameDataStore.LoadStructTemplates(processName);
        var t = list.FirstOrDefault(x => x.Id == nameOrId) ??
                list.FirstOrDefault(x => string.Equals(x.Name, nameOrId, StringComparison.OrdinalIgnoreCase));
        if (t == null) error = $"未找到模板「{nameOrId}」";
        return t;
    }

    private static bool TryParseStructOffset(string text, out long delta)
    {
        delta = 0;
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return long.TryParse(text[2..], System.Globalization.NumberStyles.HexNumber, null, out delta);
        return long.TryParse(text, out delta);
    }

    private string? ResolveProcessNameWithError(JsonElement args, out string? error)
    {
        error = null;
        var processName = GetStr(args, "process_name");
        if (string.IsNullOrWhiteSpace(processName))
            processName = _main.GetAttachedProcess()?.Name ?? "";
        if (string.IsNullOrWhiteSpace(processName))
        {
            error = "未指定进程且未附加";
            return null;
        }
        return processName;
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static double GetDouble(JsonElement args, string key)
    {
        if (!args.TryGetProperty(key, out var el)) return 0;
        if (el.ValueKind == JsonValueKind.Number) return el.GetDouble();
        double.TryParse(el.GetString(), out var d);
        return d;
    }

    private static bool TryParseNumericCap(string desired, GmeValueType type, byte[] readBack, out string hint)
    {
        hint = "";
        try
        {
            if (type == GmeValueType.Int32 && int.TryParse(desired, out var want))
            {
                var got = BitConverter.ToInt32(readBack, 0);
                if (want > got && got > 0 && got % 10 == 9 && want > got * 2)
                {
                    hint = $"请求 {want} 但读回 {got}，疑似触顶";
                    return true;
                }
            }
            else if (type == GmeValueType.Float && float.TryParse(desired, out var wantF))
            {
                var gotF = BitConverter.ToSingle(readBack, 0);
                if (wantF > gotF * 1.5f && gotF > 0)
                {
                    hint = $"请求 {wantF:G} 但读回 {gotF:G}，疑似上限";
                    return true;
                }
            }
        }
        catch { /* ignore */ }
        return false;
    }

    private static bool TryParseAddress(JsonElement args, string key, out ulong addr)
    {
        addr = 0;
        var s = GetStr(args, key);
        return AiResponseParser.TryParseAddress(s, out addr);
    }

    private static string GetStr(JsonElement args, string key, string def = "")
    {
        if (!args.TryGetProperty(key, out var p)) return def;
        return p.ValueKind == JsonValueKind.String ? p.GetString() ?? def : p.ToString();
    }

    private static bool GetBool(JsonElement args, string key, bool def = false)
    {
        if (!args.TryGetProperty(key, out var p)) return def;
        if (p.ValueKind == JsonValueKind.True) return true;
        if (p.ValueKind == JsonValueKind.False) return false;
        if (p.ValueKind == JsonValueKind.String && bool.TryParse(p.GetString(), out var b)) return b;
        return def;
    }

    private static GmeValueType ParseScanValueType(string text) => text.ToLowerInvariant() switch
    {
        "byte" => GmeValueType.Byte,
        "int16" => GmeValueType.Int16,
        "int64" => GmeValueType.Int64,
        "float" => GmeValueType.Float,
        "double" => GmeValueType.Double,
        "all" => GmeValueType.All,
        _ => GmeValueType.Int32
    };

    private static string FormatBytes(byte[] buf, GmeValueType type) => type switch
    {
        GmeValueType.Byte => buf[0].ToString(),
        GmeValueType.Int16 => BitConverter.ToInt16(buf, 0).ToString(),
        GmeValueType.Int64 => BitConverter.ToInt64(buf, 0).ToString(),
        GmeValueType.Float => BitConverter.ToSingle(buf, 0).ToString("G9"),
        GmeValueType.Double => BitConverter.ToDouble(buf, 0).ToString("G17"),
        _ => BitConverter.ToInt32(buf, 0).ToString()
    };

    private static object Tool(string name, string desc, object parameters, string[]? required = null) => new
    {
        type = "function",
        function = new
        {
            name,
            description = desc,
            parameters = new
            {
                type = "object",
                properties = parameters,
                required = required ?? Array.Empty<string>()
            }
        }
    };

    private static object Prop(string type, string desc, object? def = null)
    {
        if (def == null) return new { type, description = desc };
        return new { type, description = desc, @default = def };
    }
}
