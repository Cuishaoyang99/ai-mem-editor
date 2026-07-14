---
name: CE风格界面改造
overview: 将 WPF 客户端重构为 Cheat Engine 经典布局（左侧扫描、右侧地址列表、底部内存/断点 Tab），新增 CE 风格进程选择对话框（应用程序过滤 + 程序图标），并为每个功能控件添加 ❓ 帮助说明。
todos:
  - id: ce-theme
    content: 新建 CeTheme.xaml + HelpButton 控件 + HelpTexts 文案库
    status: completed
  - id: process-picker
    content: 实现 ProcessEnumerator/ProcessIconHelper 与 ProcessPickerWindow（图标+应用程序过滤）
    status: completed
  - id: mainwindow-layout
    content: 重构 MainWindow 为 CE 布局：顶栏进程区 + 左扫描 + 右 Found + 底 Tab
    status: completed
  - id: help-wiring
    content: 为所有主要按钮/下拉框绑定 ❓ HelpButton 与全局帮助菜单
    status: completed
  - id: readme-update
    content: 更新 README 新界面操作说明并编译验证
    status: completed
isProject: false
---

# CE 风格界面改造计划

## 目标

- 主界面布局对齐 **Cheat Engine 经典结构**：进程栏 + 左扫描面板 + 右地址列表 + 底部查看区
- 进程选择改为 **独立对话框**（类似 CE「打开进程」），支持 **应用程序过滤** 与 **程序小图标**
- 每个主要按钮/控件旁增加 **❓**，点击弹出中文说明

## 当前状态

- 单页垂直堆叠布局：[`client/MainWindow.xaml`](client/MainWindow.xaml)
- 进程用 `ComboBox` 下拉，无图标：[`client/MainWindow.xaml.cs`](client/MainWindow.xaml.cs) 中 `RefreshProcesses()`
- 无帮助/Tooltip 体系

## 目标布局（CE 风格）

```mermaid
flowchart TB
    subgraph top [TopBar]
        OpenProc["打开进程 图标+名称"]
        Status["已附加 / PID / 架构"]
        HelpGlobal["全局帮助 ?"]
    end
    subgraph main [MainSplit]
        subgraph left [LeftScanPanel_约260px]
            ValueInput[数值]
            ValueType[类型 4字节/浮点等]
            ScanType[扫描类型 精确/未知/加密]
            FuzzyFilter[变化过滤]
            BtnFirst[First Scan 首次扫描]
            BtnNext[Next Scan 下一扫]
            EncSnap[加密扫 / 快照按钮组]
            Progress[进度 + Found 数量]
        end
        subgraph right [RightPanel]
            FoundList["Found 地址列表 DataGrid"]
        end
    end
    subgraph bottom [BottomTabs]
        TabMem[内存查看 Hex]
        TabBp[硬件断点溯源]
    end
    top --> main --> bottom
```

与 CE 的对应关系：

| CE | 本工具 |
|----|--------|
| 左上角电脑图标 → Open Process | 顶部「打开进程」按钮 → 弹出进程对话框 |
| 左侧 Value / Scan Type / First Scan | 左侧面板（宽度固定 ~260px） |
| 右侧 Found 列表 | 右侧 `DataGrid`（占满剩余宽度） |
| Memory View 区域 | 底部 Tab「内存查看」 |
| （本工具扩展）断点溯源 | 底部 Tab「硬件断点」 |

## 1. 进程选择对话框（含图标）

新建 [`client/Windows/ProcessPickerWindow.xaml`](client/Windows/ProcessPickerWindow.xaml)：

```
┌─ 打开进程 ─────────────────────────────┐
│ 筛选: [________]  ☑ 仅显示应用程序      │
│ ┌────────────────────────────────────┐ │
│ │ [icon] 名称      PID   窗口标题    │ │
│ │ [icon] notepad   1234  无标题-记事本│ │
│ └────────────────────────────────────┘ │
│              [打开]  [取消]  [刷新]     │
└────────────────────────────────────────┘
```

### 实现要点

新建 [`client/Services/ProcessEnumerator.cs`](client/Services/ProcessEnumerator.cs)：

- 使用 `System.Diagnostics.Process.GetProcesses()` 获取进程列表（比 DLL 枚举更适合 UI 层）
- **应用程序过滤**：`process.MainWindowHandle != IntPtr.Zero`（有可见窗口的进程，与 CE 默认行为一致）
- 可选「显示全部进程」取消勾选后显示系统进程
- 筛选框：按进程名 / PID / 窗口标题实时过滤

新建 [`client/Services/ProcessIconHelper.cs`](client/Services/ProcessIconHelper.cs)：

- 通过 `process.MainModule?.FileName` 或 `QueryFullProcessImageName` 获取 exe 路径
- 使用 `System.Drawing.Icon.ExtractAssociatedIcon` + 转为 WPF `ImageSource`（需引用 `System.Drawing.Common` NuGet 包）
- 图标缓存 `Dictionary<string, ImageSource>` 避免重复提取
- 无法读取路径的进程（权限不足）显示默认 exe 占位图标

`ProcessItem` 视图模型字段：

