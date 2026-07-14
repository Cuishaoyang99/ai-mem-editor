# 新电脑：环境安装与项目恢复（按顺序执行）
# 详见 docs/迁移指南.md

Write-Host @"
=== 新电脑 Setup Checklist ===

1. 安装软件
   - Visual Studio 2022（工作负载：使用 C++ 的桌面开发）
   - .NET 9 SDK: https://dotnet.microsoft.com/download
   - Cursor: https://cursor.com

2. 获取项目（二选一）
   A) git clone <私有仓库URL> "C:\Users\Administrator\Desktop\project\数据修改"
   B) 从旧电脑拷贝 migration-backup\<时间戳> 后运行:
      powershell -File scripts\migration\restore-new-pc.ps1 `
        -BackupFolder "D:\backup\<时间戳>" `
        -ProjectPath "C:\Users\Administrator\Desktop\project\数据修改" `
        -SamePath

3. 恢复 Cursor 对话（可选）
   - 路径与旧电脑相同 + -SamePath：对话自动接上
   - 路径不同：手动复制 cursor-project\agent-transcripts 到新 Cursor 项目目录

4. 验证
   powershell -File scripts\migration\verify-new-pc.ps1

5. 运行（管理员）
   client\bin\Release\net9.0-windows\GameMemTool.exe

"@ -ForegroundColor Cyan
