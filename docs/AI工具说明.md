# AI 工具说明

本文档介绍 AI 助手可调用的全部内存/修改器工具，以及 Agent 在不同任务下的推荐思路与工具链。

> 工具定义见源码 [`client/Services/AiMemoryTools.cs`](../client/Services/AiMemoryTools.cs)；系统 Prompt 见 [`client/Ai/AiPrompts.cs`](../client/Ai/AiPrompts.cs)。

---

## 工具分组速查

| 分组 | 工具 |
|------|------|
| 读写诊断 | read_memory, batch_read_memory, write_memory, query_address_info, diagnose_write_failure |
| 扫描列表 | scan_memory, list_found, list_address_list |
| 稳定定位 | pointer_scan, aob_scan |
| Hook | inject_hook_dll, hook_set_multiply, hook_set_intercept, hook_remove |
| 调试断点 | start_debug_session, stop_debug_session, set_hw_breakpoint, wait_breakpoint, continue_debug |
| 堆指针链溯源 | init_heap_trace, start_display_trace, trace_access_chain_step, analyze_breakpoint_hit, verify_candidate, verify_pointer_chain_restart, pointer_scan_dual_snapshot, export_pointer_chain_archive |
| 游戏修改器 | save_game_mod, save_address_to_mod, save_gold_mod_pack, apply_game_mods, list_game_mods, update_game_mod, delete_game_mod |

| 修改向导 | AI 侧栏 chip | 16 类风灵月影式修改（生命/金钱/技能/速度/解锁等）结构化 Prompt |

---

## 修改向导（UI）

AI 侧栏 **「修改向导」** chip 打开 [`ModWorkflowPickerWindow`](../client/Windows/ModWorkflowPickerWindow.xaml)，按 5 大类选择常见修改目标后，向 Agent 发送 [`ModWorkflowCatalog`](../client/Help/ModWorkflowCatalog.cs) 中的结构化 Prompt。

| 大类 | 示例项 | 推荐工具链 |
|------|--------|------------|
| 生存属性 | 无限生命、无限体力、属性修改 | scan → list_found → write_memory(确认) → save toggle enabled=false |
| 资源经济 | 无限金钱、无限物品、无限素材 | scan → save toggle；多倍收入用 hook_func+AOB |
| 技能成长 | 无冷却、技能点、经验倍率、满怒气 | toggle/value；经验倍率 hook_func 非 hook_multiply |
| 节奏体验 | 游戏速度、移速、时间锁定 | 速度仅 save hook_func；移速 value/toggle |
| 解锁探索 | 解锁、成就、全开地图 | 模糊 scan → write_memory(确认) → save enabled=false |

未附加进程时仍可打开向导；发送前会提示建议先加载进程。

---

## 一、读写诊断

### read_memory

| 项 | 说明 |
|----|------|
| 用途 | 读取单个地址的当前内存值 |
| 主要参数 | `address`（十六进制）、`value_type`（Byte/Int16/Int32/Int64/Float/Double） |
| 何时使用 | 验证 Found 候选、确认用户提供的地址、改值前后对比 |
| 典型输出 | `0x… = 12345 (Float)` |
| 常见后继 | write_memory、query_address_info、save_game_mod |

### batch_read_memory

| 项 | 说明 |
|----|------|
| 用途 | 一次读取基址 + 多个偏移处的值，减少往返 |
| 主要参数 | `address`、`value_type`、`offsets`（如 `["0x0","0x8","-0x10"]`） |
| 何时使用 | 结构体/指针链附近探路、排除相邻字段 |
| 典型输出 | 多行 `+0x8 = …` |
| 常见后继 | pointer_scan、save_game_mod(pointer) |

### write_memory

| 项 | 说明 |
|----|------|
| 用途 | 直接向地址写入数值（即时生效） |
| 主要参数 | `address`、`value_type`、`value` |
| 何时使用 | 地址已确认、需临时验证改值是否生效 |
| 典型输出 | 成功/失败及错误原因 |
| 常见后继 | diagnose_write_failure、save_game_mod |

### query_address_info

| 项 | 说明 |
|----|------|
| 用途 | 查模块归属、内存保护属性、周边 Hex |
| 主要参数 | `address` |
| 何时使用 | 判断地址是否可写、是否在模块内、是否像栈/堆临时值 |
| 典型输出 | 模块+偏移、Protect 标志、Hex 预览 |
| 常见后继 | diagnose_write_failure、pointer_scan |

