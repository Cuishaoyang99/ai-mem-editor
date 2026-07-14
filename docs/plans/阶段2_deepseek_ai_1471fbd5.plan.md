---
name: 阶段2 DeepSeek AI
overview: 在现有 WPF 客户端上对接 DeepSeek 官方 API，新增独立「AI 分析」弹窗与 API 配置，实现规格中的三套固定 Prompt（地址筛选、断点加密分析、修改方案推荐），并与 Found 列表、硬件断点窗口联动。
todos:
  - id: engine-query-addr
    content: 引擎新增 GME_QueryAddressInfo（模块+Protect），更新 GmeNative P/Invoke
    status: completed
  - id: ai-config-client
    content: AiConfigStorage + DeepSeekClient + AiSettingsWindow（Key/Model/测试连接）
    status: completed
  - id: ai-prompts-context
    content: AiPrompts 三套固定 Prompt + AiContextBuilder + JSON 解析模型
    status: completed
  - id: ai-analysis-window
    content: AiAnalysisWindow 弹窗 UI、三项分析按钮、结果展示与应用到 Found
    status: completed
  - id: bp-hit-linkage
    content: BpHitStateService + BreakpointWindow 命中写入 + MainWindow 顶部 AI 按钮
    status: completed
  - id: docs-build-phase2
    content: HelpTexts/README 阶段2说明，build.ps1 编译验证
    status: completed
isProject: false
---

# 阶段2：DeepSeek AI 对接与核心 AI 逻辑

## 范围（按规格 §6 阶段2）

**本阶段做：**
- DeepSeek API 密钥配置 + HTTP 封装
- AI 地址筛选（Prompt1）
- AI 加密/汇编溯源分析（Prompt2）
- AI 回滚诊断与修改方案推荐（Prompt3，文本级推荐，不含指针/AOB 引擎）

**本阶段不做（阶段3~4）：**
- GDI Hook、指针扫描、AOB 引擎、Lua 执行、自动断点编排

## 架构

```mermaid
flowchart LR
  MainWindow -->|打开| AiWindow[AiAnalysisWindow]
  BreakpointWindow -->|最近命中| BpState[BpHitStateService]
  AiWindow --> ContextBuilder[AiContextBuilder]
  ContextBuilder --> GmeNative[GameMemEngine.dll]
  AiWindow --> DeepSeekClient[DeepSeekClient]
  DeepSeekClient -->|HTTPS| DeepSeekAPI[api.deepseek.com]
  AiConfigStorage --> DeepSeekClient
```

- 全部 AI 逻辑在 **C# 客户端**（规格原为 Delphi Indy HTTP；当前栈用 `HttpClient` + `System.Text.Json`）
- 引擎仅做 **轻量补充**：为 AI 上下文提供地址保护属性查询（扫描结果里 `protect/module` 目前未填充，见 [`engine/src/memory_scanner.cpp`](engine/src/memory_scanner.cpp) `FillScanResult`）

## 1. 引擎小改动（AI 上下文）

在 [`engine/include/gme_api.h`](engine/include/gme_api.h) 新增：

```c
GME_EXPORT BOOL GME_CALL GME_QueryAddressInfo(
    GME_UINT64 addr,
    char* moduleName, DWORD nameSize,
    GME_UINT64* moduleOffset,
    DWORD* protect);
```

实现：[`engine/src/process_manager.cpp`](engine/src/process_manager.cpp) 组合现有 `QueryModuleInfo` + `VirtualQuery` 返回 `MEMORY_BASIC_INFORMATION.Protect`。

同步更新 [`client/Native/GmeNative.cs`](client/Native/GmeNative.cs) P/Invoke。

## 2. AI 配置持久化

新建 [`client/Services/AiConfigStorage.cs`](client/Services/AiConfigStorage.cs)：

| 字段 | 默认 |
|------|------|
| ApiKey | 空（首次使用引导配置） |
| Model | `deepseek-chat` |
| BaseUrl | `https://api.deepseek.com` |
| MaxFoundSamples | 80（控制 token） |

存储路径：`%AppData%\GameMemTool\ai_config.json`（与地址列表同目录）。API Key 仅存本地，界面提示勿分享。

新建 [`client/Windows/AiSettingsWindow.xaml(.cs)`](client/Windows/AiSettingsWindow.xaml)：
- 菜单 **工具 → AI 设置…** 或 AI 面板内「设置」按钮
- 测试连接按钮（发送最小 ping 请求验证 Key）

## 3. DeepSeek HTTP 客户端

新建 [`client/Ai/DeepSeekClient.cs`](client/Ai/DeepSeekClient.cs)：

- `POST {BaseUrl}/chat/completions`
- Header: `Authorization: Bearer {ApiKey}`
- Body: `{ model, messages[], temperature: 0.2 }`
- 异步 `Task<string>` 返回 assistant 内容
- 超时 60s；网络/401/429 友好错误信息

## 4. 三套固定 Prompt（写死在代码）

新建 [`client/Ai/AiPrompts.cs`](client/Ai/AiPrompts.cs)，直接使用规格 §7 原文作为 `System` 消息，用户消息由 `AiContextBuilder` 填充。

**输出格式约定**（追加到每个 Prompt 末尾，便于解析）：

```text
请严格以 JSON 回复（不要 markdown 代码块），结构见下方 schema...
```

