---
name: 阶段3-5 Hook指针AOB
overview: 按规格完整实现阶段3（GDI TextOut Hook 溯源）、阶段4（多级指针 + AOB 扫描与配置导入导出）、阶段5（Detours InlineHook / DLL 注入 / 双倍物资），采用「GameMemEngine.dll（工具进程）+ GameMemHook.dll（注入目标进程）+ 共享内存 IPC」双 DLL 架构。
todos:
  - id: p3-detours-hook-dll
    content: Vendor Detours + 新建 hook/ 子工程与 build_hook.ps1，更新 build.ps1
    status: completed
  - id: p3-gdi-hooks-ipc
    content: GameMemHook.dll：GDI Detours + 共享内存 IPC + DllMain
    status: completed
  - id: p3-engine-inject-api
    content: Engine inject_manager + GME_GdiTrace* API + GmeNative P/Invoke
    status: completed
  - id: p3-gdi-ui-ai
    content: GdiTraceWindow + 进程栏按钮 + AiContextBuilder GDI 分析
    status: completed
  - id: p4-aob-engine
    content: Engine aob_scanner + GME_AobScan* API
    status: completed
  - id: p4-pointer-engine
    content: Engine pointer_scanner + GME_PointerScan/Resolve API
    status: completed
  - id: p4-profile-ui
    content: CheatProfile/ProfileStorage + PointerAobWindow + 导入导出
    status: completed
  - id: p5-inline-hook-dll
    content: GameMemHook inline_hooks：Multiply/Freeze + 共享内存命令
    status: completed
  - id: p5-hook-ui
    content: Engine GME_Hook* API + HookWindow + AI 方案应用
    status: completed
  - id: p345-docs-build
    content: HelpTexts/README 阶段3~5，build.ps1 全架构编译验证
    status: completed
isProject: false
---

# 阶段3~5：GDI Hook + 指针/AOB + 高级 Hook

## 当前基线

- 阶段1~2 已完成：扫描、断点、AI 分析（[`client/Ai/`](client/Ai/)）、[`GME_QueryAddressInfo`](engine/include/gme_api.h)
- 引擎 **尚无**：注入、GDI Hook、指针扫描、AOB、Detours
- 构建：[`engine/build_manual.ps1`](engine/build_manual.ps1) 仅编译 `GameMemEngine.dll`，需扩展

## 总体架构

```mermaid
flowchart TB
  subgraph toolProc [GameMemTool 进程]
    WPF[WPF 客户端]
    Engine[GameMemEngine.dll]
    WPF --> Engine
  end
  subgraph targetProc [目标游戏进程]
    HookDll[GameMemHook.dll]
    GdiHooks[GDI TextOutW 等 Detours]
    InlineHooks[InlineHook 回调]
    HookDll --> GdiHooks
    HookDll --> InlineHooks
  end
  Engine -->|"CreateRemoteThread LoadLibrary"| HookDll
  Engine <-->|FileMapping 共享内存| HookDll
```

| 组件 | 职责 |
|------|------|
| **GameMemEngine.dll** | 注入/卸载、读共享缓冲、指针扫描、AOB 扫描、解析指针链 |
| **GameMemHook.dll** | Detours Hook GDI 导出、InlineHook 用户地址、写事件到共享内存 |
| **WPF 弹窗** | GDI 溯源 / 指针&AOB / Hook 控制（与现有 CE 风格一致） |

---

## 阶段3：GDI Hook UI 溯源

### 3.1 引入 Microsoft Detours

- Vendor 到 [`engine/third_party/detours/`](engine/third_party/detours/)（官方源码，MIT 许可）
- 新建 [`hook/build_hook.ps1`](hook/build_hook.ps1) 编译 `GameMemHook.dll`（x64/x86）
- 更新 [`build.ps1`](build.ps1)：同时构建 Engine + Hook DLL，复制到 `client/bin/Release/net9.0-windows/`

### 3.2 GameMemHook.dll（注入端）

新建 [`hook/src/hook_main.cpp`](hook/src/hook_main.cpp)、[`hook/src/gdi_hooks.cpp`](hook/src/gdi_hooks.cpp)、[`hook/include/gme_hook_ipc.h`](hook/include/gme_hook_ipc.h)：

**Hook 目标（Detours）：**
- `gdi32.dll`: `TextOutW`, `ExtTextOutW`
- `user32.dll`: `DrawTextW`, `DrawTextExW`

**共享内存结构（`GME_HookSharedBlock`）：**
- 配置：启用开关、像素过滤矩形 `(x,y,w,h)`、文本关键字过滤（可选）
- 环形缓冲：每条事件含 `wchar_t text[256]`、坐标、RIP/模块偏移、时间戳
- 命令区：启用/禁用 GDI Hook、设置过滤矩形

**DllMain：** 初始化 Detours，`DisableThreadLibraryCalls`，卸载时 `DetourRemove` 全部

### 3.3 GameMemEngine 注入与轮询 API

新建 [`engine/src/inject_manager.cpp`](engine/src/inject_manager.cpp)，扩展 [`gme_api.h`](engine/include/gme_api.h)：

