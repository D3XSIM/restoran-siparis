using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Desktop;

/// <summary>Kasa penceresi: arayüzü gömülü tarayıcıda gösterir. F11 tam ekranı açar ve kapatır.</summary>
public partial class MainWindow : Window
{
    private readonly string _serverUrl;
    private readonly string _tillLink;
    private readonly string _webViewDirectory;
    private readonly System.Windows.Media.ImageSource _defaultIcon;
    private bool _closeWithoutAsking;

    public MainWindow(string serverUrl, string tillLink, string webViewDirectory)
    {
        _serverUrl = serverUrl;
        _tillLink = tillLink;
        _webViewDirectory = webViewDirectory;
        InitializeComponent();
        _defaultIcon = Icon;
        Loaded += async (_, _) => await OpenAsync();
        PreviewKeyDown += OnKey;
        Web.PreviewKeyDown += OnKey;
    }

    private async Task OpenAsync()
    {
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, _webViewDirectory);
            await Web.EnsureCoreWebView2Async(environment);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Web.Visibility = Visibility.Collapsed;
            Message.Text = "Bu bilgisayarda Microsoft Edge WebView2 bileşeni yok. Program şimdilik varsayılan tarayıcınızda açıldı; " +
                           "çalışmaya devam etmesi için bu pencereyi kapatmayın.\n\nKalıcı çözüm: microsoft.com üzerinden “WebView2 Runtime” kurun.";
            Process.Start(new ProcessStartInfo(_tillLink) { UseShellExecute = true });
            return;
        }

        var core = Web.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.DocumentTitleChanged += (_, _) => Title = core.DocumentTitle;
        core.FaviconChanged += (_, _) => ShowIcon(core.FaviconUri);
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (e.Uri == UpdateChecker.DownloadPage) Process.Start(new ProcessStartInfo(UpdateChecker.DownloadPage) { UseShellExecute = true });
        };
        core.NavigationStarting += (_, e) => e.Cancel = !IsOwnPage(e.Uri);
        core.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                core.Reload();
        };
        core.Navigate(_tillLink);
    }

    /// <summary>İşletmenin logosu pencerenin ve görev çubuğunun simgesi olur. Logo yoksa programın simgesi kalır.</summary>
    private void ShowIcon(string uri)
    {
        // Sayfa logoyu adresin içinde gönderir. WebView2'nin kendi verdiği simge 16 piksele küçülmüş olur.
        const string prefix = "data:image/png;base64,";
        try
        {
            if (!uri.StartsWith(prefix, StringComparison.Ordinal))
            {
                Icon = _defaultIcon;
                return;
            }
            using var content = new MemoryStream(Convert.FromBase64String(uri[prefix.Length..]));
            Icon = BitmapFrame.Create(content, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }
        catch (Exception e) when (e is FormatException or NotSupportedException or FileFormatException)
        {
            Icon = _defaultIcon;
        }
    }

    private bool IsOwnPage(string url) =>
        url.StartsWith(_serverUrl + "/", StringComparison.OrdinalIgnoreCase) ||
        url.StartsWith("blob:" + _serverUrl + "/", StringComparison.OrdinalIgnoreCase); // Yedek indirme

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F11 || e.IsRepeat) return;
        e.Handled = true;
        var isFullScreen = WindowStyle == WindowStyle.None;
        // Windows, zaten büyütülmüş pencereyi görev çubuğunun üstüne yaymaz; önce normale dönmek gerekir.
        WindowState = WindowState.Normal;
        WindowStyle = isFullScreen ? WindowStyle.SingleBorderWindow : WindowStyle.None;
        ResizeMode = isFullScreen ? ResizeMode.CanResize : ResizeMode.NoResize;
        WindowState = WindowState.Maximized;
    }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
        Activate();
    }

    public void CloseWithoutAsking() => _closeWithoutAsking = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_closeWithoutAsking)
        {
            var answer = MessageBox.Show(this, "Program kapanınca telefonlar ve mutfak ekranı da çalışmaz. Kapatılsın mı?",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            e.Cancel = answer != MessageBoxResult.Yes;
        }
        base.OnClosing(e);
    }
}
