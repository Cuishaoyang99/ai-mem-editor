using GameMemTool.Native;

namespace GameMemTool.Services;

public sealed class HeapInitResult
{
    public bool Ok { get; set; }
    public string AddressRole { get; set; } = "";
    public string ProcessName { get; set; } = "";
    public uint Pid { get; set; }
    public string AddressKind { get; set; } = "";
    public string Reason { get; set; } = "";
    public string NextAction { get; set; } = "";
}

public static class HeapAddressInitValidator
{
    public static HeapInitResult Validate(
        ulong address,
        GmeValueType valueType,
        string? processNameHint = null,
        uint? expectedPid = null,
        bool uiWriteIneffective = false)
    {
        var result = new HeapInitResult();
        if (!GmeNative.GME_IsAttached())
        {
            result.Reason = "未附加进程";
            return result;
        }

        result.Pid = GmeNative.GME_GetAttachedPid();
        if (expectedPid.HasValue && expectedPid.Value != 0 && expectedPid.Value != result.Pid)
        {
            result.Reason = $"PID 不匹配：期望 {expectedPid}，当前附加 {result.Pid}";
            return result;
        }

        result.ProcessName = processNameHint ?? "";
        result.AddressKind = AddressKindHelper.Classify(address, out _, out _);

        if (result.AddressKind == "module")
        {
            result.AddressRole = "module_data";
            result.Reason = "地址在模块映射内，可直接尝试 locate_stable_address，非典型堆动态地址";
            result.NextAction = "locate_stable_address";
            result.Ok = true;
            return result;
        }

        if (uiWriteIneffective)
        {
            result.AddressRole = "display_proxy";
            result.Reason = "堆地址且写入不影响 UI，判定为显示/代理副本，须先溯源真实堆地址";
            result.NextAction = "start_display_trace";
        }
        else
        {
            result.AddressRole = "heap_dynamic";
            result.Reason = "堆动态地址：禁止 static 硬编码跨重启，须 trace 静态基址+偏移链";
            result.NextAction = "trace_access_chain_step";
        }

        result.Ok = true;
        PointerChainTraceSession.Init(address, valueType, result.AddressRole, result.ProcessName, result.Pid);
        return result;
    }

    public static string FormatForAi(HeapInitResult r)
    {
        if (!r.Ok)
            return $"verdict=init_failed | reason={r.Reason}";

        if (r.AddressRole == "module_data")
        {
            return string.Join('\n', new[]
            {
                $"verdict=module_data | pid={r.Pid} | process={r.ProcessName}",
                $"address_kind={r.AddressKind} | must_trace_pointer_chain=false",
                $"reason={r.Reason}",
                $"next_action={r.NextAction}"
            });
        }

        return string.Join('\n', new[]
        {
            $"verdict={r.AddressRole} | pid={r.Pid} | process={r.ProcessName}",
            $"address_kind={r.AddressKind} | must_trace_pointer_chain=true | forbid_static_hardcode=true",
            $"goal=static_base+offsets | aslr=module_relative_only",
            $"reason={r.Reason}",
            $"next_action={r.NextAction}"
        });
    }
}