```c
/* Injection & GDI trace */
GME_EXPORT BOOL GME_CALL GME_InjectHookDll(const wchar_t* hookDllPath);
GME_EXPORT BOOL GME_CALL GME_UninjectHookDll(void);
GME_EXPORT BOOL GME_CALL GME_IsHookDllInjected(void);
GME_EXPORT BOOL GME_CALL GME_GdiTraceStart(int x, int y, int w, int h);
GME_EXPORT BOOL GME_CALL GME_GdiTraceStop(void);
GME_EXPORT BOOL GME_CALL GME_GdiTracePoll(GME_GdiTextEvent* out, DWORD capacity, DWORD* outCount);
```

实现要点：
- `CreateRemoteThread` + `LoadLibraryW` 注入（需 `PROCESS_CREATE_THREAD | VM_OPERATION`）
- 命名 FileMapping：`Local\GME_Hook_{pid}`，工具端 MapView 读事件
- 分离/关闭进程时自动 `FreeLibrary` 远程卸载

### 3.4 客户端 GdiTraceWindow

新建 [`client/Windows/GdiTraceWindow.xaml(.cs)`](client/Windows/GdiTraceWindow.xaml)：
- 顶部进程栏按钮 **GDI溯源**
- 过滤区：X/Y/宽/高（像素矩形，0=不过滤）
- **开始捕获 / 停止 / 清空 / 发送AI**
- 列表：时间、文本、坐标、调用地址、模块+偏移
- `DispatcherTimer` 200ms 轮询 `GME_GdiTracePoll`

**AI 联动：** 在 [`AiContextBuilder`](client/Ai/AiContextBuilder.cs) 新增 `BuildGdiTracePrompt()`；[`AiAnalysisWindow`](client/Windows/AiAnalysisWindow.xaml) 增加 **GDI文本分析** 按钮（新 Prompt4 或使用 Prompt2 变体）

---

## 阶段4：指针 + AOB 跨设备核心

### 4.1 AOB 扫描引擎

新建 [`engine/src/aob_scanner.cpp`](engine/src/aob_scanner.cpp)：

- 解析模式字符串：`"48 8B ? 05 ? ? ? ?"`（`?` = 通配单字节，`??` = 通配）
- 复用 [`ScanRegionCache`](engine/src/scan_helper.h) + `ForEachReadableBlock`
- 支持限定模块（`GME_AobScanInModule`）或全进程（`GME_AobScanAll`）
- 结果上限 10000，异步线程 + progress（与现有扫描模式一致）

API：
```c
GME_EXPORT BOOL GME_CALL GME_AobScan(const char* pattern, const char* moduleNameOrNull);
GME_EXPORT BOOL GME_CALL GME_GetAobResultCount(DWORD* count);
GME_EXPORT BOOL GME_CALL GME_GetAobResult(DWORD index, GME_AobResult* out);
```

### 4.2 多级指针扫描

新建 [`engine/src/pointer_scanner.cpp`](engine/src/pointer_scanner.cpp)（CE 算法简化版）：

**输入：** 目标动态地址、maxLevel(1~7)、maxOffset(4096)、仅静态基址(模块内)

**算法：**
1. Level 0：扫描可读内存，找所有 `P` 使 `*(uintptr_t*)P` 落在 `[target-maxOffset, target+maxOffset]`
2. Level N：对 Level N-1 每个指针地址，再找指向它的上一级指针
3. 输出链：`Module+baseOff -> +off1 -> +off2 -> ... = target`

API：
```c
GME_EXPORT BOOL GME_CALL GME_PointerScan(GME_UINT64 targetAddr, DWORD maxLevel, DWORD maxOffset, BOOL staticBaseOnly);
GME_EXPORT BOOL GME_CALL GME_GetPointerChainCount(DWORD* count);
GME_EXPORT BOOL GME_CALL GME_GetPointerChain(DWORD index, GME_PointerChain* out);
GME_EXPORT BOOL GME_CALL GME_ResolvePointerChain(const GME_PointerChain* chain, GME_UINT64* outAddr);
```

### 4.3 配置导入导出

新建 [`client/Models/CheatProfile.cs`](client/Models/CheatProfile.cs)、[`client/Services/ProfileStorage.cs`](client/Services/ProfileStorage.cs)：

```json
{
  "name": "金币",
  "resolveType": "pointer",
  "module": "Game.exe",
  "offsets": ["0x123456", "0x10", "0x20"],
  "aobPattern": null,
  "valueType": "Int32",
  "note": "..."
}
```

- 菜单 **文件 → 导出配置 / 导入配置**
- 导入后一键 **解析到本机地址**（`GME_ResolvePointerChain` 或 AOB 扫描+偏移）
- 解析成功写入底部 **地址列表**

### 4.4 客户端 PointerAobWindow

