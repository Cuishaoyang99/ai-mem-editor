using System.Collections.ObjectModel;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GameMemTool;
using GameMemTool.Ai;
using GameMemTool.Models;
using GameMemTool.Native;
using GameMemTool.Services;
using GameMemTool.Windows;

namespace GameMemTool.Controls;

public partial class AiChatPanel : UserControl
{
    private MainWindow? _main;
    private readonly ObservableCollection<ChatBubble> _bubbles = [];
    private readonly List<ChatMessageDto> _history = [];
    private AiAgentService? _agent;
    private CancellationTokenSource? _cts;
    private bool _hitRoundLimit;
    private string? _pendingPlan;
    private int _runGeneration;
    private bool _suppressCancelBubble;
    private TaskCompletionSource<bool>? _writeConfirmTcs;

    public AiChatPanel()
    {
        InitializeComponent();
        MessagesItems.ItemsSource = _bubbles;
    }

    public void Initialize(MainWindow main)
    {
        _main = main;
        ShowWelcomeIfEmpty();
    }

    public void ShowWelcomeIfEmpty()
    {
        if (_bubbles.Count > 0) return;
        AddBubble(
            "你好，我是 AI 助手。我可以：\n" +
            "• 分析地址、诊断「为什么改不了」\n" +
            "• 做 pointer/AOB 扫描并保存到游戏修改器\n" +
            "• 配合上方 chip：查地址、保存修改、写断点等\n\n" +
            "从左侧地址列表右键或拖入一行即可提问。\n" +
            "请先在「工具 → AI 设置」配置 DeepSeek API Key。",
            isUser: false);
    }

    public void FocusInput() => TxtInput.Focus();

