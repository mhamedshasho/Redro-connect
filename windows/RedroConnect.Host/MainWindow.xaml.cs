using System.Windows;
using System.Windows.Threading;
using RedroConnect.Host.Services;

namespace RedroConnect.Host;

public partial class MainWindow : Window
{
    private readonly PairingCodeService _pairingCodeService = new();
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
