# 开发历史（新电脑入口）

> **新电脑 Cursor 用法**：在新对话中输入 `@docs/history/README.md`，即可让 Agent 读取本项目完整开发脉络。

## 项目概览

- **名称**：AI 游戏内存修改工具（类 Cheat Engine）
- **结构**：`engine/` (GameMemEngine.dll) + `hook/` (GameMemHook.dll) + `client/` (WPF)
- **当前阶段**：阶段 1~6 主体已完成（扫描、AI、GDI、指针/AOB、Hook、热键、Lua）
- **构建**：`powershell -ExecutionPolicy Bypass -File build.ps1 -Arch x64`
- **运行**：`client\bin\Release\net9.0-windows\GameMemTool.exe`（管理员）

## 文档索引

| 文档 | 用途 |
|------|------|
| [timeline.md](timeline.md) | 阶段 1~6 计划与时间线 |
| [decisions.md](decisions.md) | 关键技术决策 |
| [config-snapshot.md](config-snapshot.md) | AppData 配置说明（脱敏） |
| [../plans/](../plans/) | 各阶段 Cursor 计划原文 |
| [../使用说明.md](../使用说明.md) | 用户操作指南 |
| [../迁移指南.md](../迁移指南.md) | 跨机迁移步骤 |

## Cursor 会话摘要（共 6 条）

| Session | Summary | Detail |
|---------|---------|--------|
| `2a0985c7-3ae...` | @AI游戏内存逆向修改工具-开发规格与技术总体规划（Cursor专用）.md 
我需要做一个软件，应用为单机游戏数... | [sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05.md](sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05.md) |
| `2a0985c7-3ae...` | Initial spec + Phase 1: @AI游戏内存逆向修改工具-开发规格与技术总体规划（Cursor专用）.md 
我需要做一个软件，应用为... | [sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05-01-bootstrap.md](sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05-01-bootstrap.md) |
| `2a0985c7-3ae...` | CE UI + scan UX: CE 风格界面改造计划

Implement the plan as specified, it is ... | [sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05-02-ce-ui.md](sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05-02-ce-ui.md) |
| `2a0985c7-3ae...` | Phase 2 AI: 开始阶段2的开发把 | [sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05-03-ai.md](sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05-03-ai.md) |
| `2a0985c7-3ae...` | Phase 3-5 GDI/Hook/Pointer: 开始执行阶段3，如果没问题就开始做4和5吧 | [sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05-04-hook.md](sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05-04-hook.md) |
| `2a0985c7-3ae...` | Cross-PC migration + history MD: 项目跨机迁移与保留 Cursor 开发记录

Implement the plan as specifi... | [sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05-06-migration.md](sessions/2a0985c7-3ae0-4a30-a862-ab9beab76e05-06-migration.md) |

## 继续开发建议

1. 阅读 [decisions.md](decisions.md) 了解已做选型
2. 当前任务计划见 [../plans/](../plans/)
3. Agent 约定见项目根 [AGENTS.md](../../AGENTS.md)

## 生成信息

- 脚本：`scripts/migration/export-history-md.ps1`
- Transcript 来源：C:\Users\Administrator\Desktop\project\数据修改\migration-backup\imported\20260626-182442\cursor-project\agent-transcripts
- Imported 备份：C:\Users\Administrator\Desktop\project\数据修改\migration-backup\imported\20260626-182442
- 生成时间：2026-06-26 18:30:19