    public void StartWorkflow(string prompt)
    {
        EnsureMain();
        if (!GmeNative.GME_IsAttached())
        {
            MessageBox.Show("建议先加载目标进程，以便 AI 调用扫描与读写工具。", "修改向导",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        _main!.EnsureAiPanelVisible();
        SendMessage(prompt, prependOnFirstTurn: true, skipPlanPhase: true);
        FocusInput();
    }

    public void StartWithAddressContext(ulong addr, GmeValueType type, string? description)
    {
        EnsureMain();
        var userQuestion = string.IsNullOrWhiteSpace(description)
            ? "请分析该地址是否可直接修改，并推荐稳定 pointer/AOB 方案。"
            : $"请分析该地址（{description}）是否可直接修改，并推荐稳定 pointer/AOB 方案。";
        var context = new AiContextBuilder().BuildKnownAddressPrompt(
            _main!.GetAttachedProcess(), addr, type, description, userQuestion);
        SendMessage(context, prependOnFirstTurn: false);
    }

    public void AttachAddressContext(AddressListItem item) =>
        TxtInput.Text = BuildAddressDropPreview(item);

    public void AskDiagnoseWriteFailure(AddressListItem item) =>
        SendMessage(
            $"请对地址 {item.AddressHex}（{item.ValueType}）调用 diagnose_write_failure，说明为什么可能改不了并给出可行方案。");

    public void AskRecommendStableMod(AddressListItem item)
    {
        var desc = string.IsNullOrWhiteSpace(item.Description) ? item.AddressHex : item.Description;
        SendMessage(
            $"请为地址 {item.AddressHex}（{item.ValueType}={item.ValueText}，{desc}）推荐稳定的 pointer 或 AOB 修改方案，并说明是否可直接静态写入。");
    }

    private void EnsureMain()
    {
        if (_main == null)
            throw new InvalidOperationException("AiChatPanel 尚未初始化。");
    }

    private static string BuildAddressDropPreview(AddressListItem item) => item.AddressHex;

    private bool IsRequestActive => _cts is { IsCancellationRequested: false };

    private void CancelActiveRequest(bool suppressCancelBubble = false)
    {
        _suppressCancelBubble = suppressCancelBubble;
        _runGeneration++;
        try { _cts?.Cancel(); } catch { /* already disposed */ }
        _cts?.Dispose();
        _cts = null;
        SetRequestActive(false);
    }

    private void SetRequestActive(bool active)
    {
        BtnSend.IsEnabled = !active;
        BtnStop.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RootGrid_DragOver(object sender, DragEventArgs e)
    {
        if (AddressListDragDrop.TryGetPayload(e.Data, out _))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
            RootGrid.Background = new SolidColorBrush(Color.FromRgb(0xE3, 0xF2, 0xFD));
            TxtDropHint.Visibility = Visibility.Visible;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private void RootGrid_DragLeave(object sender, DragEventArgs e)
    {
        RootGrid.Background = Brushes.Transparent;
        TxtDropHint.Visibility = Visibility.Collapsed;
    }

    private void RootGrid_Drop(object sender, DragEventArgs e)
    {
        RootGrid_DragLeave(sender, e);
        if (!AddressListDragDrop.TryGetPayload(e.Data, out var item)) return;
        AttachAddressContext(item);
        FocusInput();
        TxtInput.CaretIndex = TxtInput.Text.Length;
    }

    private void ChipQueryAddr_Click(object sender, RoutedEventArgs e)
    {
        EnsureMain();
        var item = _main!.GetSelectedAddressListItem();
        if (item == null)
        {
            MessageBox.Show("请先在地址列表中选择一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        StartWithAddressContext(item.Address, item.ValueType, item.Description);
    }

    private void ChipModWizard_Click(object sender, RoutedEventArgs e)
    {
        EnsureMain();
        var owner = Window.GetWindow(this) ?? _main;
        var dlg = new ModWorkflowPickerWindow(StartWorkflow) { Owner = owner };
        dlg.ShowDialog();
    }

    private void ChipSaveGoldMods_Click(object sender, RoutedEventArgs e) =>
        SendMessage(
            AiWorkflowPlaybooks.BuildPrompt("infinite_gold", "锁金币",
                "金币地址若已确认：scan 验证 → save toggle continuous enabled=false。禁止 hook_multiply 余额。"),
            skipPlanPhase: true);

    private void ChipIncomeMultiplier_Click(object sender, RoutedEventArgs e) =>
        SendMessage(
            AiWorkflowPlaybooks.BuildPrompt("income_multiplier", "多倍收入",
                "请先 list_game_mods。Unity 游戏 aob_scan GameAssembly → save hook_func enabled=false。禁止 inject_hook 与余额 hook_multiply。"),
            skipPlanPhase: true);

    private void ChipWriteBpTrace_Click(object sender, RoutedEventArgs e) =>
        SendMessage(
            "对已确认的金币/经验地址：start_debug_session → set_hw_breakpoint(access=write) → 请我在游戏中触发一次写入 → wait_breakpoint → locate_code_aob → save_game_mod(mod_kind=hook_func, enabled=false)。禁止 hook_set_intercept 即时 Hook；勿对数据地址 re-locate。超时则 save toggle 锁数值。",
            skipPlanPhase: true);

    private void ChipDiagnose_Click(object sender, RoutedEventArgs e)
    {
        EnsureMain();
        var item = _main!.GetSelectedAddressListItem();
        if (item == null)
        {
            MessageBox.Show("请先在地址列表中选择一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        SendMessage(
            $"请对地址 {item.AddressHex}（{item.ValueType}）调用 diagnose_write_failure，说明为什么可能改不了并给出可行方案。");
    }

    private void ChipSaveToMod_Click(object sender, RoutedEventArgs e)
    {
        EnsureMain();
        var item = _main!.GetSelectedAddressListItem();
        if (item == null)
        {
            MessageBox.Show("请先在地址列表中选择一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        SendMessage(
            $"请将地址列表选中行处理：堆地址跨重启须 init_heap_trace → 指针链溯源 → save_game_mod(pointer)；模块内数据可 locate_stable_address；仅本次会话试玩用 save_address_to_mod（static）。地址 {item.AddressHex} {item.ValueType}={item.ValueText}。询问功能名、分组，确认 user_goal。");
    }

    private void ChipListMods_Click(object sender, RoutedEventArgs e) =>
        SendMessage("请调用 list_game_mods 列出当前游戏修改器中的所有修改项（include_technical=false），按分组简要说明。");

    private void ChipApplyMods_Click(object sender, RoutedEventArgs e) =>
        SendMessage("请调用 apply_game_mods 应用当前已启用的修改项，并报告每项是否成功。");

    private void BtnCopyAllChat_Click(object sender, RoutedEventArgs e) => CopyAllChatToClipboard();

    private void ChatScroll_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            CopyAllChatToClipboard();
            e.Handled = true;
        }
    }

    private void CopyAllChatToClipboard()
    {
        if (_bubbles.Count == 0) return;
        var sb = new StringBuilder();
        foreach (var bubble in _bubbles)
        {
            var label = bubble.IsUser
                ? "用户"
                : bubble.IsToolCall
                    ? "工具"
                    : bubble.IsRoundInfo
                        ? "轮次"
                        : "助手";
            sb.AppendLine($"[{label}]");
            sb.AppendLine(bubble.Text);
            sb.AppendLine();
        }
        Clipboard.SetText(sb.ToString().TrimEnd());
    }

    private void BtnResetChat_Click(object sender, RoutedEventArgs e)
    {
        CancelActiveRequest(suppressCancelBubble: true);
        _agent = null;
        _history.Clear();
        _bubbles.Clear();
        TxtInput.Text = "";
        _hitRoundLimit = false;
        _pendingPlan = null;
        CompleteWriteConfirm(false);
        BtnContinue.Visibility = Visibility.Collapsed;
        BtnExecutePlan.Visibility = Visibility.Collapsed;
        TxtContextSummary.Text = "";
        FocusInput();
        ShowWelcomeIfEmpty();
    }

    private void BtnStop_Click(object sender, RoutedEventArgs e)
    {
        if (!IsRequestActive) return;
        CancelActiveRequest(suppressCancelBubble: true);
        AddBubble("已取消", isUser: false);
    }

    private async void BtnExecutePlan_Click(object sender, RoutedEventArgs e) =>
        await RunExecutePlanAsync().ConfigureAwait(true);

    private async void BtnContinue_Click(object sender, RoutedEventArgs e) =>
        await RunAgentContinueAsync().ConfigureAwait(true);

    private async void BtnSend_Click(object sender, RoutedEventArgs e)
    {
        var text = TxtInput.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;
        TxtInput.Text = "";
        await SendMessageAsync(text).ConfigureAwait(true);
    }

    private void SendMessage(string text, bool prependOnFirstTurn = true, bool skipPlanPhase = false) =>
        _ = SendMessageAsync(text, prependOnFirstTurn, skipPlanPhase);

    private AiAgentService EnsureAgent()
    {
        _agent ??= new AiAgentService(_main!);
        _agent.WriteMemoryConfirmAsync = ConfirmWriteMemoryAsync;
        return _agent;
    }

    private Task<bool> ConfirmWriteMemoryAsync(AiWriteMemoryConfirmRequest request, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _writeConfirmTcs = tcs;
        ct.Register(() => tcs.TrySetResult(false));

        Dispatcher.Invoke(() =>
        {
            TxtWriteConfirm.Text = $"AI 请求 {request.Summary}。确认写入游戏内存？";
            WriteConfirmPanel.Visibility = Visibility.Visible;
            BtnConfirmWrite.IsEnabled = true;
            BtnCancelWrite.IsEnabled = true;
        });

        return tcs.Task;
    }

    private void CompleteWriteConfirm(bool approved)
    {
        WriteConfirmPanel.Visibility = Visibility.Collapsed;
        _writeConfirmTcs?.TrySetResult(approved);
        _writeConfirmTcs = null;
    }

    private void BtnConfirmWrite_Click(object sender, RoutedEventArgs e) => CompleteWriteConfirm(true);

    private void BtnCancelWrite_Click(object sender, RoutedEventArgs e) => CompleteWriteConfirm(false);

    private string? ConfiguredProxy => AiConfigStorage.Load().ProxyUrl;

    private Progress<AiProgressEvent> CreateProgress(int generation, ThinkingBubbleHolder holder) =>
        new(ev =>
        {
            Dispatcher.Invoke(() =>
            {
                if (generation != _runGeneration) return;
                if (holder.Bubble != null)
                {
                    _bubbles.Remove(holder.Bubble);
                    holder.Bubble = null;
                }
                AddToolBubble(ev);
            });
        });

    private sealed class ThinkingBubbleHolder
    {
        public ChatBubble? Bubble;
    }

    private async Task SendMessageAsync(string text, bool prependOnFirstTurn = true, bool skipPlanPhase = false)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (IsRequestActive)
        {
            AddBubble("上一轮仍在执行，请稍候或点「停止」/「新对话」取消。", isUser: false);
            return;
        }

        EnsureMain();
        if (prependOnFirstTurn && _history.Count == 0)
            UpdateContextSummary();

        AddBubble(text, isUser: true);
        BtnContinue.Visibility = Visibility.Collapsed;
        BtnExecutePlan.Visibility = Visibility.Collapsed;
        _hitRoundLimit = false;
        _pendingPlan = null;
        ChatBubble? thinking = AddBubble("思考中…", isUser: false, isThinking: true);
        var thinkingHolder = new ThinkingBubbleHolder { Bubble = thinking };
        var myGeneration = _runGeneration;
        _cts = new CancellationTokenSource();
        SetRequestActive(true);
        var progress = CreateProgress(myGeneration, thinkingHolder);

        try
        {
            var result = await EnsureAgent().RunAsync(
                _history, text, _cts.Token, prependOnFirstTurn, progress, skipPlanPhase).ConfigureAwait(true);
            if (myGeneration != _runGeneration) return;
            if (thinkingHolder.Bubble != null)
                _bubbles.Remove(thinkingHolder.Bubble);
            AddBubble(result.Text, isUser: false);
            if (result.PendingPlan)
            {
                _pendingPlan = result.PlanText ?? result.Text;
                BtnExecutePlan.Visibility = Visibility.Visible;
            }
            if (result.HitRoundLimit)
            {
                _hitRoundLimit = true;
                BtnContinue.Visibility = Visibility.Visible;
            }
        }
        catch (OperationCanceledException)
        {
            if (myGeneration != _runGeneration || _suppressCancelBubble)
            {
                _suppressCancelBubble = false;
                if (thinkingHolder.Bubble != null)
                    _bubbles.Remove(thinkingHolder.Bubble);
                return;
            }
            if (thinkingHolder.Bubble != null)
                _bubbles.Remove(thinkingHolder.Bubble);
            AddBubble("已取消", isUser: false);
        }
        catch (Exception ex)
        {
            if (myGeneration != _runGeneration) return;
            if (thinkingHolder.Bubble != null)
                _bubbles.Remove(thinkingHolder.Bubble);
            AddBubble($"错误: {DeepSeekClient.FormatRequestError(ex, ConfiguredProxy, forChat: true)}", isUser: false);
        }
        finally
        {
            if (myGeneration == _runGeneration)
            {
                SetRequestActive(false);
                _cts?.Dispose();
                _cts = null;
                ScrollToEnd();
            }
        }
    }

    private async Task RunExecutePlanAsync()
    {
        if (string.IsNullOrWhiteSpace(_pendingPlan)) return;
        if (IsRequestActive)
        {
            AddBubble("上一轮仍在执行，请稍候或点「停止」/「新对话」取消。", isUser: false);
            return;
        }

        EnsureMain();
        var plan = _pendingPlan;
        _pendingPlan = null;
        BtnExecutePlan.Visibility = Visibility.Collapsed;
        ChatBubble? thinking = AddBubble("执行计划中…", isUser: false, isThinking: true);
        var thinkingHolder = new ThinkingBubbleHolder { Bubble = thinking };
        var myGeneration = _runGeneration;
        _cts = new CancellationTokenSource();
        SetRequestActive(true);
        var progress = CreateProgress(myGeneration, thinkingHolder);

        try
        {
            var result = await EnsureAgent().ExecutePlanAsync(_history, plan!, _cts.Token, progress).ConfigureAwait(true);
            if (myGeneration != _runGeneration) return;
            if (thinkingHolder.Bubble != null)
                _bubbles.Remove(thinkingHolder.Bubble);
            AddBubble(result.Text, isUser: false);
            if (result.HitRoundLimit)
            {
                _hitRoundLimit = true;
                BtnContinue.Visibility = Visibility.Visible;
            }
        }
        catch (OperationCanceledException)
        {
            if (myGeneration != _runGeneration || _suppressCancelBubble)
            {
                _suppressCancelBubble = false;
                if (thinkingHolder.Bubble != null)
                    _bubbles.Remove(thinkingHolder.Bubble);
                return;
            }
            if (thinkingHolder.Bubble != null)
                _bubbles.Remove(thinkingHolder.Bubble);
            AddBubble("已取消", isUser: false);
        }
        catch (Exception ex)
        {
            if (myGeneration != _runGeneration) return;
            if (thinkingHolder.Bubble != null)
                _bubbles.Remove(thinkingHolder.Bubble);
            AddBubble($"错误: {DeepSeekClient.FormatRequestError(ex, ConfiguredProxy, forChat: true)}", isUser: false);
        }
        finally
        {
            if (myGeneration == _runGeneration)
            {
                SetRequestActive(false);
                _cts?.Dispose();
                _cts = null;
                ScrollToEnd();
            }
        }
    }

    private async Task RunAgentContinueAsync()
    {
        if (!_hitRoundLimit) return;
        if (IsRequestActive)
        {
            AddBubble("上一轮仍在执行，请稍候或点「停止」/「新对话」取消。", isUser: false);
            return;
        }

        EnsureMain();
        _hitRoundLimit = false;
        BtnContinue.Visibility = Visibility.Collapsed;
        ChatBubble? thinking = AddBubble("继续执行中…", isUser: false, isThinking: true);
        var thinkingHolder = new ThinkingBubbleHolder { Bubble = thinking };
        var myGeneration = _runGeneration;
        _cts = new CancellationTokenSource();
        SetRequestActive(true);
        var progress = CreateProgress(myGeneration, thinkingHolder);

        try
        {
            var result = await EnsureAgent().ContinueAsync(_history, _cts.Token, progress).ConfigureAwait(true);
            if (myGeneration != _runGeneration) return;
            if (thinkingHolder.Bubble != null)
                _bubbles.Remove(thinkingHolder.Bubble);
            AddBubble(result.Text, isUser: false);
            if (result.HitRoundLimit)
            {
                _hitRoundLimit = true;
                BtnContinue.Visibility = Visibility.Visible;
            }
        }
        catch (OperationCanceledException)
        {
            if (myGeneration != _runGeneration || _suppressCancelBubble)
            {
                _suppressCancelBubble = false;
                if (thinkingHolder.Bubble != null)
                    _bubbles.Remove(thinkingHolder.Bubble);
                return;
            }
            if (thinkingHolder.Bubble != null)
                _bubbles.Remove(thinkingHolder.Bubble);
            AddBubble("已取消", isUser: false);
        }
        catch (Exception ex)
        {
            if (myGeneration != _runGeneration) return;
            if (thinkingHolder.Bubble != null)
                _bubbles.Remove(thinkingHolder.Bubble);
            AddBubble($"错误: {DeepSeekClient.FormatRequestError(ex, ConfiguredProxy, forChat: true)}", isUser: false);
        }
        finally
        {
            if (myGeneration == _runGeneration)
            {
                SetRequestActive(false);
                _cts?.Dispose();
                _cts = null;
                ScrollToEnd();
            }
        }
    }

    private void UpdateContextSummary()
    {
        EnsureMain();
        var sb = new StringBuilder();
        var proc = _main!.GetAttachedProcess();
        if (proc != null)
            sb.AppendLine($"进程: {proc.Name} PID={proc.Pid}");
        var found = _main.BuildFoundContextSummary(8);
        if (!string.IsNullOrWhiteSpace(found))
            sb.AppendLine(found);
        var tools = new AiMemoryTools(_main);
        var mods = tools.BuildModifierContextPrefix();
        if (!string.IsNullOrWhiteSpace(mods))
            sb.AppendLine(mods);
        TxtContextSummary.Text = sb.ToString().TrimEnd();
    }

    private void TxtInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
        {
            e.Handled = true;
            BtnSend_Click(sender, e);
        }
    }

    private void BubbleText_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is TextBox tb && !tb.IsKeyboardFocusWithin)
            tb.Focus();
    }

    private void BubbleText_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            e.Handled = true;
    }

    private void CopyBubbleText_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Parent: ContextMenu { PlacementTarget: TextBox tb } })
            return;

        var text = !string.IsNullOrEmpty(tb.SelectedText) ? tb.SelectedText : tb.Text;
        if (!string.IsNullOrEmpty(text))
            Clipboard.SetText(text);
    }

    private void AddBubbleToAddressList_Click(object sender, RoutedEventArgs e)
    {
        if (_main == null) return;
        if (sender is not MenuItem { Parent: ContextMenu { PlacementTarget: TextBox tb } })
            return;

        var text = !string.IsNullOrEmpty(tb.SelectedText) ? tb.SelectedText : GetTextBoxLineAtMouse(tb);
        var entries = AddressLineParser.ParseText(text);
        if (entries.Count == 0 && string.IsNullOrEmpty(tb.SelectedText))
            entries = AddressLineParser.ParseText(tb.Text);

        if (entries.Count == 0)
        {
            MessageBox.Show("未能解析地址。请选中含 0x… 的文本，或在工具结果行上右键。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var added = _main.MergeParsedAddressesIntoAddressList(entries, confirmIfMultiple: true);
        if (added == 0 && entries.Count == 1)
            MessageBox.Show("该地址已在地址列表中。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static string GetTextBoxLineAtMouse(TextBox tb)
    {
        if (tb.Text.Length == 0) return "";
        var pos = Math.Clamp(tb.CaretIndex, 0, tb.Text.Length - 1);
        var lineIndex = tb.GetLineIndexFromCharacterIndex(pos);
        var start = tb.GetCharacterIndexFromLineIndex(lineIndex);
        var end = lineIndex + 1 < tb.LineCount
            ? tb.GetCharacterIndexFromLineIndex(lineIndex + 1)
            : tb.Text.Length;
        if (start < 0 || end <= start) return tb.Text;
        return tb.Text[start..end].TrimEnd('\r', '\n');
    }

    private ChatBubble AddBubble(string text, bool isUser, bool isThinking = false)
    {
        var bubble = new ChatBubble
        {
            Text = text,
            IsUser = isUser,
            FontSize = 13,
            FontFamily = SystemFonts.MessageFontFamily,
            BubbleBrush = isUser
                ? new SolidColorBrush(Color.FromRgb(0xE3, 0xF2, 0xFD))
                : new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5))
        };
        _bubbles.Add(bubble);
        ScrollToEnd();
        return bubble;
    }

    private void AddToolBubble(AiProgressEvent ev)
    {
        var isRound = ev.Kind == AiProgressKind.RoundInfo;
        var isThinking = ev.Kind == AiProgressKind.ThinkingPlan;
        var bubble = new ChatBubble
        {
            Text = AiToolProgressHelper.FormatToolBubble(ev),
            IsUser = false,
            IsToolCall = !isRound && !isThinking,
            IsRoundInfo = isRound,
            FontSize = isRound ? 10 : 11,
            FontFamily = isThinking ? SystemFonts.MessageFontFamily : new FontFamily("Consolas"),
            BubbleBrush = ev.Kind switch
            {
                AiProgressKind.RoundInfo => new SolidColorBrush(Color.FromRgb(0xE8, 0xEA, 0xF6)),
                AiProgressKind.ThinkingPlan => new SolidColorBrush(Color.FromRgb(0xE1, 0xF5, 0xFE)),
                AiProgressKind.ToolStart => new SolidColorBrush(Color.FromRgb(0xFF, 0xF3, 0xE0)),
                _ => new SolidColorBrush(Color.FromRgb(0xEF, 0xEF, 0xEF))
            }
        };
        _bubbles.Add(bubble);
        ScrollToEnd();
    }

    private void ScrollToEnd() => ChatScroll.ScrollToEnd();
}

public class ChatBubble
{
    public string Text { get; set; } = "";
    public bool IsUser { get; set; }
    public bool IsToolCall { get; set; }
    public bool IsRoundInfo { get; set; }
    public double FontSize { get; set; } = 13;
    public FontFamily FontFamily { get; set; } = SystemFonts.MessageFontFamily;
    public Brush BubbleBrush { get; set; } = Brushes.White;
}
