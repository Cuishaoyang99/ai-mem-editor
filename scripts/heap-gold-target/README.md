# HeapGoldTarget — 指针链 / 显示副本验收靶

**完整中文操作手册（改值 / 保存 / 重启验证）** → [docs/HeapGoldTarget使用手册.md](../../docs/HeapGoldTarget使用手册.md)

专用 x64 控制台程序，用于验收 GameMemTool：

1. 堆金币定位（真实地址）
2. 显示副本（写了但被刷回）
3. **关闭重启后**仍能用 `module + RVA + offsets` 解链改值（ASLR）

不依赖任何商用游戏。

## 内存布局

```
g_worldRoot (模块静态指针, .data)
    → World*  (堆)
         +0x10 → Player*  (堆)
                      +0x20 → Gold (double)      ← 真实值
                      +0x28 → DisplayGold         ← 每 200ms 从 Gold 拷贝
```

引擎解链语义（与 `GameMemEngine` 一致）：

```
addr = ModuleBase + RootStaticRVA          // &g_worldRoot
ptr  = ReadQword(addr);  addr = ptr + 0x10 // → &World.player
ptr  = ReadQword(addr);  addr = ptr + 0x20 // → &Player.gold
```

控制台打印的 `expected_chain` 形如：

```text
HeapGoldTarget.exe+0xXXXX -> +0x10 -> +0x20
```

## 编译

需 VS2022/2019 C++ 工具链（与主工程相同）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\heap-gold-target\build.ps1
```

产物：

```text
scripts\heap-gold-target\bin\x64\HeapGoldTarget.exe
```

## 运行

```powershell
.\scripts\heap-gold-target\bin\x64\HeapGoldTarget.exe
```

按键：

| 键 | 作用 |
|----|------|
| `a` | Gold += 100 |
| `s` | Gold -= 50 |
| `w` | 只写 Display=99999（约 200ms 内被刷回） |
| `t` | 开关后台对 Gold 的读访问（便于访问断点） |
| `r` | 重打 banner（基址/RVA/链） |
| `q` | 退出 |

## 用 GameMemTool 验收

### 准备

1. 启动 `HeapGoldTarget.exe`，记下 `PID`、`GoldAddr`、`DisplayAddr`、`expected_chain`、`RootStaticRVA`
2. 管理员运行 GameMemTool，附加该进程

### 路径 B — 真实堆金币

1. `scan_memory` Exact，值=`1234`（或当前 Gold），类型 Double → Found 应含 `GoldAddr`
2. `write_memory` 改 Gold，确认控制台 Gold/Display 同步变化
3. `init_heap_trace` → `trace_access_chain_step` → 用户在靶程序按 `a`/`s`（或等后台 touch）→ `wait_breakpoint` → `analyze_breakpoint_hit`（可多轮）
4. 得到链应等于 `expected_chain`（允许模块名大小写差异）
5. `verify_pointer_chain_restart` / `export_pointer_chain_archive` → `save_game_mod(pointer, enabled=false)`

也可不走断点，直接按打印的链手填 `save_game_mod`：

- `resolve_type=pointer`
- `module=HeapGoldTarget.exe`
- `base_offset_hex=<RootStaticRVA>`
- `offsets=["0x10","0x20"]`
- `value_type=Double`

### 路径 A — 显示副本

1. 对 `DisplayAddr` 写入 `99999`（或靶内按 `w`）
2. 观察：Display 短暂变化后被刷回，Gold 不变
3. `init_heap_trace(ui_write_ineffective=true)` → `start_display_trace` → 触发刷新 → `analyze_breakpoint_hit` → `verify_candidate` 应落到 `GoldAddr`
4. 再走路径 B 的指针链步骤

### 重启后仍能定位（核心）

1. 已保存 pointer 修改项（上一步）
2. **关闭** HeapGoldTarget，再重新启动（基址会因 ASLR 变化）
3. GameMemTool 重新附加新 PID
4. `apply_game_mods` 或解链读/写 Gold
5. **通过**：控制台 Gold 被改且 Display 跟随；失败则核对 `base_offset_hex` 与 offsets 是否与新一轮 banner 的 RVA/链一致（RVA 跨重启应不变，绝对地址会变）

手动核对解链：

```text
新 ModuleBase（banner）+ 旧 RootStaticRVA → Read → +0x10 → Read → +0x20
应等于新 banner 的 GoldAddr
```

## 成功标准

| 检查项 | 通过条件 |
|--------|----------|
| 精确扫描 | Found 命中打印的 `GoldAddr` |
| 显示副本 | 写 `DisplayAddr` 后被刷回，Gold 不变 |
| 指针链 | 与 `expected_chain` 一致 |
| 重启解链 | 新进程下仍能改到 Gold，打印值变化 |
