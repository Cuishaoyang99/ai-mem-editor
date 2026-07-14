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
