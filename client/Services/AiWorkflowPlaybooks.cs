namespace GameMemTool.Services;

public sealed record WorkflowPlaybook(
    string Id,
    string Strategy,
    string SafeToolChain,
    string Avoid,
    string Fallback);

public static class AiWorkflowPlaybooks
{
    public static readonly IReadOnlyDictionary<string, WorkflowPlaybook> All =
        new Dictionary<string, WorkflowPlaybook>(StringComparer.OrdinalIgnoreCase)
        {
            ["infinite_hp"] = new("infinite_hp",
                "Toggle + continuous 对抗回滚",
                "list_game_mods → scan_memory(Exact) → 受伤 NextFuzzy「减小」→ list_found → write_memory 验证 → save_stable_mod 或 save_game_mod(pointer, enabled=false)",
                "Hook；对 HP 地址 hook_multiply；inject_hook",
                "pointer_scan / aob_scan 后 save toggle"),
            ["infinite_stamina"] = new("infinite_stamina",
                "消耗后过滤 + toggle 持续写",
                "scan Exact → 消耗体力 NextFuzzy「减小」→ write_memory 验证 → save toggle enabled=false",
                "盲目 Int64 邻域扫描；Hook",
                "continuous_apply=true"),
            ["attributes"] = new("attributes",
                "Value 或 pointer/aob",
                "换装备 NextExact → write_memory 验证 → pointer_scan 可选 → save value/toggle enabled=false",
                "未验证就 save；Hook",
                "aob_scan 后 save"),
            ["infinite_gold"] = new("infinite_gold",
                "Toggle/value 锁定余额；堆地址走 CE 式指针链溯源",
                "scan Exact → write_memory 验证 → init_heap_trace → trace_access_chain_step → wait_breakpoint → analyze_breakpoint_hit（≤7层）→ verify_pointer_chain_restart×2 → export_pointer_chain_archive → save_game_mod(pointer)；UI 不变则 start_display_trace → verify_candidate；方案二 pointer_scan_dual_snapshot；locate 仍可作为模块内快捷路径",
                "save_address_to_mod 当唯一跨重启方案；hook_multiply 余额；数值型 AOB；inject_hook；断点后 re-locate/pointer_scan 数据地址；堆地址 skip init 直接 locate",
                "trace 失败 → pointer_scan_dual_snapshot 或 断点链 locate_code_aob → save_gold_mod_pack"),
            ["income_multiplier"] = new("income_multiplier",
                "hook_func + AOB（非余额地址）",
                "list_game_mods → 写断点 → wait_breakpoint → locate_code_aob → save hook_func enabled=false；或 aob_scan(GameAssembly)",
                "inject_hook；hook_set_*；对余额 hook_multiply；断点后对数据地址 re-locate",
                "无 AOB 时先断点→locate_code_aob，勿建 hook_multiply"),
            ["infinite_items"] = new("infinite_items",
                "Value/toggle 锁数量",
                "scan Exact → 使用/消耗「减小」→ save toggle/value enabled=false",
                "Hook",
                "continuous_apply=true"),
            ["infinite_materials"] = new("infinite_materials",
                "Value/toggle 锁材料数",
                "scan Exact → 消耗/获得过滤 → pointer/aob → save enabled=false",
                "Hook",
                "toggle continuous"),
            ["no_cooldown"] = new("no_cooldown",
                "Toggle 写 0 或极小 CD + continuous",
                "模糊/精确扫 CD → 施放后「变化」→ write_memory 验证 → save toggle enabled=false",
                "Hook CD 函数（除非 value 无效）",
                "continuous_apply=true"),
            ["skill_points"] = new("skill_points",
                "Value 写入点数",
                "NextExact 分配后过滤 → save value enabled=false",
                "连续 write 不 save",
                "—"),
            ["exp_rate"] = new("exp_rate",
                "同多倍收入：hook_func + AOB",
                "断点 → wait_breakpoint → locate_code_aob → save hook_func enabled=false",
                "对当前经验值地址 hook_multiply；断点后 re-locate 数据地址",
                "满级用 value 一次写入"),
            ["full_rage"] = new("full_rage",
                "Toggle continuous 满值",
                "scan Exact → 消耗/获得过滤 → save toggle enabled=false",
                "Hook",
                "continuous_apply=true"),
            ["game_speed"] = new("game_speed",
                "Hook 高风险，仅 save 不即时注入",
                "aob_scan timeScale 模式 → save hook_func enabled=false，明确告知用户手动试",
                "AI 即时 inject；对随机地址 hook",
                "无法定位时如实说明"),
            ["move_speed"] = new("move_speed",
                "优先 value/toggle",
                "面板有值精确扫 Float → write_memory 验证 → save value enabled=false",
                "首选 Hook",
                "pointer/aob"),
            ["time_lock"] = new("time_lock",
                "Toggle continuous 锁时间/倒计时",
                "精确首扫 → 流逝后「增大」过滤 → save toggle enabled=false",
                "Hook",
                "continuous_apply=true"),
            ["unlock"] = new("unlock",
                "Byte 0/1 逐项验证",
                "模糊变化 → read → write_memory(1) 须用户确认 → save toggle enabled=false",
                "一次 write 多个未验证地址",
                "逐项 save"),
            ["achievement"] = new("achievement",
                "Byte/bit 成就标志",
                "模糊或 0/1 精确 → 解锁前后「变化」→ write_memory 确认后 save enabled=false",
                "批量未验证 save",
                "—"),
            ["full_map"] = new("full_map",
                "多标志位慢路径",
                "探索前后「变化」→ 逐项 read/write 确认 → 分别 save enabled=false",
                "批量 hook；未验证批量 save",
                "告知用户需逐项验证"),
        };

    public static string BuildPrompt(string playbookId, string title, string userHint = "")
    {
        if (!All.TryGetValue(playbookId, out var pb))
            return $"【安全向导：{title}】\n{userHint}\n禁止编造地址。";

        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"【安全向导：{title} | playbook={pb.Id}】");
        sb.AppendLine($"策略：{pb.Strategy}");
        sb.AppendLine($"推荐链：{pb.SafeToolChain}");
        sb.AppendLine($"避免：{pb.Avoid}");
        if (!string.IsNullOrWhiteSpace(pb.Fallback))
            sb.AppendLine($"回退：{pb.Fallback}");
        sb.AppendLine("全局：save 一律 enabled=false；save_* 须 user_goal；禁止 inject_hook/hook_set_*；write_memory 须用户确认；动态地址用 locate_stable_address→save_stable_mod；禁止数值 AOB。");
        if (!string.IsNullOrWhiteSpace(userHint))
            sb.AppendLine(userHint);
        sb.Append("每步调用工具前用中文说明目标；禁止编造地址。");
        return sb.ToString();
    }
}
