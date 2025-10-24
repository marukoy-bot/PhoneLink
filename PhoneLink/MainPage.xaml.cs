using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace PhoneLink;

public partial class MainPage : ContentPage
{
    private ClientWebSocket _webSocket;
    private CancellationTokenSource _cancellationTokenSource;
    private string _serverIp = "192.168.4.1";
    private int _serverPort = 81;
    private bool _isConnected = false;

    // Preferences keys
    private const string PREF_IP = "last_ip";
    private const string PREF_PORT = "last_port";

    public MainPage()
    {
        InitializeComponent();
        LoadSavedSettings();
    }

    private void LoadSavedSettings()
    {
        // Load saved IP and Port
        string savedIp = Preferences.Get(PREF_IP, "192.168.4.1");
        int savedPort = Preferences.Get(PREF_PORT, 81);

        IpAddressEntry.Text = savedIp;
        PortEntry.Text = savedPort.ToString();

        _serverIp = savedIp;
        _serverPort = savedPort;
    }

    private void SaveSettings()
    {
        // Save IP and Port to preferences
        Preferences.Set(PREF_IP, _serverIp);
        Preferences.Set(PREF_PORT, _serverPort);
    }

    private async void OnConnectClicked(object sender, EventArgs e)
    {
        if (_isConnected)
        {
            await DisconnectWebSocket();
        }
        else
        {
            await ConnectWebSocket();
        }
    }

    private async Task ConnectWebSocket()
    {
        try
        {
            // Get IP and Port from entries
            _serverIp = IpAddressEntry.Text.Trim();
            if (!int.TryParse(PortEntry.Text.Trim(), out _serverPort))
            {
                _serverPort = 81; // Default port
            }

            _webSocket = new ClientWebSocket();
            _cancellationTokenSource = new CancellationTokenSource();

            StatusLabel.Text = "Connecting...";
            StatusLabel.TextColor = Colors.Yellow;

            var uri = new Uri($"ws://{_serverIp}:{_serverPort}/");
            await _webSocket.ConnectAsync(uri, _cancellationTokenSource.Token);

            _isConnected = true;
            StatusLabel.Text = "Connected";
            StatusLabel.TextColor = Color.FromArgb("#00ff00");
            ConnectButton.Text = "Disconnect";
            ConnectButton.BackgroundColor = Color.FromArgb("#ff0000");

            // Save successful connection settings
            SaveSettings();

            // Disable editing while connected
            IpAddressEntry.IsEnabled = false;
            PortEntry.IsEnabled = false;

            // Start receiving messages
            _ = Task.Run(async () => await ReceiveMessages());
        }
        catch (Exception ex)
        {
            await DisplayAlert("Connection Error", ex.Message, "OK");
            StatusLabel.Text = "Disconnected";
            StatusLabel.TextColor = Color.FromArgb("#ff0000");
            _isConnected = false;
        }
    }

    private async Task DisconnectWebSocket()
    {
        try
        {
            _cancellationTokenSource?.Cancel();
            if (_webSocket?.State == WebSocketState.Open)
            {
                await _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "User disconnect", CancellationToken.None);
            }
            _webSocket?.Dispose();
            _isConnected = false;

            MainThread.BeginInvokeOnMainThread(() =>
            {
                StatusLabel.Text = "Disconnected";
                StatusLabel.TextColor = Color.FromArgb("#ff0000");
                ConnectButton.Text = "Connect";
                ConnectButton.BackgroundColor = Color.FromArgb("#00ff00");

                // Enable editing when disconnected
                IpAddressEntry.IsEnabled = true;
                PortEntry.IsEnabled = true;
            });
        }
        catch (Exception ex)
        {
            await DisplayAlert("Disconnect Error", ex.Message, "OK");
        }
    }

    private async Task ReceiveMessages()
    {
        var buffer = new byte[1024];
        try
        {
            while (_webSocket.State == WebSocketState.Open && !_cancellationTokenSource.Token.IsCancellationRequested)
            {
                var result = await _webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), _cancellationTokenSource.Token);

                if (result.MessageType == WebSocketMessageType.Text)
                {
                    var message = Encoding.UTF8.GetString(buffer, 0, result.Count);
                    ProcessMessage(message);
                }
                else if (result.MessageType == WebSocketMessageType.Close)
                {
                    await DisconnectWebSocket();
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when cancelling
        }
        catch (Exception ex)
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                await DisplayAlert("Receive Error", ex.Message, "OK");
                await DisconnectWebSocket();
            });
        }
    }

    private void ProcessMessage(string message)
    {
        try
        {
            var data = JsonSerializer.Deserialize<RadarData>(message);

            if (data != null)
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    // Update labels
                    if (!string.IsNullOrEmpty(data.pos) && data.pos != "---")
                    {
                        AngleLabel.Text = data.pos;

                        // Parse angle (remove degree symbol)
                        var angleStr = data.pos.Replace("°", "").Trim();
                        if (double.TryParse(angleStr, out double angle))
                        {
                            // Update distance
                            if (!string.IsNullOrEmpty(data.dist) && data.dist != "---")
                            {
                                DistanceLabel.Text = data.dist;

                                // Parse distance (remove "cm")
                                var distStr = data.dist.Replace("cm", "").Trim();
                                if (double.TryParse(distStr, out double distance))
                                {
                                    // Add point to radar
                                    RadarDisplay.AddDataPoint(angle, distance);
                                }
                            }
                        }
                    }
                    else
                    {
                        AngleLabel.Text = "--- deg";
                    }

                    if (string.IsNullOrEmpty(data.dist) || data.dist == "---")
                    {
                        DistanceLabel.Text = "--- cm";
                    }
                });
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Parse error: {ex.Message}");
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _ = DisconnectWebSocket();
    }

    private class RadarData
    {
        public string pos { get; set; }
        public string dist { get; set; }
    }
}