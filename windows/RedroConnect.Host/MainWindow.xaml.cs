using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RedroConnect.Host.Services;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfImage = System.Windows.Controls.Image;
using WpfMessageBox = System.Windows.MessageBox;
using WpfMessageBoxButton = System.Windows.MessageBoxButton;
using WpfMessageBoxImage = System.Windows.MessageBoxImage;
using WpfWindow = System.Windows.Window;

namespace RedroConnect.Host;

public partial class MainWindow : WpfWindow
{
    private readonly PairingCodeService _pairingCodeService = new();
    private readonly DesktopCaptureService _desktopCaptureService = new();
    private readonly DispatcherTimer _expiryTimer = new();
    private DateTimeOffset? _codeExpiresAt;

    public MainWindow()
    {
        InitializeComponent();
        _expiryTimer.Interval = TimeSpan.FromSeconds(1);
        _expiryTimer.Tick += UpdateExpiry;
    }

    private void GenerateCode_Click(object sender, RoutedEventArgs e)
    {
        var code = _pairingCodeService.CreateCode();
        _codeExpiresAt = DateTimeOffset.UtcNow.AddMinutes(2);
        PairingCodeText.Text = string.Join(" ", code.Chunk(4).Select(chunk => new string(chunk)));
        ExpiryText.Text = "Expires in 02:00";
        FooterStatus.Text = "A local preview code is active; no connection can be made yet.";
        GenerateCodeButton.IsEnabled = false;
        StopCodeButton.IsEnabled = true;
        _expiryTimer.Start();
    }

    private void DisableCode_Click(object sender, RoutedEventArgs e)
    {
        DisablePairingCode("Pairing code disabled");
    }

    private async void PreviewScreen_Click(object sender, RoutedEventArgs e)
    {
        PreviewScreenButton.IsEnabled = false;
        PreviewScreenButton.Content = "Capturing...";
        try
        {
            var capturedScreen = await Task.Run(() => _desktopCaptureService.CaptureVirtualDesktop());
            var previewImage = new WpfImage
            {
                Source = capturedScreen,
                Stretch = Stretch.Uniform,
                MaxWidth = 1400,
                MaxHeight = 900
            };

            var previewContent = new DockPanel { LastChildFill = true, Margin = new Thickness(18) };
            var privacyNotice = new TextBlock
            {
                Text = "LOCAL SCREEN PREVIEW — THIS IMAGE IS NOT TRANSMITTED",
                Foreground = new SolidColorBrush(WpfColor.FromRgb(237, 52, 60)),
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 14)
            };
            DockPanel.SetDock(privacyNotice, Dock.Top);
            previewContent.Children.Add(privacyNotice);
            previewContent.Children.Add(new ScrollViewer
            {
                Content = previewImage,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            });

            var previewWindow = new WpfWindow
            {
                Title = "Redro Connect — Local Screen Preview",
                Width = 1100,
                Height = 760,
                MinWidth = 600,
                MinHeight = 420,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Background = new SolidColorBrush(WpfColor.FromRgb(17, 19, 24)),
                Foreground = WpfBrushes.White,
                Content = previewContent
            };
            previewWindow.ShowDialog();
        }
        catch (Exception exception)
        {
            WpfMessageBox.Show(
                this,
                exception.Message,
                "Screen preview unavailable",
                WpfMessageBoxButton.OK,
                WpfMessageBoxImage.Warning);
        }
        finally
        {
            PreviewScreenButton.IsEnabled = true;
            PreviewScreenButton.Content = "Preview this screen";
        }
    }

    private void UpdateExpiry(object? sender, EventArgs e)
    {
        if (_codeExpiresAt is null)
            return;

        var remaining = _codeExpiresAt.Value - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            DisablePairingCode("Pairing code expired");
            return;
        }

        ExpiryText.Text = $"Expires in {remaining.Minutes:00}:{remaining.Seconds:00}";
    }

    private void DisablePairingCode(string status)
    {
        _pairingCodeService.Revoke();
        _expiryTimer.Stop();
        _codeExpiresAt = null;
        PairingCodeText.Text = "— — — — — — — —";
        ExpiryText.Text = status;
        FooterStatus.Text = status + "; no network listener is active.";
        GenerateCodeButton.IsEnabled = true;
        StopCodeButton.IsEnabled = false;
    }

    protected override void OnClosed(EventArgs e)
    {
        _expiryTimer.Stop();
        base.OnClosed(e);
    }
}
