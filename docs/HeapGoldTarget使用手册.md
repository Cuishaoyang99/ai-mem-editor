# HeapGoldTarget 使用手册

本手册说明如何用测试靶程序 **HeapGoldTarget**，配合 **GameMemTool** 完成：

1. 扫描并修改金币数值  
2. 把「能跨重启」的指针链保存到修改器  
3. 关掉靶程序再开，验证是否还能找到并改到同一逻辑地址  

靶程序路径：[`scripts/heap-gold-target/`](../scripts/heap-gold-target/)  
详细技术说明见同目录 [README.md](../scripts/heap-gold-target/README.md)。

---

## 一、它是什么、测什么

HeapGoldTarget 是一个小控制台程序，模拟游戏里的「堆上金币」：

| 概念 | 说明 |
|------|------|
| **Gold（真实值）** | 堆上的 `double`，改它控制台数字会变 |
| **Display（显示副本）** | 每 200ms 从 Gold 拷贝；只改 Display 会被刷回去 |
| **指针链** | `HeapGoldTarget.exe + RVA → +0x10 → +0x20`，重启后基址变，但 **RVA 和偏移不变** |

目标：验证 GameMemTool 能否像 Cheat Engine 一样，用 **模块名 + 静态偏移 + 偏移链** 在重启后重新算出 Gold 地址。

---

## 二、编译与启动靶程序

### 1. 编译（只需一次，或改代码后重编）

在项目根目录执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\heap-gold-target\build.ps1
```

产物：

```text
scripts\heap-gold-target\bin\x64\HeapGoldTarget.exe
```

### 2. 启动

双击或命令行运行上述 exe。窗口会打印类似：

```text
=== HeapGoldTarget (pointer-chain test) ===
PID=15680
Module=HeapGoldTarget.exe
ModuleBase=0x7FF73F870000
RootStaticRVA=0x5178
GoldAddr=0x269E1490020
DisplayAddr=0x269E1490028

expected_chain = HeapGoldTarget.exe+0x5178 -> +0x10 -> +0x20

Gold=1234.0  Display=1234.0
```

**请先抄下或截图这几项**（验收要用）：

- `PID`
- `RootStaticRVA`（例如 `5178`，跨重启应不变）
- `GoldAddr` / `DisplayAddr`（绝对地址，重启后会变）
- `expected_chain`

### 3. 靶程序按键

| 键 | 作用 |
|----|------|
| `a` | 真实金币 +100 |
| `s` | 真实金币 -50 |
| `w` | 只写 Display=99999（会被刷回，用来测「改了没效果」） |
| `t` | 开关后台读 Gold（给访问断点用） |
| `r` | 重新打印全部地址信息 |
| `q` | 退出 |

---

## 三、在 GameMemTool 里附加进程

1. **以管理员身份**运行 GameMemTool（Release 一般在 `client\bin\Release\net9.0-windows\`）。  
2. 点顶部 **加载进程**，在列表里找到 **HeapGoldTarget**（或按 PID 找）。  
3. 附加成功后，状态栏应显示已附加。

---

## 四、流程 A：扫描 → 改值 → 看效果（本次会话）

适合先确认「能扫到、能改动」。

### 步骤

1. 扫描区选择数值类型：**Double（双精度）**。  
2. 扫描方式：**精确数值**，值填控制台当前的 `Gold`（默认 `1234`；若你按过 `a`/`s`，填当前显示值）。  
3. 点扫描 → Found 列表里应出现与控制台 `GoldAddr` **相同**的地址。  
4. 把该行 **添加到地址列表**。  
5. 在地址列表中 **双击「数值」列**（或右键 → 修改数值），改成例如 `8888`。  
6. 看靶程序窗口：`Gold` 和 `Display` 都应变成约 `8888`。

### 通过标准

- Found 地址 = 控制台 `GoldAddr`  
- 改值后控制台数字跟着变  

### 注意

- 只保存「绝对地址 / static」到修改器 → **重启靶程序后会失效**（ASLR）。  
- 要跨重启，必须走下面的 **指针链保存**。

---

## 五、流程 B：保存「跨重启」指针链（推荐）

控制台已经给出标准链，最快验收集方式是 **按打印结果手填 pointer**。

### B1. 手动保存指针链（最稳、最快）

1. 确认控制台有：`expected_chain = HeapGoldTarget.exe+0xXXXX -> +0x10 -> +0x20`。  
2. 在 GameMemTool 中打开 **游戏修改器**（或让 AI 调用 `save_game_mod`）。  
3. 新增/保存一项，关键字段填：

| 字段 | 填什么 |
|------|--------|
| 名称 | 例如 `测试金币` |
| 解析类型 | **pointer** |
| 模块 | `HeapGoldTarget.exe` |
| 基址偏移 | 控制台的 `RootStaticRVA`（如 `5178`，不要带 `0x` 或带均可，按界面习惯） |
| 偏移链 | `0x10`，`0x20`（两级） |
| 数值类型 | **Double** |
| 目标值 | 例如 `9999` |
| 类型 | value 或 toggle（锁定可勾 continuous） |
| 启用 | 先 **关闭**，保存后再手动勾选测试 |

4. 保存后，在修改器里 **勾选启用** 该项。  
5. 看靶程序：`Gold` 应变为目标值。

等价于引擎解链：

```text
ModuleBase + RootStaticRVA  → 读出 World*
World* + 0x10               → 读出 Player*
Player* + 0x20              → 得到 Gold 地址，再写入
```

### B2. 用 AI 走 CE 溯源（练工具链）

在 AI 助手里说明：「已附加 HeapGoldTarget，金币 Double，地址是控制台 GoldAddr，请 init_heap_trace 做指针链」。

推荐对话顺序：

1. 扫描/确认 `GoldAddr`  
2. `init_heap_trace`  
3. `trace_access_chain_step` → 在靶程序按 `a` 或 `s` → `wait_breakpoint` → `analyze_breakpoint_hit`（可多轮）  
4. 链应接近 `exe+RVA -> +0x10 -> +0x20`  
5. `export_pointer_chain_archive` → `save_game_mod(pointer, enabled=false)`  
6. 到修改器手动启用测试  

### B3. 只保存「本次会话地址」（对照实验）

地址列表右键 **保存到修改器**，若选 **static / 绝对地址**：

- **本次**附加期间可以改  
- **关掉 HeapGoldTarget 再开** 后，这项应 **失败或改错**（用来对比指针链的必要性）

---

## 六、流程 C：测「显示副本」改不动

1. 用控制台的 `DisplayAddr` 做精确扫描（值仍是当前 Display，一般与 Gold 相同），或直接对 Display 地址写值。  
2. 在地址列表把 Display 改成 `99999`，或在靶程序按 `w`。  
3. 观察：Display 可能闪一下，约 200ms 内又变回与 Gold 相同；**Gold 不变**。  
4. 结论：Display 不能当跨重启锁定目标；应对真实 `GoldAddr` 做指针链（或 AI 的 `start_display_trace` → `verify_candidate`）。

---

## 七、流程 D：关闭重启后是否还能改到（核心验收）

前提：已用 **流程 B** 保存好 **pointer** 项（模块 + RVA + `0x10,0x20`）。

### 步骤

1. 在靶程序按 `q` **退出**（或关掉窗口）。  
2. **再启动** `HeapGoldTarget.exe`（新 PID、新 ModuleBase、新 GoldAddr）。  
3. 按 `r` 看新 banner：  
   - `RootStaticRVA` 应与上次 **相同**（如仍是 `5178`）  
   - `GoldAddr` / `ModuleBase` **会变**  
4. 在 GameMemTool 里：  
   - 若仍显示旧进程，先断开，再 **加载进程** 附加新的 HeapGoldTarget  
5. 打开 **游戏修改器**，找到之前的 pointer 项：  
   - 勾选 **启用**，或改目标值后应用  
6. 看新靶程序窗口的 `Gold` / `Display`。

### 通过 / 失败

| 结果 | 含义 |
|------|------|
| Gold 变成你设的目标值 | **通过**：跨重启指针链可用 |
| 无变化或报错 | 检查模块名是否为 `HeapGoldTarget.exe`、RVA 是否抄错、偏移是否为 `0x10` 然后 `0x20`、类型是否为 Double；确认已附加到**新**进程 |
| 只有 static 项、没有 pointer | 预期会失败——请改用流程 B |

### 手工验算（可选）

新一轮 banner：

```text
新 ModuleBase + 旧 RootStaticRVA
  → 读指针 → +0x10 → 读指针 → +0x20
