namespace GameMemTool.Help;

public static class HelpTexts
{
    public const string OpenProcess =
        "加载目标游戏或程序的进程。建议选择有窗口的应用程序。\n" +
        "客户端架构需与目标进程一致（64位游戏用64位客户端）。\n" +
        "若地址列表已有记录，加载新进程时会询问是否清空列表。\n" +
        "请勿与 Cheat Engine 同时扫描同一进程，否则会明显变慢。";

    public const string PauseProcess =
        "暂停目标游戏进程的所有线程，便于在固定状态下扫描内存。\n" +
        "暂停后按钮变为「继续」；若被反作弊或权限限制无法暂停会弹出提示。\n" +
        "目标进程退出时会自动断开连接。";

    public const string Detach =
        "（已移除手动分离按钮）目标进程退出或关闭程序时会自动断开。";

    public const string OpenMemoryView =
        "十六进制内存查看：双击 Found 或地址列表的「地址」列跳转；地址列表右键「查看内存」也可打开。\n" +
        "地址列表「数值」列双击可弹窗改值。";

    public const string OpenAiChat =
        "显示/隐藏右侧 AI 对话助手（主界面左:AI 宽度约 6:4），像风灵月影一样提问：为什么改不了、帮我查地址、保存到修改器等。\n" +
        "AI 可自动调用内存读写、扫描、指针/AOB 扫描工具。\n" +
        "右上角「重置对话」可清空历史上下文重新开始。\n" +
        "需先在「工具 → AI 设置」配置 API Key；工具轮次默认 32（4–32 可调）。";

    public const string GameModifier =
        "已存修改器：每款游戏独立修改页，按分组显示已保存的修改项。\n" +
        "每行：功能名 | 热键 | 滑动开关 | 数值（开关型留空）。新建项默认热键为小键盘1起顺序分配。\n" +
        "滑动开关或改值后即时写入；开关型默认持续生效。双击行或右键可编辑分组/类型。\n" +
        "启动器可多选后「导出」为 JSON；「导入」可加载配置（可跨电脑迁移，加载同名进程后可用）。";

    public const string SaveToMod =
        "将地址列表选中行保存到当前游戏的修改器。\n" +
        "填写功能说明即可；类型与持续生效会自动推断。高级选项可 pointer 扫描以重启后仍有效。";

    public const string HotkeySettings =
        "配置全局热键：新扫描、AI 助手、已存修改器等。";

    public const string ScanValue =
        "输入扫描目标：数值、字符串文本，或 AOB 特征码（类型选 AOB 时，如 48 8B ?? 90）。\n" +
        "精确扫描和加密扫描必须填写；未知初始数值（模糊扫描）可留空。\n" +
        "Float/Double 输入整数（如 123）时自动按整数部分搜索；需精确小数请输入 123.45。\n" +
        "勿与 CE 同时扫描同一进程。";

    public const string ValueType =
        "内存数值类型。\n" +
        "全部：同时按 Byte~Double 六种数值搜索，结果多且慢，不推荐首扫；整数请优先 4 字节或 Float。\n" +
        "字符串 UTF-8/UTF-16：精确搜索文本（仅精确扫描）。\n" +
        "AOB / 字节数组：特征码如 48 8B ?? 90（?? 为通配）。\n" +
        "Float/Double 仅输入整数时匹配整数部分（123 可找到 123.456）。";

    public const string ScanType =
        "扫描类型（等同 CE，会根据是否已有结果自动切换）。\n" +
        "首次/新扫描：精确数值、未知初始数值、加密扫描。\n" +
        "模糊扫描下一扫：全部、变化、不变、增大、减小等过滤项。\n" +
        "精确/加密下一扫：保持对应类型，在数值框输入新值后点「下一扫」。";

    public const string FuzzyFilter =
        "（已合并到「扫描」下拉框）模糊扫描完成后的下一扫过滤条件。";

    public const string NewScan =
        "新扫描（New Scan，等同 CE）。\n" +
        "清空当前结果并重新扫描；若已有结果，可用「撤销扫描」恢复。";

    public const string NextScan =
        "下一扫（Next Scan）。\n" +
        "精确扫描：在扫描框输入新数值，扫描类型保持「精确数值」。\n" +
        "模糊扫描：在游戏中改变数值，在「扫描」下拉框选过滤条件（变化/不变等）。";