### diagnose_write_failure

| 项 | 说明 |
|----|------|
| 用途 | 诊断「改了数值但游戏里不变」的原因 |
| 主要参数 | `address`、`value_type`、`value` |
| 何时使用 | 用户反馈写入了但 UI/逻辑未变化 |
| 典型输出 | 只读/加密副本/需 Hook 等中文结论 |
| 常见后继 | pointer_scan、aob_scan、save_gold_mod_pack |

---

## 二、扫描与列表

### scan_memory

| 项 | 说明 |
|----|------|
| 用途 | 启动内存扫描（首扫或下一扫），结果同步到 Found |
| 主要参数 | `mode`（Exact/Fuzzy/Encrypted/NextExact/NextFuzzy）、`value_type`、`value`、`fuzzy_filter` |
| 何时使用 | CE 式精确扫描、模糊过滤、加密扫描 |
| 典型输出 | 命中条数 + 前几行地址摘要 |
| 常见后继 | list_found、write_memory、save_game_mod |

**Agent 思路**：首扫用 Exact + 用户看到的类型；游戏内改值后 **NextExact** 且 **保持相同 value_type**；说「浮点数」时用 Float。

### list_found

| 项 | 说明 |
|----|------|
| 用途 | 列出当前 Found 扫描结果（已同步引擎） |
| 主要参数 | `limit`（默认 20） |
| 何时使用 | 扫描完成后挑选候选、向用户展示 Top 地址 |
| 典型输出 | `0x… \| 值 \| 类型 \| 模块+偏移` 多行文本 |
| 常见后继 | read_memory、write_memory、save_address_to_mod |

> **UI 提示**：Found 行可拖到地址列表，或右键「添加到地址列表」；AI 气泡中含 `0x…` 的行可右键「加入地址列表」。

### list_address_list

| 项 | 说明 |
|----|------|
| 用途 | 列出底部地址列表摘要 |
| 主要参数 | 无 |
| 何时使用 | 了解用户已保存哪些地址、批量操作前确认 |
| 典型输出 | 描述 \| 地址 \| 类型 \| 数值 |
| 常见后继 | save_address_to_mod、write_memory |

---

## 三、稳定定位

### pointer_scan

| 项 | 说明 |
|----|------|
| 用途 | 对已知动态地址搜索多级指针链 |
| 主要参数 | `address`、`max_level`、`max_offset` |
| 何时使用 | 重启后地址变化，需 pointer 方案 |
| 典型输出 | 前几条链：`Game.exe+0x10 → +0x20 → …` |
| 常见后继 | save_game_mod(resolve_type=pointer) |

### aob_scan

| 项 | 说明 |
|----|------|
| 用途 | 按特征码在模块内扫描 |
| 主要参数 | `pattern`（如 `48 8B ?? ??`）、`module`（**强烈建议**指定，如 `Game.exe`；留空则扫全进程，很慢） |
| 何时使用 | 需要跨版本/ASLR 稳定的代码位置 |
| 典型输出 | 命中地址列表 |
| 性能说明 | 首次全进程扫描可能数十秒；同进程相同 pattern+module 会缓存；引擎已并行加速 |
| 常见后继 | save_game_mod(resolve_type=aob)、save_gold_mod_pack |

---

## 四、Hook

### inject_hook_dll

| 项 | 说明 |
|----|------|
| 用途 | 注入 GameMemHook.dll（Hook 前必须） |
| 主要参数 | 无 |
| 何时使用 | hook_set_multiply / hook_set_intercept 之前 |
| 典型输出 | 成功/失败 |
| 常见后继 | hook_set_multiply、hook_set_intercept |

### hook_set_multiply

| 项 | 说明 |
|----|------|
| 用途 | 对**数据地址**写入拦截，按倍率修改（如收入×2） |
| 主要参数 | `address`、`value_type`、`multiplier` |
| 何时使用 | 已确认 Float/Int 金币地址，快速倍率 |
| 典型输出 | Hook 已设置 |
| 常见后继 | save_game_mod(mod_kind=hook_multiply) |

### hook_set_intercept

| 项 | 说明 |
|----|------|
| 用途 | 对**函数入口**拦截倍率（写断点溯源后） |
| 主要参数 | `func_address`、`multiplier`、`return_type` |
| 何时使用 | 精准控制「得金币」函数而非数据地址 |
| 典型输出 | Hook 已设置 |
| 常见后继 | save_game_mod(mod_kind=hook_func) |

