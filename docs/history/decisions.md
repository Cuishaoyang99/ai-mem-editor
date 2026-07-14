# 关键决策摘要

| 决策 | 说明 |
|------|------|
| GUI 技术栈 | 规格为 Delphi VCL；实际采用 **C# WPF .NET 9**（本机无 Delphi） |
| 底层 API | 保持 `GameMemEngine.dll` + `gme_api.h` 不变 |
| 架构 | **x64 默认**；`build.ps1 -Arch x64`；禁止 x86 DLL 覆盖客户端 |
| Hook 架构 | 双 DLL：Engine（工具进程）+ **GameMemHook.dll**（注入目标） |
| GDI 溯源 | Detours Hook TextOutW/DrawTextW + 共享内存 IPC |
| Lua 引擎 | **MoonSharp.Interpreter.netcore**（非 CE 100% 兼容） |
| AI | DeepSeek API；Key 存 `%AppData%\GameMemTool\ai_config.json` |
| 函数拦截 Hook | Demo 级（整数返回值 × 倍率），文档已标注限制 |
| 迁移 | Git + `docs/history/` MD；Cursor 对话可选同路径恢复 |

## 从对话中识别的主题

（由 `export-history-md.ps1` 根据会话摘要自动追加）

- **AOB**: 2 session(s)
- **DeepSeek**: 4 session(s)
- **Delphi**: 3 session(s)
- **GME_**: 5 session(s)
- **Hook**: 1 session(s)
- **Lua**: 1 session(s)
- **WPF**: 2 session(s)
- **x64**: 2 session(s)