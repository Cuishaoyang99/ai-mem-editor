using System.IO;

namespace GameMemTool.Services;

public static class DllPeHelper
{
    public const ushort MachineAmd64 = 0x8664;
    public const ushort MachineI386 = 0x014C;

    public static bool TryGetPeMachine(string path, out ushort machine)
    {
        machine = 0;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs);
            if (fs.Length < 64) return false;
            fs.Seek(0x3C, SeekOrigin.Begin);
            var peOffset = br.ReadInt32();
            if (peOffset <= 0 || peOffset + 4 + 20 > fs.Length) return false;
            fs.Seek(peOffset, SeekOrigin.Begin);
            if (br.ReadUInt32() != 0x00004550) return false; // PE\0\0
            machine = br.ReadUInt16();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void ValidateForCurrentProcess(string path, string displayName)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"找不到 {displayName}:\n{path}");

        if (!TryGetPeMachine(path, out var machine))
            throw new InvalidOperationException($"无法读取 {displayName} 的 PE 头:\n{path}");

        var want64 = Environment.Is64BitProcess;
        var is64 = machine == MachineAmd64;
        var is86 = machine == MachineI386;

        if (want64 && !is64)
        {
            throw new InvalidOperationException(
                $"{displayName} 架构与程序不一致：当前为 64 位客户端，但 DLL 为 32 位。\n" +
                $"路径: {path}\n\n" +
                "请运行: powershell -ExecutionPolicy Bypass -File build.ps1 -Arch x64\n" +
                "切勿将 bin\\x86 下的 DLL 复制到客户端输出目录。");
        }

        if (!want64 && !is86)
        {
            throw new InvalidOperationException(
                $"{displayName} 架构与程序不一致：当前为 32 位客户端，但 DLL 为 64 位。\n" +
                $"路径: {path}");
        }
    }
}