### hook_remove

| 项 | 说明 |
|----|------|
| 用途 | 移除指定地址上的 Hook |
| 主要参数 | `address` |
| 何时使用 | 测试完毕、切换方案 |
| 典型输出 | 已移除 |
| 常见后继 | — |

---

## 五、调试断点（Find what writes）

### start_debug_session

| 项 | 说明 |
|----|------|
| 用途 | 启动调试会话 |
| 主要参数 | 无 |
| 何时使用 | 写断点/trace 流程第一步 |
| 常见后继 | set_hw_breakpoint |

### stop_debug_session

| 项 | 说明 |
|----|------|
| 用途 | 停止调试并清除断点 |
| 主要参数 | 无 |
| 何时使用 | 流程结束或超时回退 |

### set_hw_breakpoint

| 项 | 说明 |
|----|------|
| 用途 | 硬件断点（常用 write 监控谁写入金币） |
| 主要参数 | `address`、`access`（read/write/readwrite）、`slot` |
| 何时使用 | 需找到写入函数 |
| 常见后继 | wait_breakpoint（**先提示用户在游戏内触发一次**） |

### wait_breakpoint

| 项 | 说明 |
|----|------|
| 用途 | 等待断点命中 |
| 主要参数 | `timeout_ms`（默认 30000） |
| 何时使用 | 用户已在游戏中卖物品/得金币后 |
| 典型输出 | RIP、寄存器、栈摘要 |
| 常见后继 | hook_set_intercept、save_game_mod(hook_func)；**堆溯源会话**下为 analyze_breakpoint_hit |

### 堆动态地址溯源（CE 式四阶段）

| 工具 | 用途 | 后继 |
|------|------|------|
| init_heap_trace | 校验 PID/堆段，初始化溯源会话 | display_proxy → start_display_trace；heap_dynamic → trace_access_chain_step |
| start_display_trace | 显示地址写断点，找真实堆地址 | wait_breakpoint → analyze_breakpoint_hit → verify_candidate |
| trace_access_chain_step | 对当前 watch 下访问断点（≤7 层） | wait_breakpoint → analyze_breakpoint_hit → trace_access_chain_continue |
| analyze_breakpoint_hit | 解析汇编/寄存器/上级指针 | level_recorded → continue；static_root → verify_pointer_chain_restart |
| verify_candidate | 验证候选真实地址是否回弹 | real_confirmed → trace_access_chain_step |
| verify_pointer_chain_restart | 重启后验证指针链（两轮） | export_pointer_chain_archive → save_game_mod(pointer) |
| pointer_scan_dual_snapshot | 方案二：双快照指针对比 | snapshot_a → 重启 → snapshot_b |
| export_pointer_chain_archive | 导出链公式 + Lua | save_game_mod |

**流程**：scan 得堆地址 → init_heap_trace → 方案一访问断点逐层回溯 → 两轮重启验证 → 归档 save；写入成功但 UI 不变走 start_display_trace 分支；方案二作备用。

### continue_debug

| 项 | 说明 |
|----|------|
| 用途 | 断点命中后继续运行目标进程 |
| 主要参数 | 无 |
| 何时使用 | 分析完命中上下文后 |

---

## 六、游戏修改器

### save_gold_mod_pack

| 项 | 说明 |
|----|------|
| 用途 | **一键 bundle**：static 改值+锁定（本次会话）+ code AOB hook_func（跨重启） |
| 主要参数 | `address`、`value_type`、`user_goal`、`value_target`、`aob_pattern`（可省略，从 locate_code_aob 缓存读取）、`include_hook`、`multiplier` |
| 何时使用 | 堆地址 locate 失败且已写断点 → locate_code_aob 后；或用户要改值+锁定且跨重启 |
| 典型输出 | 金币-改值、金币-锁定、金币写入-Hook（有 AOB 时）共 2~3 项，全部 enabled=false |
| 跨重启边界 | static 项重启失效；hook_func code AOB 可跨重启（拦截写入路径，非直接写堆） |
| 常见后继 | apply_game_mods、list_game_mods |

**Agent 思路**：locate 失败后勿重复 locate；走断点 → locate_code_aob → save_gold_mod_pack。

### save_game_mod

