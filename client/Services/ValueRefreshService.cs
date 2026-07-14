using System.Collections.ObjectModel;
using System.Windows.Controls;
using System.Windows.Threading;
using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public sealed class ValueRefreshService : IDisposable
{
    private const int FoundFullRefreshThreshold = 5000;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(800) };
    private int _pauseDepth;
    private MainWindow? _main;
    private ObservableCollection<AddressListItem>? _addressList;
    private ObservableCollection<ScanResultItem>? _foundResults;
    private DataGrid? _foundGrid;

    public void Bind(
        MainWindow main,
        ObservableCollection<AddressListItem> addressList,
        ObservableCollection<ScanResultItem> foundResults,
        DataGrid foundGrid)
    {
        _main = main;
        _addressList = addressList;
        _foundResults = foundResults;
        _foundGrid = foundGrid;
        _timer.Tick -= Timer_Tick;
        _timer.Tick += Timer_Tick;
        _timer.Start();
    }

    public void Pause() => Interlocked.Increment(ref _pauseDepth);

    public void Resume()
    {
        if (_pauseDepth > 0)
            Interlocked.Decrement(ref _pauseDepth);
    }

    public void Stop()
    {
        _timer.Stop();
        _timer.Tick -= Timer_Tick;
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_pauseDepth > 0) return;
        if (_main == null || _addressList == null || _foundResults == null || _foundGrid == null) return;
        if (!GmeNative.GME_IsAttached()) return;
        if (GmeNative.GME_IsScanRunning() || GmeNative.GME_IsSnapshotRunning()) return;

        foreach (var item in _addressList)
        {
            if (item.IsLocked)
            {
                if (GmeNative.GME_IsAttached())
                    AddressListWriteHelper.TryApply(item, out _);
            }
            else
                item.ValueText = ReadValueText(item.Address, item.ValueType);
        }

        RefreshFoundValues(_foundGrid, _foundResults);
    }

    private static void RefreshFoundValues(DataGrid grid, ObservableCollection<ScanResultItem> items)
    {
        if (items.Count == 0) return;

        var targets = new HashSet<ScanResultItem>();
        if (items.Count <= FoundFullRefreshThreshold)
        {
            foreach (var item in items)
                targets.Add(item);
        }
        else
        {
            foreach (var sel in grid.SelectedItems)
            {
                if (sel is ScanResultItem si)
                    targets.Add(si);
            }

            for (var i = 0; i < grid.Items.Count; i++)
            {
                if (grid.ItemContainerGenerator.ContainerFromIndex(i) is not DataGridRow row || !row.IsVisible)
                    continue;
                if (grid.Items[i] is ScanResultItem visible)
                    targets.Add(visible);
            }
        }

        foreach (var item in targets)
            item.ValueText = ReadValueText(item.Address, item.Raw.ValueType);
    }

    internal static string ReadValueText(ulong addr, GmeValueType type)
    {
        var size = GmeNative.GME_GetValueTypeSize(type);
        var buf = new byte[size];
        if (!GmeNative.GME_ReadMemory(addr, buf, size)) return "?";
        var r = new GmeScanResult { Address = addr, ValueType = type };
        if (size >= 1) r.Value.ByteVal = buf[0];
        if (size >= 2) r.Value.Int16Val = BitConverter.ToInt16(buf, 0);
        if (size >= 4) r.Value.Int32Val = BitConverter.ToInt32(buf, 0);
        if (size >= 8) r.Value.Int64Val = BitConverter.ToInt64(buf, 0);
        if (type == GmeValueType.Float && size >= 4) r.Value.FloatVal = BitConverter.ToSingle(buf, 0);
        if (type == GmeValueType.Double && size >= 8) r.Value.DoubleVal = BitConverter.ToDouble(buf, 0);
        return GmeNative.FormatValue(r);
    }

    public void Dispose() => Stop();
}
