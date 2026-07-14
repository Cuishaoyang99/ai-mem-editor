# AI 游戏内存修改器 (ai-mem-editor)

面向单机游戏的内存扫描与修改工具：类 Cheat Engine 布局 + DeepSeek AI 对话助手 + 游戏修改器。底层 C++ 引擎，上层 WPF 客户端。

**网页介绍：** https://cuishaoyang.com/ai-mem-editor  
**本仓库：** https://github.com/Cuishaoyang99/ai-mem-editor

## 功能

- 进程附加、内存读写、精确 / 模糊 / 加密扫描
- DeepSeek Tool-Calling AI 助手：对话驱动扫描、读写、指针/AOB、修改器管理
- 游戏修改器：分组、热键、开关型 / 数值型修改项
- Hex 查看器、地址列表、全局热键

## 技术栈

- C++（GameMemEngine.dll）
- C# / WPF（.NET 9）
- DeepSeek API（AI 助手）
- PowerShell 构建脚本

## 环境要求

- Windows 10 / 11 x64
- Visual Studio 2022（C++ 桌面开发）
- .NET 9 SDK

## 编译与运行

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Arch x64
```

以管理员身份运行生成的 `GameMemTool.exe`。用户文档见 `docs/` 目录。

## 隐私说明

API Key 仅保存在本机配置中。AI 请求会携带必要的内存上下文发送至 DeepSeek，请勿用于处理敏感数据。

## 免责声明

仅供单机游戏学习与研究。请勿用于破坏网络游戏公平性或违反法律法规的行为。