| 项 | 说明 |
|----|------|
| 用途 | 保存通用修改项（static/pointer/aob；value/toggle/hook_*） |
| 主要参数 | `name`、`resolve_type`、`mod_kind`、`target_value`、地址/模块/偏移/AOB 等 |
| 何时使用 | 任意稳定方案入库、支持热键与 continuous_apply |
| 常见后继 | apply_game_mods |

### save_address_to_mod

| 项 | 说明 |
|----|------|
| 用途 | 从地址（或地址列表选中行）保存到修改器 |
| 主要参数 | `name`、`address`、`run_pointer_scan` 等 |
| 何时使用 | 用户已在地址列表有候选 |
| 常见后继 | list_game_mods |

### apply_game_mods

| 项 | 说明 |
|----|------|
| 用途 | 应用当前游戏已启用修改项 |
| 主要参数 | `process_name`（可空） |
| 何时使用 | 保存后立刻生效、测试 toggle/Hook |

### list_game_mods

| 项 | 说明 |
|----|------|
| 用途 | 列出已保存修改项 |
| 主要参数 | `process_name`、`include_technical` |
| 何时使用 | 查看状态、向用户汇报 |

### update_game_mod / delete_game_mod

| 项 | 说明 |
|----|------|
| 用途 | 更新或删除已有修改项 |
| 主要参数 | `mod_id` 或 `name` |
| 何时使用 | 改名、改分组、开关 continuous_apply |

---

## 七、典型流程与 Agent 思路

### 流程 A：CE 式精确扫描改值

```mermaid
flowchart TD
    attach[附加进程] --> scan1[scan_memory Exact]
    scan1 --> gameChange[用户游戏内改值]
    gameChange --> scan2[scan_memory NextExact]
    scan2 --> list[list_found]
    list --> verify[read_memory 验证]
    verify --> write[write_memory 或 save_game_mod]
```

**思路**：先缩小 Found，再读写验证，最后持久化到修改器；每一扫保持相同 `value_type`。

### 流程 B：已知地址诊断与保存

```mermaid
flowchart TD
    known[用户/Found 给出地址] --> query[query_address_info]
    query --> diag{能直接写?}
    diag -->|否| dwf[diagnose_write_failure]
    dwf --> ptr[pointer_scan 或 aob_scan]
    ptr --> save[save_address_to_mod / save_game_mod]
    diag -->|是| save
```

**思路**：先属性与可写性，再稳定定位，最后入库；禁止编造地址。

### 流程 C：金币一键包（Arcane Merchant 等）

```mermaid
flowchart LR
    confirm[确认 Float 金币地址] --> pack[save_gold_mod_pack]
    pack --> apply[apply_game_mods]
    apply --> test[修改器勾选测试]
```

**思路**：堆地址 locate 失败后走断点 → locate_code_aob → save_gold_mod_pack bundle；避免重复 locate 或盲探。

### 流程 D：写断点精准 Hook

```mermaid
flowchart TD
    start[start_debug_session] --> bp[set_hw_breakpoint write]
    bp --> userAct[用户游戏内得金币/卖物品]
    userAct --> wait[wait_breakpoint]
    wait --> analyze[分析 RIP/栈]
    analyze --> hook[hook_set_intercept 或 save_game_mod hook_func]
    wait -->|超时| fallback[save_gold_mod_pack 回退]
```

**思路**：`wait_breakpoint` 前必须提示用户触发；`hook_func` 的 static_address 是函数入口不是金币地址。

### 流程 E：修改器管理

```mermaid
flowchart LR
    list[list_game_mods] --> edit[update_game_mod]
    edit --> apply[apply_game_mods]
```

**思路**：先列出状态再改；toggle 建议 `continuous_apply=true` 对抗回滚。

---

## 八、对话中的展示约定

| 气泡 | 含义 |
|------|------|
| `[思路]` | 调用工具前 Agent 的中文计划（目标、下一步、预期） |
| `[工具]` | 正在执行或刚完成的工具及参数摘要 |
| `[轮次]` | 当前工具轮次（如 3/32），达限后自动续跑或点「继续执行」 |

---

## 九、全局安全规则（G1–G11）

实现于 [`AiToolPolicy.cs`](../client/Services/AiToolPolicy.cs)，所有 AI 工具调用入口统一校验。

