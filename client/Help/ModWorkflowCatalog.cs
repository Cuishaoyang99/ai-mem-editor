using GameMemTool.Help;
using GameMemTool.Models;
using GameMemTool.Services;

public sealed class ModWorkflowItem
{
    public string Category { get; init; } = "";
    public string Title { get; init; } = "";
    public string Intro { get; init; } = "";
    public string Summary { get; init; } = "";
    public string[] UserSteps { get; init; } = [];
    public string[] AiSteps { get; init; } = [];
    public string Prompt { get; init; } = "";
}

public static class ModWorkflowCatalog
{
    public static IReadOnlyList<ModWorkflowItem> All { get; } =
    [
        Item("一、基础生存与属性", "无限生命 / 无敌模式",
            "让角色不会死亡，或生命值不再减少。",
            ["看游戏里当前生命值（HP）是多少", "按 AI 提示去受伤一次（被打、掉血）", "把屏幕上看到的数字告诉 AI"],
            ["扫描当前生命值", "你受伤后再扫描，筛掉没变的地址", "找到正确地址后锁定或持续写入，并保存到修改器"],
            AiWorkflowPlaybooks.BuildPrompt("infinite_hp", "无限生命/无敌",
                "1) 询问当前 HP 数值与类型（Float 或 Int32）。\n2) scan_memory(Exact) 首扫 → 受伤后 NextFuzzy「减小」。\n3) list_found 分析后 write_memory 验证，save toggle continuous enabled=false。")),

        Item("一、基础生存与属性", "无限体力 / 灵力 / 耐力",
            "冲刺、施法时体力/蓝量/耐力不再消耗。",
            ["看当前体力或蓝条数值", "在游戏里冲刺或放技能消耗一次", "按 AI 提示重复操作"],
            ["精确扫描当前体力值", "你消耗后再扫描，只保留变少的地址", "验证后持续锁定并保存"],
            AiWorkflowPlaybooks.BuildPrompt("infinite_stamina", "无限体力/灵力/耐力",
                "1) 确认体力条数值类型。\n2) 首扫精确 → 消耗后「减小」下一扫。\n3) save toggle continuous enabled=false。")),

        Item("一、基础生存与属性", "属性修改（攻击/防御/暴击等）",
            "直接提高或修改角色面板上的攻击、防御、暴击等数值。",
            ["打开角色面板，记下攻击/防御等当前数字", "换装备或升级让数字变化一次", "把变化前后的数值告诉 AI"],
            ["按你给的数字精确扫描", "数字变化后再扫一次缩小范围", "确认地址后保存到修改器，重启游戏仍可用"],
            AiWorkflowPlaybooks.BuildPrompt("attributes", "角色属性修改",
                "1) 读取面板攻击/防御等（Int32/Float）。\n2) 换装备 NextExact 缩小。\n3) pointer/aob 后 save value enabled=false。")),

        Item("二、资源与经济", "无限金钱 / 金币 / 灵魂",
            "让金币、金钱或灵魂用不完，或随意改成想要的数量。",
            ["看游戏里当前金币是多少", "买或卖一件东西，让金币数量变化", "按 AI 提示操作即可"],
            ["扫描当前金币数量", "你消费后再扫描，找到正确地址", "locate_stable_address 一次", "save_game_mod 保存锁定+改值（第二项 use_last_locate）"],
            AiWorkflowPlaybooks.BuildPrompt("infinite_gold", "无限金钱/金币",
                "1) 确认金币 Float/Int，scan Exact。\n2) 消费/获得后 NextExact 缩小。\n3) locate 一次 → save_game_mod(toggle,continuous=true) + save_game_mod(value,use_last_locate)；禁止 save_address_to_mod 当稳定方案。")),

        Item("二、资源与经济", "无限物品 / 道具",
            "药水、弹药等消耗品使用后数量不减少。",
            ["看道具栏里某物品的数量", "使用或消耗一个", "告诉 AI 使用前后的数量"],
            ["精确扫描当前数量", "减少后再扫描过滤", "锁定数量并保存"],
            AiWorkflowPlaybooks.BuildPrompt("infinite_items", "无限物品/道具",
                "1) 道具数量 Int32 精确首扫。\n2) 使用一个 →「减小」下一扫。\n3) save toggle/value enabled=false。")),

        Item("二、资源与经济", "无限素材 / 资源",
            "建造、升级、合成用的材料数量充足。",
            ["看材料当前数量", "消耗或获得一些材料", "配合 AI 多扫几轮"],
            ["精确扫描材料数量", "数量变化后继续过滤", "保存稳定方案到修改器"],
            AiWorkflowPlaybooks.BuildPrompt("infinite_materials", "无限素材/资源",
                "1) 材料 Int32/Float 精确首扫。\n2) 消耗/获得后过滤。\n3) pointer/aob 后 save enabled=false。")),

        Item("三、技能与成长", "技能无冷却",
            "技能放完后立刻能再次使用，没有等待时间。",
            ["选一个有冷却的技能", "放一次技能，等冷却条变化", "按 AI 提示再施放或等待"],
            ["扫描冷却相关数值或标志", "施放前后对比筛选", "锁定为无冷却并保存"],
            AiWorkflowPlaybooks.BuildPrompt("no_cooldown", "技能无冷却",
                "1) CD 可能 Float 或 byte；施放后「变化」过滤。\n2) 写 0 验证，save toggle continuous enabled=false。")),

        Item("三、技能与成长", "无限技能点 / 属性点",
            "未分配的技能点或属性点随意加，或锁定为很大数值。",
            ["看当前剩余技能点/属性点", "分配一点让数字变化", "告诉 AI 新数字"],
            ["精确扫描当前点数", "分配后再扫缩小范围", "写入目标值并保存"],
            AiWorkflowPlaybooks.BuildPrompt("skill_points", "无限技能点/属性点",
                "1) Int32 精确首扫未分配点数。\n2) 分配一点 NextExact。\n3) save value enabled=false。")),

        Item("三、技能与成长", "经验倍率 / 一键满级",
            "快速升级，或直接满级。",
            ["看当前经验值", "打怪或做任务让经验变化", "说明想要倍率还是直接满级"],
            ["倍率：找加经验函数 save hook_func", "满级：write_memory 大值", "全部 enabled=false"],
            AiWorkflowPlaybooks.BuildPrompt("exp_rate", "经验倍率/满级",
                "1) 倍率：aob/断点找加经验函数 → save hook_func enabled=false，禁止对经验值 hook_multiply。\n2) 满级：write_memory 大值（须确认）→ save value enabled=false。")),

        Item("三、技能与成长", "满奥义 / 怒气槽",
            "必杀、奥义、怒气条始终保持满值。",
            ["看当前能量条数值", "释放或积累一次能量", "按 AI 提示操作"],
            ["扫描能量值", "变化后过滤", "持续锁定满值并保存"],
            AiWorkflowPlaybooks.BuildPrompt("full_rage", "满奥义/怒气槽",
                "1) Float 精确首扫能量。\n2) 消耗/获得后过滤。\n3) toggle 满值 save enabled=false。")),

        Item("四、游戏节奏与体验", "游戏速度调节",
            "加快或减慢游戏整体速度（快进、慢动作）。",
            ["说明希望变快还是变慢", "若游戏内有速度设置可先试", "配合 AI 尝试扫描或特征码"],
            ["仅 save hook_func disabled", "告知用户手动在修改器启用", "禁止 AI 即时 Hook"],
            AiWorkflowPlaybooks.BuildPrompt("game_speed", "游戏速度调节",
                "1) timeScale 常需 Hook；aob_scan 或断点。\n2) 仅 save hook_func enabled=false，勿 inject_hook。")),

        Item("四、游戏节奏与体验", "移动速度修改",
            "角色跑得更快（移速提升）。",
            ["看面板是否有移速数值", "静止与移动时配合 AI 对比", "验证变快是否生效"],
            ["扫描移速数值或移动时变化的地址", "写入更大值测试", "保存到修改器"],
            AiWorkflowPlaybooks.BuildPrompt("move_speed", "移动速度",
                "1) 面板移速 Float/Int 精确扫。\n2) write_memory 验证变快。\n3) save value enabled=false。")),

        Item("四、游戏节奏与体验", "时间锁定（昼夜/倒计时）",
            "冻结游戏内时间，或锁定倒计时不再减少。",
            ["看当前游戏时间或倒计时", "等待一会儿让时间变化", "告诉 AI 是否希望时间停住"],
            ["扫描时间/倒计时数值", "时间流逝后再过滤", "持续锁定并保存"],
            AiWorkflowPlaybooks.BuildPrompt("time_lock", "时间锁定",
                "1) 精确首扫时间值。\n2) 流逝后「增大」过滤。\n3) toggle continuous save enabled=false。")),

        Item("五、解锁与探索", "一键解锁（关卡/装备/皮肤）",
            "解锁隐藏关卡、装备、皮肤等未开放内容。",
            ["确认某内容当前未解锁", "正常解锁一次（若可以）", "或对比解锁前后状态"],
            ["扫描解锁标志（多为 0/1）", "解锁前后对比筛选", "写入已解锁并保存"],
            AiWorkflowPlaybooks.BuildPrompt("unlock", "一键解锁",
                "1) byte 0/1 模糊或精确。\n2) 解锁前后「变化」过滤。\n3) write_memory(1) 确认后 save toggle enabled=false。")),

        Item("五、解锁与探索", "成就解锁",
            "直接解锁游戏成就。",
            ["选一项未完成的成就", "若方便，完成一次或对比状态", "告诉 AI 是哪项成就"],
            ["扫描成就完成标志", "状态变化后过滤", "验证并保存"],
            AiWorkflowPlaybooks.BuildPrompt("achievement", "成就解锁",
                "1) byte/bit 标志。\n2) 解锁前后对比。\n3) save enabled=false。")),

        Item("五、解锁与探索", "全开地图 / 传送点",
            "地图迷雾全开，或所有传送点可用。",
            ["记录当前未探索区域或传送点", "探索一小块或激活一个传送点", "可能需要多次验证"],
            ["扫描地图/传送点标志", "探索前后对比", "逐项确认后保存"],
            AiWorkflowPlaybooks.BuildPrompt("full_map", "全开地图/传送点",
                "1) 多 byte 标志需逐项验证。\n2) 探索前后「变化」。\n3) 分别 save enabled=false。")),
    ];

    private static ModWorkflowItem Item(
        string category, string title, string intro,
        string[] userSteps, string[] aiSteps, string prompt) => new()
    {
        Category = category,
        Title = title,
        Intro = intro,
        Summary = intro,
        UserSteps = userSteps,
        AiSteps = aiSteps,
        Prompt = prompt
    };
}
