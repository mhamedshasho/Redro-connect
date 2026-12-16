using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using RedroConnect.Viewer;

namespace RedroConnect.Viewer.Desktop;

public partial class MainWindow : Window
{
    private LanViewerConnection? _connection;
    private CancellationTokenSource? _sessionCancellation;

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (_sessionCancellation is not null)
        {
            _sessionCancellation.Cancel();
            if (_connection is not null)
                await _connection.DisposeAsync();
            return;
        }

        if (!int.TryParse(PortText.Text, out var port) || port is < 1 or > 65535)
        {
            StatusText.Text = "Enter a valid TCP port.";
            return;
        }

        if (string.IsNullOrWhiteSpace(HostText.Text) ||
            string.IsNullOrWhiteSpace(FingerprintText.Text) ||
            string.IsNullOrWhiteSpace(PairingCodeText.Text) ||
            string.IsNullOrWhiteSpace(DeviceNameText.Text))
        {
            StatusText.Text = "Complete all connection fields.";
            return;
        }

        _sessionCancellation = new CancellationTokenSource();
        ConnectButton.Content = "Disconnect";
        ConnectButton.IsEnabled = true;
        ConnectionStateText.Text = "CONNECTING";
        StatusText.Text = "Verifying host certificate and requesting approval.";

        try
        {
            _connection = await LanPairingClient.ConnectAsync(
                HostText.Text.Trim(),
                port,
                FingerprintText.Text.Trim(),
                DeviceNameText.Text.Trim(),
                PairingCodeText.Text.Trim(),
                "ViewOnly",
                _sessionCancellation.Token);

            if (_connection.Response.Status != "approved")
            {
                StatusText.Text = $"Host rejected the request: {_connection.Response.Detail}";
                return;
            }

            ConnectionStateText.Text = "CONNECTED";
            StatusText.Text = "Connected securely. Receiving the host screen.";
            PlaceholderText.Visibility = Visibility.Collapsed;

            while (!_sessionCancellation.IsCancellationRequested)
            {
                var frame = await _connection.ReadNextFrameAsync(_sessionCancellation.Token);
                using var stream = new MemoryStream(frame);
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                ScreenImage.Source = image;
                FrameInfoText.Text = $"{image.PixelWidth} × {image.PixelHeight} • {frame.Length / 1024.0:F1} KB";
            }
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Disconnected.";
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Connection ended: {exception.Message}";
        }
        finally
        {
            if (_connection is not null)
                await _connection.DisposeAsync();
            _connection = null;
            _sessionCancellation.Dispose();
            _sessionCancellation = null;
            ConnectButton.Content = "Connect";
            ConnectionStateText.Text = "NOT CONNECTED";
            FrameInfoText.Text = "No frames received";
            PlaceholderText.Visibility = Visibility.Visible;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _sessionCancellation?.Cancel();
        _connection?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.OnClosed(e);
    }
}