| 规则 | 说明 |
|------|------|
| **G1** | 禁止 AI 即时 Hook：`inject_hook_dll` / `hook_set_multiply` / `hook_set_intercept` 一律拒绝 |
| **G2** | 禁止对 scan/地址列表确认的数据地址 `save hook_multiply`（Unity 余额易闪退） |
| **G3** | `save_*` 强制 `enabled=false`；不在 save 后自动 TryApplyHookMod |
| **G4** | `write_memory` 须用户在聊天面板点「确认写入」 |
| **G5** | 调试会话进行中禁止 `scan_memory`，须先 `stop_debug_session` |
| **G6** | Hook/断点超时自动 `record_ai_experience` |
| **G7** | Hook/倍率任务前先 `list_game_mods` 读 `hook_blocked` |
| **G8** | `apply_game_mods` 跳过 Hook 项，提示用户在修改器勾选 |
| **G9** | 禁止对 Found/地址列表地址 `save_game_mod(static)`；须 `locate_stable_address` + `save_stable_mod` |
| **G10** | 禁止数值型 AOB（如 `C0 0E C3 47` = 当前金币 Float）；须 `locate_stable_address` 生成带 `??` 的结构型特征 |
| **G11** | 同数据地址 `locate_stable_address` 失败后禁止重复（除非 `force_retry`）；断点成功后勿再 locate 数据地址 |
| **保存意图** | 所有 `save_*` 须先询问用户功能名称/效果/目标值，并填 `user_goal`（≥4 字） |

`GameModEntry.Enabled` 默认 **false**；修改器页勾选 Hook 时弹出确认，AOB 解析在后台异步执行。

---

## 十、分场景 Playbook 表

定义于 [`AiWorkflowPlaybooks.cs`](../client/Services/AiWorkflowPlaybooks.cs)；16 类修改向导 Prompt 见 [`ModWorkflowCatalog.cs`](../client/Help/ModWorkflowCatalog.cs)。

| Playbook ID | 场景 | 推荐链 | 避免 |
|-------------|------|--------|------|
| infinite_hp | 无限生命 | scan → write 验证 → save toggle continuous | Hook、余额 hook |
| infinite_stamina | 无限体力 | 消耗后「减小」→ toggle save | 盲目 Int64 邻域 |
| attributes | 攻击/防御 | NextExact → pointer/aob → save value | 未验证 save |
| infinite_gold | 锁金币数量 | scan → save toggle enabled=false | hook_multiply 余额 |
| income_multiplier | 多倍收入 | list → aob → save hook_func disabled | inject_hook、余额 hook |
| infinite_items | 无限物品 | scan → toggle/value save | Hook |
| infinite_materials | 无限素材 | scan → pointer/aob save | Hook |
| no_cooldown | 无冷却 | 施放后过滤 → toggle continuous | Hook CD（除非 value 无效） |
| skill_points | 技能点 | NextExact → save value | 连续 write 不 save |
| exp_rate | 经验倍率 | 断点/AOB → save hook_func | 对经验值 hook_multiply |
| full_rage | 满怒气 | toggle 满值 save | Hook |
| game_speed | 游戏速度 | 仅 save hook_func，用户手动开 | AI 即时 inject |
| move_speed | 移速 | value/toggle 优先 | 首选 Hook |
| time_lock | 时间锁定 | toggle continuous | Hook |
| unlock | 一键解锁 | byte 逐项 write(确认) → save | 批量未验证 write |
| achievement | 成就 | 0/1 过滤 → save | 批量未验证 |
| full_map | 全开地图 | 逐项验证 save | 批量 hook |

**save_gold_mod_pack** 语义：金币-改值(value static) + 金币-锁定(toggle static) + 金币写入-Hook(hook_func code AOB)；static=本次会话，hook=跨重启；全部 `enabled=false`。

**Unity IL2CPP**：续跑/重附加时若检测到 GameAssembly.dll，上下文会注入倍率须 hook_func 的提示。

---

## 十一、稳定保存与修改器启用

### locate_stable_address

| 项 | 说明 |
|----|------|
| 用途 | 一键稳定定位：pointer 优先，失败则从周边内存生成**结构型 AOB**（数值位 `??`） |
| 输入 | `address`、`value_type`、可选 `verify_hint`、`force_retry`；可选 `pointer_max_level`(默认8)、`pointer_max_offset`(默认32768) |
| 输出 | 首行 `verdict=...`；`recommended`、`failure_kind`、`anchor_used`、`pointer_chain`、`next_action` 等 |
| 堆地址 | 深指针 8/32768 + 模块锚点浅扫；`verdict=heap_unstable` → `next=breakpoint_code_path` → save_gold_mod_pack |
| 增强 | 快照 ±128；模块内 aob_scan；[`ModulePointerAnchorFinder.cs`](../client/Services/ModulePointerAnchorFinder.cs) |
| 反例 | 禁止用当前金币 Float 字节 `C0 0E C3 47` 作 AOB（重启/数值变化后失效） |

