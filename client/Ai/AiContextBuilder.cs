using System.Text;
using GameMemTool.Models;
using GameMemTool.Native;
using GameMemTool.Services;

namespace GameMemTool.Ai;

public class AiContextBuilder
{
    public string BuildAddressFilterPrompt(
        ProcessEntry? process,
        string uiDisplayValue,
        GmeValueType valueType,
        GmeScanMode? scanMode,
        string changeDescription,
        IReadOnlyList<ScanResultItem> foundItems)
    {
        var cfg = AiConfigStorage.Load();
        var max = Math.Max(10, Math.Min(cfg.MaxFoundSamples, 200));
        var sb = new StringBuilder();
        sb.AppendLine("## 进程信息");
        if (process != null)
            sb.AppendLine($"进程: {process.Name}, PID: {process.Pid}, 架构: {process.ArchLabel}位, 窗口: {process.WindowTitle}");
        else
            sb.AppendLine("未附加进程");

        sb.AppendLine();
        sb.AppendLine("## 用户输入");
        sb.AppendLine($"UI显示数值: {uiDisplayValue}");
        sb.AppendLine($"数值类型: {valueType}");
        sb.AppendLine($"上次扫描模式: {scanMode?.ToString() ?? "未知"}");
        if (!string.IsNullOrWhiteSpace(changeDescription))
            sb.AppendLine($"数值变化规律: {changeDescription}");

        sb.AppendLine();
        sb.AppendLine($"## Found 地址采样 (最多 {max} 条，共 {foundItems.Count} 条)");
        sb.AppendLine("address | value | type | module+offset | protect | note | encRuleId");

        var take = Math.Min(foundItems.Count, max);
        for (var i = 0; i < take; i++)
        {
            var item = foundItems[i];
            var mod = item.ModuleName;
            var off = item.ModuleOffsetHex;
            var protect = "-";
            var nameSb = new StringBuilder(260);
            if (GmeNative.GME_QueryAddressInfo(item.Address, nameSb, 260, out var moduleOffset, out var prot))
            {
                if (string.IsNullOrEmpty(mod) || mod == "-")
                    mod = nameSb.ToString();
                if (moduleOffset > 0 && (string.IsNullOrEmpty(off) || off == ""))
                    off = $"+0x{moduleOffset:X}";
                protect = GmeNative.FormatProtect(prot);
            }

            sb.AppendLine(
                $"0x{item.Address:X} | {item.ValueText} | {item.TypeText} | {mod}{off} | {protect} | {item.Note} | {item.Raw.EncRuleId}");
        }

        sb.AppendLine();
        sb.AppendLine("请给出 Top3 最可信地址及分析。");
        return sb.ToString();
    }