新建 [`client/Windows/PointerAobWindow.xaml(.cs)`](client/Windows/PointerAobWindow.xaml)：
- Tab **指针扫描**：目标地址（从 Found 选中带入）、层级/偏移参数、扫描、结果链列表、**导出到配置**
- Tab **AOB 扫描**：模式输入、模块名（可选）、扫描、结果列表、**导出到配置**
- Tab **配置管理**：已保存 Profile 列表、导入/导出 JSON、**解析并添加地址列表**

进程栏按钮：**指针/AOB**

---

## 阶段5：高级 Hook（Detours InlineHook）

### 5.1 扩展 GameMemHook.dll

新建 [`hook/src/inline_hooks.cpp`](hook/src/inline_hooks.cpp)：

**共享内存命令扩展：**
- `CMD_SET_INLINE_HOOK`：目标地址、Hook 类型、参数（倍率 float）
- 最多 8 个并发 InlineHook slot

**Hook 类型（规格 §3.5 / §6）：**

| 类型 | 行为 |
|------|------|
| `MultiplyWrite` | 写断点式：拦截对目标地址的写入，新值 × N |
| `FreezeValue` | 每次读取返回锁定值 |
| `InterceptAssign` | 在函数入口 Hook，修改寄存器/返回值（需用户指定函数地址） |

Detours `DetourAttach` 在目标进程内完成；工具端通过共享内存下发参数。

### 5.2 Engine Hook 代理 API

```c
GME_EXPORT BOOL GME_CALL GME_HookSetMultiply(GME_UINT64 addr, GME_ValueType type, float multiplier);
GME_EXPORT BOOL GME_CALL GME_HookSetFreeze(GME_UINT64 addr, const void* value, DWORD size);
GME_EXPORT BOOL GME_CALL GME_HookRemove(GME_UINT64 addr);
GME_EXPORT BOOL GME_CALL GME_HookRemoveAll(void);
```

前提：`GME_IsHookDllInjected()` 为真；否则返回友好错误。

### 5.3 客户端 HookWindow

新建 [`client/Windows/HookWindow.xaml(.cs)`](client/Windows/HookWindow.xaml)：
- **注入 Hook DLL** / **卸载**
- 地址（从 Found/地址列表/AI 推荐带入）
- Hook 类型下拉、倍率/锁定值输入
- 活动 Hook 列表、移除
- **应用 AI 方案**：读取 [`AiDiagnosisResult`](client/Ai/AiModels.cs) 中 `recommendedApproach` / 地址提示预填

进程栏按钮：**高级Hook**

---

## 构建与依赖变更

| 文件 | 变更 |
|------|------|
| [`engine/build_manual.ps1`](engine/build_manual.ps1) | 增加 `inject_manager.cpp`, `aob_scanner.cpp`, `pointer_scanner.cpp` |
| [`hook/build_hook.ps1`](hook/build_hook.ps1) | 新建，链接 detours.lib |
| [`build.ps1`](build.ps1) | 构建 Hook DLL 并复制 `GameMemHook.dll` |
| [`client/Native/GmeNative.cs`](client/Native/GmeNative.cs) | 全部新 API P/Invoke |
| [`client/GameMemTool.csproj`](client/GameMemTool.csproj) | 复制 Hook DLL 到输出目录 |
| [`client/Help/HelpTexts.cs`](client/Help/HelpTexts.cs) + [`README.md`](README.md) | 阶段3~5 文档 |

---

## 实施顺序（推荐）

```mermaid
flowchart LR
  P3a[Detours + Hook DLL 骨架] --> P3b[GDI Hook + IPC]
  P3b --> P3c[GdiTraceWindow + AI]
  P3c --> P4a[AOB 引擎]
  P4a --> P4b[指针扫描]
  P4b --> P4c[Profile 导入导出 + UI]
  P4c --> P5a[InlineHook in Hook DLL]
  P5a --> P5b[Hook API + HookWindow]
  P5b --> P5c[AI 方案一键应用]
```

---

## 风险与约束

- **架构匹配**：x64 工具 + x64 游戏；Hook DLL 必须与目标进程同架构
- **反作弊**：注入可能触发游戏保护；UI 需明确风险提示
- **Detours + 调试器**：与硬件断点 `DebugActiveProcess` 可能冲突；Hook 前需停止调试会话（与 CE 类似）
- **指针扫描** 大数据量时耗时长；默认 maxLevel=4、结果上限，后台线程 + 进度条
- **Lua 脚本执行** 仍不在本阶段（规格 Lua 5.1 留阶段6）；Profile 可保存 AI 生成的 Lua 文本但不执行

## 验证清单

1. 注入 Hook DLL 成功 → GDI 绘制 UI 文本 → 捕获列表出现文本+地址
2. 像素矩形过滤生效（框外文本不出现）
3. 对 Found 地址做指针扫描 → 得到 Module+offset 链 → 重启游戏后 **解析** 仍指向正确值
4. AOB 扫描 `"48 8B ? 05"` 类模式 → 命中模块内地址
5. 导出 JSON → 另一实例导入 → 解析到地址列表
6. InlineHook 倍率写入：游戏内数值变为 2 倍（或锁定值生效）
7. `build.ps1` x64/x86 全通过