### 数据路径 vs 代码路径

| 用户目标 | 路径 | 工具链 |
|----------|------|--------|
| 模块内地址改值/锁定 | **数据路径** | `locate_stable_address` → `save_game_mod`（`use_last_locate=true`） |
| 堆地址跨重启改值/锁定 | **CE 指针链（首选）** | `init_heap_trace` → `trace_access_chain_*` → `verify_pointer_chain_restart` → `save_game_mod(pointer)` |
| 写入成功但 UI 不变 | **显示地址分支** | `start_display_trace` → `verify_candidate` → 再走 CE 指针链 |
| 方案一失败/闪退 | **双快照** | `pointer_scan_dual_snapshot`；再失败 → `locate_code_aob` → `save_gold_mod_pack` |
| 堆地址 | 禁止 | 对堆 `locate_stable_address`（除非 `force_retry`）；禁止反复 Exact scan |
| 倍率 / 写入拦截 | **代码路径** | 写断点 → `wait_breakpoint` → `locate_code_aob` → `save_game_mod(hook_func,aob)` |
| 禁止 | — | 对堆地址 `save_game_mod(aob)` 声称跨重启稳定；AI 即时 `hook_set_*` |

### locate_code_aob

| 项 | 说明 |
|----|------|
| 用途 | 从断点 RIP 回溯函数入口，生成**代码 AOB**（用于 `hook_func`，非数据 locate） |
| 输入 | 可选 `rip`；留空则用最近一次 `wait_breakpoint` 命中；`module_hint` 可用 `GameAssembly` 简写 |
| 输出 | `func_entry`、`module_offset`、`pattern`、`next_action`（`mod_kind=hook_func`） |
| 模块匹配 | `GameAssembly` 可匹配 `GameAssembly.dll` 全路径；失败时可不传 module 全进程扫 |

### 工具分工（定位 vs 入库）

| 工具 | 职责 | 跨重启 |
|------|------|--------|
| `locate_stable_address` | 仅定位，结果写入会话缓存 | — |
| `save_address_to_mod` | **static 原样入库**，不做 pointer/AOB | 否 |
| `save_stable_mod` | 稳定入库；可 `use_last_locate` 或传 resolve 参数 | 是 |
| `save_game_mod` | 通用入库；第二项起 `use_last_locate=true` 复用 locate；**保存前验证 AOB/pointer 可解析** | 是（非堆） |

**堆地址**：`save_game_mod(aob)` 会被拒绝；请 `save_address_to_mod(static)`。

双功能示例：`locate` 一次 → `save_game_mod(toggle,continuous=true)` → `save_game_mod(value,use_last_locate=true,continuous=false)`。

`list_game_mods` 请用 **exe 名**（如 `Game.exe`），也支持 DisplayName 回退。

### save_address_to_mod

| 项 | 说明 |
|----|------|
| 用途 | 将地址 **static** 保存到修改器，仅当前会话有效 |
| 禁止 | 不要用它做 pointer/AOB 稳定定位 |
| 跨重启 | 请 `locate_stable_address` + `save_game_mod` / `save_stable_mod` |

### save_stable_mod

| 项 | 说明 |
|----|------|
| 用途 | 对动态地址稳定入库（自动 locate 或复用缓存/参数） |
| 流程 | 无参数时 locate → 验证 → `enabled=false`；有 `use_last_locate` 则跳过重复扫描 |
| 必填 | `name`、`address`、`user_goal` |

### 修改器数值交互

- 数值型：输入框 + 滑条 +「应用」按钮；点击应用写入并播放成功/失败音效
- **Hook 项**：勾选时弹出确认；禁止对 Found 数据地址 `hook_multiply`
- **AOB 项**：勾选时在后台异步扫描，不再阻塞 UI
- **失败**：自动取消勾选，避免 enabled 但无效
- **打开修改器页**：不再自动注入 Hook；持续写入项由 `ModFreezeService` 后台处理

---

## 相关文档

- [使用说明](./使用说明.md) — 界面操作、代理排错、侧栏与拖放
- [功能清单](./功能清单.md) — 全项目功能索引