    public string BuildBreakpointPrompt(GmeBpHitInfo hit, string uiDisplayValue)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## 断点命中信息");
        sb.AppendLine($"断点地址: 0x{hit.Address:X}");
        sb.AppendLine($"访问类型: {hit.Access}");
        sb.AppendLine($"UI显示数值(用户输入): {uiDisplayValue}");
        sb.AppendLine();
        sb.AppendLine("## 寄存器");
        sb.AppendLine($"RIP=0x{hit.Rip:X16} RAX=0x{hit.Rax:X16} RBX=0x{hit.Rbx:X16}");
        sb.AppendLine($"RCX=0x{hit.Rcx:X16} RDX=0x{hit.Rdx:X16} RSI=0x{hit.Rsi:X16}");
        sb.AppendLine($"RDI=0x{hit.Rdi:X16} RSP=0x{hit.Rsp:X16} RBP=0x{hit.Rbp:X16}");
        sb.AppendLine($"R8=0x{hit.R8:X16} R9=0x{hit.R9:X16} R10=0x{hit.R10:X16}");
        sb.AppendLine();
        sb.AppendLine("## 反汇编");
        foreach (var line in hit.GetDisasmLines())
            sb.AppendLine(line);
        sb.AppendLine();
        sb.AppendLine("## 调用栈");
        foreach (var line in hit.GetStackLines())
            sb.AppendLine(line);
        sb.AppendLine();
        sb.AppendLine("请分析加密/运算逻辑并给出根地址提示。");
        return sb.ToString();
    }

    public string BuildDiagnosisPrompt(
        ProcessEntry? process,
        string userQuestion,
        string uiDisplayValue,
        string? addressFilterSummary,
        string? breakpointSummary,
        IReadOnlyList<AddressListItem> addressList)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## 用户问题");
        sb.AppendLine(string.IsNullOrWhiteSpace(userQuestion) ? "修改无效 / 搜不到地址" : userQuestion);
        sb.AppendLine();
        sb.AppendLine($"UI显示数值: {uiDisplayValue}");
        if (process != null)
            sb.AppendLine($"进程: {process.Name} (PID {process.Pid})");
        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(addressFilterSummary))
        {
            sb.AppendLine("## 地址筛选摘要");
            sb.AppendLine(addressFilterSummary);
            sb.AppendLine();
        }
        if (!string.IsNullOrWhiteSpace(breakpointSummary))
        {
            sb.AppendLine("## 断点分析摘要");
            sb.AppendLine(breakpointSummary);
            sb.AppendLine();
        }

        if (addressList.Count > 0)
        {
            sb.AppendLine("## 地址列表");
            foreach (var item in addressList.Take(20))
                sb.AppendLine($"{item.Description} | 0x{item.Address:X} | {item.TypeText} | {item.ValueText}");
            sb.AppendLine();
        }

        sb.AppendLine("请给出诊断与修改方案推荐（指针/AOB/Lua 文本建议）。");
        return sb.ToString();
    }

    public string BuildKnownAddressPrompt(
        ProcessEntry? process,
        ulong targetAddress,
        GmeValueType valueTypeHint,
        string? description,
        string userQuestion)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## 进程信息");
        if (process != null)
            sb.AppendLine($"进程: {process.Name}, PID: {process.Pid}, 架构: {process.ArchLabel}位, 窗口: {process.WindowTitle}");
        else
            sb.AppendLine("未附加进程");

        sb.AppendLine();
        sb.AppendLine("## 目标地址（用户已知，非 Found 筛选）");
        sb.AppendLine($"地址: 0x{targetAddress:X}");
        sb.AppendLine($"用户标注类型: {valueTypeHint}");
        if (!string.IsNullOrWhiteSpace(description))
            sb.AppendLine($"描述: {description}");

        var nameSb = new StringBuilder(260);
        if (GmeNative.GME_QueryAddressInfo(targetAddress, nameSb, 260, out var moduleOffset, out var protect))
        {
            sb.AppendLine($"模块: {nameSb}");
            sb.AppendLine($"模块偏移: +0x{moduleOffset:X}");
            sb.AppendLine($"内存保护: {GmeNative.FormatProtect(protect)}");
        }
        else
        {
            sb.AppendLine("模块/保护: 无法查询（可能未附加或地址无效）");
        }

        sb.AppendLine();
        sb.AppendLine("## 当前内存值（多类型解读）");
        AppendMultiTypeValues(sb, targetAddress);

        sb.AppendLine();
        sb.AppendLine("## 周边 Hex 快照 (目标 ±64 字节)");
        AppendHexSnapshot(sb, targetAddress, 64);

        sb.AppendLine();
        sb.AppendLine("## 用户问题");
        sb.AppendLine(string.IsNullOrWhiteSpace(userQuestion)
            ? "请分析该已知地址是否可直接修改，并推荐稳定指针链/AOB/Lua 方案。"
            : userQuestion);

        sb.AppendLine();
        sb.AppendLine("请针对该单一目标地址给出诊断与修改方案。");
        return sb.ToString();
    }

    private static void AppendMultiTypeValues(StringBuilder sb, ulong address)
    {
        var buf = new byte[8];
        if (!GmeNative.GME_ReadMemory(address, buf, 8))
        {
            sb.AppendLine("读取失败");
            return;
        }

        sb.AppendLine($"Byte: {buf[0]}");
        if (address + 2 <= ulong.MaxValue)
            sb.AppendLine($"Int16: {BitConverter.ToInt16(buf, 0)}");
        sb.AppendLine($"Int32: {BitConverter.ToInt32(buf, 0)}");
        sb.AppendLine($"Int64: {BitConverter.ToInt64(buf, 0)}");
        sb.AppendLine($"Float: {BitConverter.ToSingle(buf, 0):G9}");
        sb.AppendLine($"Double: {BitConverter.ToDouble(buf, 0):G17}");
    }

    private static void AppendHexSnapshot(StringBuilder sb, ulong center, int radius)
    {
        if (center < (ulong)radius)
        {
            sb.AppendLine("地址过低，无法读取完整快照");
            return;
        }

        var start = center - (ulong)radius;
        var size = (uint)(radius * 2);
        var buf = new byte[size];
        if (!GmeNative.GME_ReadMemory(start, buf, size))
        {
            sb.AppendLine("Hex 读取失败");
            return;
        }

        for (var row = 0; row < size; row += 16)
        {
            var addr = start + (ulong)row;
            sb.Append($"0x{addr:X16}  ");
            for (var i = 0; i < 16 && row + i < size; i++)
            {
                var mark = addr + (ulong)i == center ? "*" : " ";
                sb.Append($"{mark}{buf[row + i]:X2} ");
            }
            sb.AppendLine();
        }
    }

}