应等于新 banner 里的 GoldAddr
```

---

## 八、推荐最短验收路径（15 分钟）

1. 编译并启动 HeapGoldTarget，抄下 `RootStaticRVA` 与 `expected_chain`。  
2. GameMemTool 附加进程。  
3. Double 精确扫 `1234` → 改成 `7777` → 控制台确认。  
4. 按 B1 **手动保存 pointer**（`HeapGoldTarget.exe` + RVA + `0x10,0x20`）。  
5. 启用修改器项，确认 Gold 被改。  
6. **关掉再开**靶程序 → 重新附加 → 再启用同一项 → Gold 仍能被改。  

四步都过，即可认为「定位 + 保存 + 重启再定位」在本环境可用。

---

## 九、常见问题

**Q：扫描找不到 1234？**  
A：类型是否选了 Double；是否已按 `a`/`s` 改过值；是否附加错进程。

**Q：改了地址列表有数，控制台不变？**  
A：可能改到了 Display 或其它候选；对照控制台 `GoldAddr`。Display 会被刷回。

**Q：重启后 pointer 无效？**  
A：RVA 填错、偏移顺序反了、模块名不对、或仍连着旧 PID。用 `r` 对照新 banner。

**Q：一定要用 AI 断点吗？**  
A：不必。靶程序已打印标准链，手填 pointer 即可验收重启；AI/断点用于练自动溯源流程。

**Q：和真游戏有什么区别？**  
A：真游戏偏移未知、可能有反调试；靶程序偏移固定、可重复。真游戏仍要用 scan + 溯源找链，原理相同。

---

## 十、一键自动验收（引擎 API）

不点 UI，用与修改器相同的 `GME_ResolvePointerChain` + `GME_WriteMemory` 验证「解链改值 + 重启再改」：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\heap-gold-target\build.ps1
dotnet run --project scripts\heap-gold-target\smoke-resolve\SmokeResolve.csproj -c Release
```

通过时输出末尾为 `=== ALL PASS ===`。

## 十一、相关文档

- 靶程序说明：[scripts/heap-gold-target/README.md](../scripts/heap-gold-target/README.md)  
- 软件总说明：[使用说明.md](使用说明.md)  
- AI 堆溯源工具：[AI工具说明.md](AI工具说明.md)  