| Prompt | 用途 | JSON 核心字段 |
|--------|------|---------------|
| Prompt1 | 地址筛选 | `top3[]`: address, confidence, reason, canModify, mayRollback, isEncrypted |
| Prompt2 | 断点分析 | `encryption`, `forwardFormula`, `reverseFormula`, `rootAddressHint`, `summary` |
| Prompt3 | 方案推荐 | `diagnosis`, `recommendedApproach`, `pointerHint`, `aobHint`, `luaSnippet`, `risks[]` |

解析失败时降级：整段 Markdown 显示在结果区。

## 5. AI 上下文组装

新建 [`client/Ai/AiContextBuilder.cs`](client/Ai/AiContextBuilder.cs)：

**Prompt1 输入：**
- 进程名/PID/架构（来自 MainWindow 附加状态）
- 用户输入的 **UI 显示数值**、数值类型、上次扫描模式
- Found 采样（最多 80 条）：地址、当前值、类型、模块+偏移、`protect`、note/encRuleId
- 可选：数值变化描述（文本框，用户描述「改了游戏内数值后 Found 如何变化」）

**Prompt2 输入：**
- 来自 [`client/Services/BpHitStateService.cs`](client/Services/BpHitStateService.cs) 的最近一次断点命中（BreakpointWindow 在 `BpTimer_Tick` 命中时写入）
- 寄存器、反汇编、调用栈（已有 [`GmeBpHitInfo`](client/Native/GmeBpHitInfo.cs)）

**Prompt3 输入：**
- Prompt1/2 的摘要 + 用户问题（如「修改后回滚」「搜不到」）
- 当前地址列表条目（若有）

## 6. AI 分析弹窗 UI

新建 [`client/Windows/AiAnalysisWindow.xaml(.cs)`](client/Windows/AiAnalysisWindow.xaml)（用户选择：**独立弹窗**）：

**顶部进程栏** 增加按钮 `BtnOpenAiAnalysis`「AI分析」（与内存查看/硬件断点并列）。

面板布局：

```
[UI显示数值] [数值类型] [变化规律描述(可选)]
[AI筛选地址] [断点汇编分析] [诊断与方案推荐]
────────────────────────────────────────
结果区（Tab 或分段）：
  - 地址筛选 Top3（DataGrid，含可信度）
  - 加密分析（公式、根地址提示）
  - 方案推荐（诊断 + Lua/AOB/指针文本建议）
[应用到 Found 高亮] [复制结果] [设置]
```

**与现有功能联动：**
- **AI筛选地址**：分析完成后可在 Found 列表高亮 Top3（新增 `Confidence`/`AiTag` 列或行背景色）
- **断点汇编分析**：若从未命中断点，提示先去硬件断点窗口下读断点
- **应用到 Found**：按 AI 返回地址筛选/排序 Found（不删数据，仅过滤视图 + 高亮）

MainWindow 单例管理：`GetOrCreateAiAnalysis()`，与 MemoryViewWindow 相同模式。

## 7. BreakpointWindow 联动

修改 [`client/Windows/BreakpointWindow.xaml.cs`](client/Windows/BreakpointWindow.xaml.cs)：
- 断点命中时调用 `BpHitStateService.SetLastHit(hit)`
- 可选：工具栏增加「发送到 AI 分析」快捷按钮（打开 AI 窗口并自动跑 Prompt2）

## 8. 帮助与文档

- [`client/Help/HelpTexts.cs`](client/Help/HelpTexts.cs)：新增 OpenAiAnalysis、AiFilter、AiBreakpoint、AiDiagnosis
- [`README.md`](README.md)：新增「阶段2」章节（API Key 配置、三项 AI 功能、隐私说明）
- 菜单增加 **工具 → AI 设置…**

## 9. 验证清单

1. 未配置 Key → 引导打开设置，不崩溃
2. 有 Found 结果 → AI筛选地址 → 返回 Top3 JSON 并高亮
3. 断点命中后 → 断点汇编分析 → 返回加密公式文本
4. 输入「修改无效」→ 诊断与方案推荐 → 返回 Prompt3 结构化/文本结果
5. `build.ps1` 编译通过；GameMemTool 运行中 rebuild 需先关闭进程

## 主要文件

| 操作 | 路径 |
|------|------|
| 修改 | [`engine/include/gme_api.h`](engine/include/gme_api.h), [`engine/src/gme_exports.cpp`](engine/src/gme_exports.cpp), [`engine/src/process_manager.cpp`](engine/src/process_manager.cpp) |
| 修改 | [`client/MainWindow.xaml`](client/MainWindow.xaml), [`client/MainWindow.xaml.cs`](client/MainWindow.xaml.cs) |
| 修改 | [`client/Windows/BreakpointWindow.xaml.cs`](client/Windows/BreakpointWindow.xaml.cs) |
| 新建 | `client/Ai/*.cs`, `client/Services/AiConfigStorage.cs`, `client/Services/BpHitStateService.cs` |
| 新建 | `client/Windows/AiAnalysisWindow.xaml(.cs)`, `client/Windows/AiSettingsWindow.xaml(.cs)` |
| 修改 | [`client/Help/HelpTexts.cs`](client/Help/HelpTexts.cs), [`README.md`](README.md) |

## 风险与约束

- DeepSeek 为**在线 API**，需用户自备 Key 与网络；Found 采样限制 80 条避免超 token
- AI 推荐的根地址/公式仅供参考，写入前仍需用户确认
- Prompt3 的 Lua/AOB/指针内容为**文本建议**，真正执行留待阶段4~5