    public const string UndoScan =
        "撤销扫描（Undo Scan，等同 CE）。\n" +
        "恢复到上一次扫描前的 Found 列表。";

    public const string EncScan =
        "加密扫描：自动尝试 ×2、×4、±偏移、异或等变换后在内存中搜索。";

    public const string CancelScan =
        "取消正在进行的内存扫描。";

    public const string FoundList =
        "扫描找到的地址列表（Found）。\n" +
        "列：地址（双击打开内存查看）、数值（可改并写回）、类型。\n" +
        "可拖动选中行到底部地址列表，或右键「添加到地址列表」；数值约每秒自动刷新。";

    public const string AddToAddressList =
        "将 Found 列表中选中的地址添加到底部「地址列表」。\n" +
        "顶栏按钮「加入列表」、拖动行、或右键菜单均可添加。";

    public const string AddressList =
        "我的记录（等同 CE 地址列表，位于主窗口底部）。\n" +
        "列顺序：锁定、地址、类型、数值、描述。\n" +
        "首列「锁定」：点击出现 ✓，持续将数值写回内存（等同 CE 冻结）；再点取消。\n" +
        "未锁定时数值约每秒自动刷新；点「全选」选中全部行，右键「应用到内存」写入游戏内存。\n" +
        "双击「地址」列打开内存查看；右键行可修改/复制/问 AI/保存到修改器等。";

    public const string AutoRefreshValues =
        "附加进程后，Found 与地址列表的「数值」列约每 0.8 秒自动从游戏内存重读。\n" +
        "扫描进行中会暂停刷新；Found 结果很多时仅刷新可见行与选中行。";

    public const string WriteListValue =
        "将地址列表选中行的「数值」列写入对应内存地址。";

    public const string SelectAllAddressList =
        "选中地址列表中的全部行。写入内存请用右键「应用到内存」。";

    public const string RemoveFromAddressList =
        "从地址列表中删除选中的记录。";

    public const string ClearAddressList =
        "清空全部地址列表记录。";

    public const string ImportAddress =
        "填写十六进制地址与数据类型，导入到底部地址列表。\n" +
        "已附加进程时会自动读取当前内存值。";

    public const string SendAddressToAi =
        "将地址列表选中行发送到 AI 助手，自动注入模块/保护/Hex 等地址上下文。";

    public const string MemAddr =
        "要查看的内存地址（十六进制，如 0x12345678）。";

    public const string MemView =
        "十六进制内存查看器。双击 Found 或地址列表中的地址可自动跳转。";

    public const string WriteValue =
        "将扫描框中的数值写入 Found 列表当前选中的地址。";

    public const string GlobalHelp =
        "AI游戏内存修改工具\n\n" +
        "【基本流程】\n" +
        "1. 加载进程 → 2. 新扫描 → 3. 改数值下一扫 → 4. 添加选中到地址列表\n\n" +
        "【AI 助手】\n" +
        "• 工具 → AI 设置：配置 DeepSeek API Key\n" +
        "• AI助手：对话式内存修改助手，可自动读写/扫描/保存修改\n\n" +
        "【已存修改器】\n" +
        "• 顶栏「已存修改器」或工具菜单：分组显示、热键/滑动开关/数值列\n" +
        "• 地址列表右键「保存到修改器」添加修改项\n\n" +
        "点击菜单栏「帮助」右侧 ? 开启帮助模式，悬停控件查看详细说明。";

    public static IReadOnlyList<(string Title, string Text)> AllItems { get; } =
    [
        ("加载进程", OpenProcess),
        ("暂停进程", PauseProcess),
        ("AI 助手", OpenAiChat),
        ("已存修改器", GameModifier),
        ("扫描数值", ScanValue),
        ("数值类型", ValueType),
        ("扫描类型", ScanType),
        ("新扫描", NewScan),
        ("下一扫", NextScan),
        ("撤销扫描", UndoScan),
        ("加密扫描", EncScan),
        ("取消扫描", CancelScan),
        ("Found 列表", FoundList),
        ("添加选中", AddToAddressList),
        ("地址列表", AddressList),
        ("自动刷新数值", AutoRefreshValues),
        ("导入地址", ImportAddress),
        ("问 AI", SendAddressToAi),
        ("保存到修改器", SaveToMod),
        ("全选地址", SelectAllAddressList),
        ("内存地址", MemAddr),
        ("内存查看", OpenMemoryView),
        ("写入选中值", WriteValue),
    ];
}
