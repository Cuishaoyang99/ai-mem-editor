using System.Windows;
using System.Windows.Controls;
using GameMemTool.Ai;
using GameMemTool.Services;

namespace GameMemTool.Windows;

public partial class AiSettingsWindow : Window
{
    private string _loadedKey = "";

    public AiSettingsWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => LoadConfig();
    }

    private void LoadConfig()
    {
        var cfg = AiConfigStorage.Load();
        _loadedKey = cfg.ApiKey;
        PwdApiKey.Password = cfg.ApiKey;
        TxtBaseUrl.Text = cfg.BaseUrl;
        TxtProxyUrl.Text = cfg.ProxyUrl;
        TxtMaxSamples.Text = cfg.MaxFoundSamples.ToString();
        TxtMaxToolRounds.Text = cfg.MaxToolRounds.ToString();
        ChkTwoPhasePlan.IsChecked = cfg.UseTwoPhasePlan;
        CmbModel.Text = cfg.Model;
    }

    private AiConfig ReadConfigFromUi()
    {
        var cfg = AiConfigStorage.Load();
        var key = string.IsNullOrWhiteSpace(PwdApiKey.Password) ? _loadedKey : PwdApiKey.Password;
        int.TryParse(TxtMaxSamples.Text.Trim(), out var maxSamples);
        if (maxSamples < 10) maxSamples = 80;
        int.TryParse(TxtMaxToolRounds.Text.Trim(), out var maxRounds);
        maxRounds = Math.Clamp(maxRounds, 4, 32);
        cfg.ApiKey = key.Trim();
        cfg.Model = string.IsNullOrWhiteSpace(CmbModel.Text) ? "deepseek-chat" : CmbModel.Text.Trim();
        cfg.BaseUrl = string.IsNullOrWhiteSpace(TxtBaseUrl.Text) ? "https://api.deepseek.com" : TxtBaseUrl.Text.Trim();
        cfg.ProxyUrl = TxtProxyUrl.Text.Trim();
        cfg.MaxFoundSamples = maxSamples;
        cfg.MaxToolRounds = maxRounds;
        cfg.UseTwoPhasePlan = ChkTwoPhasePlan.IsChecked == true;
        return cfg;
    }

    private void BtnFillSystemProxy_Click(object sender, RoutedEventArgs e)
    {
        var proxy = SystemProxyHelper.TryGetWinHttpProxy();
        if (string.IsNullOrWhiteSpace(proxy))
        {
            MessageBox.Show("未检测到已启用的系统代理。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        TxtProxyUrl.Text = proxy;
    }

    private async void BtnTestDirect_Click(object sender, RoutedEventArgs e) =>
        await RunTestAsync(useProxy: false).ConfigureAwait(true);

    private async void BtnTestProxy_Click(object sender, RoutedEventArgs e) =>
        await RunTestAsync(useProxy: true).ConfigureAwait(true);

    private async Task RunTestAsync(bool useProxy)
    {
        BtnTestDirect.IsEnabled = false;
        BtnTestProxy.IsEnabled = false;
        var label = useProxy ? "使用下方代理" : "无代理";
        TxtTestStatus.Text = $"正在测试连接（{label}）…";
        TxtTestStatus.Foreground = System.Windows.Media.Brushes.Gray;
        var cfg = ReadConfigFromUi();
        try
        {
            AiConfigStorage.Save(cfg);
            using var client = new DeepSeekClient();
            var reply = await client.TestConnectionAsync(useProxyFromConfig: useProxy).ConfigureAwait(true);
            TxtTestStatus.Text = $"连接成功（{label}）: {reply.Trim()}";
            TxtTestStatus.Foreground = System.Windows.Media.Brushes.DarkGreen;
        }
        catch (Exception ex)
        {
            TxtTestStatus.Text = $"连接失败（{label}）: "
                + DeepSeekClient.FormatRequestError(ex, cfg.ProxyUrl);
            TxtTestStatus.Foreground = System.Windows.Media.Brushes.DarkRed;
        }
        finally
        {
            BtnTestDirect.IsEnabled = true;
            BtnTestProxy.IsEnabled = true;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var cfg = ReadConfigFromUi();
        if (string.IsNullOrWhiteSpace(cfg.ApiKey))
        {
            MessageBox.Show("请填写 API Key", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        AiConfigStorage.Save(cfg);
        _loadedKey = cfg.ApiKey;
        DialogResult = true;
        Close();
    }
}