- `ImageSource Icon`, `string Name`, `uint Pid`, `string WindowTitle`, `string Path`, `bool Is64Bit`, `string ArchLabel`

主窗口改动：

- 移除顶部 `ComboBox` +「附加/刷新」
- 顶部改为：**打开进程** 按钮 + 当前进程名/PID 状态文本 + **分离** 按钮
- 双击进程列表行或点「打开」→ `GME_AttachProcess(pid)`

## 2. ❓ 帮助系统

新建 [`client/Controls/HelpButton.xaml`](client/Controls/HelpButton.xaml)：

- 小型圆形/方形按钮，Content=`?`，宽 22px
- 依赖属性 `HelpText`（中文说明）
- 点击弹出 `MessageBox` 或轻量 `Popup`/`ToolTip` 显示说明（推荐 `ToolTipService` + 点击固定 Popup，避免一闪而过）

新建 [`client/Help/HelpTexts.cs`](client/Help/HelpTexts.cs) 集中维护文案，例如：

| 控件 | 帮助文案（示例） |
|------|------------------|
| 打开进程 | 选择要修改内存的目标游戏/程序。建议选有窗口的应用程序。 |
| 首次扫描 | 在已知数值时搜索内存，等同 CE 的 First Scan。 |
| 下一扫 | 改变游戏内数值后，按「变化/不变/增大/减小」过滤，等同 CE 的 Next Scan。 |
| 加密扫 | 按 ×2、×4、偏移、异或等规则搜索加密后的内存值。 |
| 快照①/② | 捕捉内存变化，用于找不到固定数值的瞬时值。 |
| 内存查看 | 查看指定地址的 Hex 内容，双击地址列表可跳转。 |
| 硬件断点 | 在地址被读取/写入时中断，用于溯源数值来源（阶段1高级功能）。 |

布局方式：每个功能行使用 `Grid`，右侧放 `HelpButton`，例如：

```xml
<Grid ColumnDefinitions="Auto,*,Auto">
  <Button Grid.Column="0" Content="首次扫描" .../>
  <local:HelpButton Grid.Column="2" HelpText="..." />
</Grid>
```

顶部菜单增加 **帮助 → 界面说明**，打开汇总窗口列出所有功能。

## 3. 主界面 XAML 重构

修改 [`client/MainWindow.xaml`](client/MainWindow.xaml)：

**结构变更：**

```xml
<DockPanel>
  <!-- 顶部进程栏 DockPanel.Dock=Top -->
  <!-- 中间 Grid: Column0=260 扫描区, Column1=* 地址列表 -->
  <!-- 底部 TabControl DockPanel.Dock=Bottom Height=220 -->
</DockPanel>
```

**CE 风格视觉（轻量）：**

- 新建 [`client/Styles/CeTheme.xaml`](client/Styles/CeTheme.xaml)
- 背景 `#F0F0F0`，GroupBox 标题仿 CE，按钮高度 26px，扫描区按钮纵向排列（First / Next 上下或并排）
- 扫描类型 ComboBox 文案改为 CE 术语：**精确数值 / 未知初始数值 / 加密扫描**
- 地址列表标题行显示 `Found: N`（绑定扫描结果 Count）

**逻辑迁移**（[`client/MainWindow.xaml.cs`](client/MainWindow.xaml.cs)）：

- 删除 `CmbProcess` / `RefreshProcesses` / `BtnAttach` 相关代码
- 新增 `BtnOpenProcess_Click` → 显示 `ProcessPickerWindow` 对话框
- 断点相关控件移入 TabItem，事件处理保持不变
- `LoadScanResults` 后更新 `TxtFoundCount`

## 4. 项目配置

修改 [`client/GameMemTool.csproj`](client/GameMemTool.csproj)：

```xml
<PackageReference Include="System.Drawing.Common" Version="9.0.0" />
```

## 5. 文件清单

| 操作 | 文件 |
|------|------|
| 重构 | [`client/MainWindow.xaml`](client/MainWindow.xaml), [`client/MainWindow.xaml.cs`](client/MainWindow.xaml.cs) |
| 新建 | `client/Windows/ProcessPickerWindow.xaml(.cs)` |
| 新建 | `client/Services/ProcessEnumerator.cs`, `ProcessIconHelper.cs` |
| 新建 | `client/Controls/HelpButton.xaml(.cs)` |
| 新建 | `client/Help/HelpTexts.cs` |
| 新建 | `client/Styles/CeTheme.xaml` |
| 更新 | [`client/App.xaml`](client/App.xaml) 合并 CeTheme |
| 更新 | [`README.md`](README.md) 补充新 UI 使用说明 |

**不改动** `engine/` DLL：进程附加仍走 `GME_AttachProcess`，图标与窗口标题在 C# UI 层完成。

## 6. 验证步骤

1. 启动程序 → 点击「打开进程」→ 列表显示图标 + 应用程序
2. 筛选框输入游戏名 → 列表过滤正确
3. 选中进程打开 → 顶部显示进程名/PID
4. 左侧首次扫描 / 下一扫 → 右侧 Found 列表更新
5. 点击各 ❓ → 弹出对应中文说明
6. 底部 Tab 切换内存查看 / 硬件断点功能正常
