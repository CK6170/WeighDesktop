using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WeighDesktop.Services;

namespace WeighDesktop;

public partial class MainWindow : Window
{
    private DeviceManager? _deviceManager;
    private CommandManager? _commandManager;
    private CancellationTokenSource? _connectionCts;
    private readonly object _consoleLock = new object();
    private bool _isSimulator = false;
    private CancellationTokenSource? _simulatorLoadCts;
    private string _streamMode = "off";
    private bool _updatingSimulatorTextBox;
    private bool _collectingDeviceInfo;
    private readonly System.Text.StringBuilder _deviceInfoBuffer = new();
    private int _selectedChannel = 1;
    private string _connectedTarget = "";
    private string _calibrationStreamMode = "off";
    private CalibrationWindow? _calibrationWindow;
    private ulong? _lastRawSequence;
    private ulong _lostRawSamples;
    private readonly DispatcherTimer _weightStaleTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(250)
    };
    private DateTimeOffset? _lastWeightUpdateUtc;
    private bool _isClosingAfterDisconnect;

    public MainWindow()
    {
        InitializeComponent();
        _weightStaleTimer.Tick += WeightStaleTimer_Tick;
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
            DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleMaximize();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _weightStaleTimer.Start();

            // Initialize device manager
            var simulatorPath = "/mnt/d/Work/STM32/weigh_test1"; // WSL path
            _deviceManager = new DeviceManager(simulatorPath);
            _deviceManager.StateChanged += DeviceManager_StateChanged;

            // Initialize command manager
            _commandManager = new CommandManager(_deviceManager);
            _commandManager.WeightReceived += CommandManager_WeightReceived;
            _commandManager.RawCountsReceived += CommandManager_RawCountsReceived;
            _commandManager.RawStreamReceived += CommandManager_RawStreamReceived;
            _commandManager.OutputReceived += CommandManager_OutputReceived;

            LogToConsole("Application started. Connecting automatically...", "info");
            Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(250);
                ConnectButton_Click(ConnectButton, new RoutedEventArgs());
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Initialization error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _weightStaleTimer.Stop();

        if (_isClosingAfterDisconnect)
            return;

        if (_deviceManager?.CurrentConnection != null)
        {
            e.Cancel = true;
            _isClosingAfterDisconnect = true;
            Dispatcher.InvokeAsync(async () =>
            {
                await DisconnectAsyncCore();
                _deviceManager?.Dispose();
                _simulatorLoadCts?.Dispose();
                _simulatorLoadCts = null;
                _connectionCts?.Dispose();
                _connectionCts = null;
                Close();
            });
            return;
        }

        _simulatorLoadCts?.Cancel();
        _simulatorLoadCts?.Dispose();
        _deviceManager?.Dispose();
        _connectionCts?.Dispose();
    }

    private void WeightStaleTimer_Tick(object? sender, EventArgs e)
    {
        if (_lastWeightUpdateUtc.HasValue &&
            DateTimeOffset.UtcNow - _lastWeightUpdateUtc.Value >= TimeSpan.FromSeconds(1))
        {
            ClearLiveWeightDisplay(clearFault: false);
            _lastWeightUpdateUtc = null;
        }
    }

    private void ClearLiveWeightDisplay(bool clearFault)
    {
        _lastWeightUpdateUtc = null;
        WeightLabel.Text = "------";
        RawCountsLabel.Text = "------------";
        WeightLabel.Visibility = Visibility.Visible;
        RawCountsLabel.Visibility = Visibility.Visible;
        TareLabel.Text = "---";
        PresetTareLabel.Text = "---";
        StableLabel.Foreground = System.Windows.Media.Brushes.Gray;
        CenterZeroLabel.Foreground = System.Windows.Media.Brushes.Gray;
        OverloadLabel.Foreground = System.Windows.Media.Brushes.Gray;
        if (clearFault)
        {
            FaultLabel.Text = "";
            FaultLabel.Foreground = System.Windows.Media.Brushes.Gray;
        }
    }

    private async void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceManager == null) return;
        if (_deviceManager.IsConnected)
        {
            LogToConsole("Already connected", "warn");
            return;
        }

        try
        {
            ConnectButton.IsEnabled = false;
            StatusLabel.Text = "Connecting...";
            var availablePorts = DeviceManager.GetAvailableComPorts();
            LogToConsole(availablePorts.Length == 0
                ? "No COM ports available. Starting simulator..."
                : $"Searching COM ports: {string.Join(", ", availablePorts)}...", "info");

            _connectionCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await _deviceManager.ConnectAsync(_connectionCts.Token);

            if (_deviceManager.IsConnected)
            {
                _commandManager!.DiscardProtocolBuffer();
                _isSimulator = _deviceManager.CurrentConnection is SimulatorDeviceConnection;
                var target = _isSimulator ? "SIM" : _deviceManager.ConnectedTarget;
                _connectedTarget = target;
                StatusLabel.Text = $"Connected ✓  {target}  CH{_selectedChannel}";
                Title = $"Weigh Desktop - {target}";
                SimulatorWeightPanel.Visibility = _isSimulator ? Visibility.Visible : Visibility.Collapsed;
                if (_isSimulator)
                {
                    SimulatorWeightSlider.Value = 0;
                    SimulatorLoadTextBox.Text = "0";
                }
                LogToConsole(_isSimulator ? "Connected to SIMULATOR" : $"Connected to device on {_deviceManager.ConnectedTarget}", "success");

                StreamBoth.IsChecked = true;
                UpdateStreamDisplay("both");
                await Task.Delay(500, _connectionCts.Token);
                await _commandManager!.SetStreamModeAsync("both", CancellationToken.None);
                await Task.Delay(500, _connectionCts.Token);
                await RequestDeviceInfoAsync();
            }
        }
        catch (OperationCanceledException)
        {
            StatusLabel.Text = "Connection timeout";
            LogToConsole("Connection timeout. Check port and device power.", "error");
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "Connection failed";
            LogToConsole($"Connection error: {ex.Message}", "error");
        }
        finally
        {
            ConnectButton.IsEnabled = true;
        }
    }

    private async void DisconnectButton_Click(object sender, RoutedEventArgs e)
    {
        await DisconnectAsyncCore();
    }

    private async Task DisconnectAsyncCore()
    {
        if (_deviceManager?.CurrentConnection != null)
        {
            _connectionCts?.Cancel();

            try
            {
                await _deviceManager.DisconnectAsync(CancellationToken.None);
            }
            catch (OperationCanceledException ex)
            {
                LogToConsole($"Disconnect canceled: {ex.Message}", "warn");
            }
            catch (IOException ex)
            {
                LogToConsole($"Disconnect I/O error: {ex.Message}", "error");
            }
            catch (UnauthorizedAccessException ex)
            {
                LogToConsole($"Disconnect access error: {ex.Message}", "error");
            }
            catch (TimeoutException ex)
            {
                LogToConsole($"Disconnect timeout: {ex.Message}", "error");
            }
            catch (InvalidOperationException ex)
            {
                LogToConsole($"Disconnect error: {ex.Message}", "error");
            }

            StatusLabel.Text = "Disconnected";
            _connectedTarget = "";
            LogToConsole("Disconnected", "info");
            Title = "Weigh Desktop - Scale Controller";
            _simulatorLoadCts?.Cancel();
            _simulatorLoadCts?.Dispose();
            _simulatorLoadCts = null;
            SimulatorWeightPanel.Visibility = Visibility.Collapsed;

            ClearLiveWeightDisplay(clearFault: true);
        }
    }

    private void DeviceManager_StateChanged(object? sender, ConnectionStateChangedEventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            StatusLabel.Text = e.NewState == ConnectionState.Connected ? "Connected ✓" : "Disconnected";
            if (e.NewState != ConnectionState.Connected)
                ClearLiveWeightDisplay(clearFault: true);
        });
    }

    private void CommandManager_WeightReceived(object? sender, WeightReading reading)
    {
        if (reading.Channel != _selectedChannel)
            return;

        if (_streamMode != "w" && _streamMode != "both")
            return;

        Dispatcher.Invoke(() =>
        {
            if (reading.ErrorMessage != null)
            {
                _lastWeightUpdateUtc = null;
                ClearLiveWeightDisplay(clearFault: false);
                FaultLabel.Text = reading.ErrorMessage;
                FaultLabel.Foreground = System.Windows.Media.Brushes.Red;
                return;
            }

            if (reading.NetGrams.HasValue)
            {
                WeightLabel.Text = $"{reading.NetGrams.Value} g";
                _lastWeightUpdateUtc = DateTimeOffset.UtcNow;
            }
            
            if (reading.TareGrams.HasValue)
                TareLabel.Text = $"{reading.TareGrams.Value} g";
            
            if (reading.TareType == "pt")
                PresetTareLabel.Text = $"Yes ({reading.TareGrams?.ToString() ?? "0"} g)";
            else
                PresetTareLabel.Text = "Off";
            
            // Update status indicators
            StableLabel.Foreground = reading.Stable 
                ? System.Windows.Media.Brushes.LimeGreen 
                : System.Windows.Media.Brushes.Gray;

            CenterZeroLabel.Text = "● CENTER ZERO";
            CenterZeroLabel.Foreground = reading.CenterZero 
                ? System.Windows.Media.Brushes.LimeGreen 
                : System.Windows.Media.Brushes.Gray;
            
            OverloadLabel.Foreground = reading.Overload 
                ? System.Windows.Media.Brushes.OrangeRed 
                : System.Windows.Media.Brushes.Gray;
            
            FaultLabel.Text = "";
        });
    }

    private void CommandManager_OutputReceived(object? sender, string output)
    {
        if (TryGetChannelInfo(output, out int channel))
        {
            Dispatcher.Invoke(() => SetSelectedChannel(channel, false));
        }

        if (_collectingDeviceInfo)
        {
            string trimmed = output.Trim();
            int chIndex = trimmed.IndexOf("ch=", StringComparison.OrdinalIgnoreCase);

            if (chIndex >= 0)
            {
                _deviceInfoBuffer.Clear();
                string info = trimmed[chIndex..].Trim();
                int promptIndex = info.IndexOf('>');
                if (promptIndex >= 0)
                    info = info[..promptIndex].Trim();
                _deviceInfoBuffer.Append(info);
                Dispatcher.Invoke(() => UpdateDeviceInfoDisplay());
                _collectingDeviceInfo = false;
            }
            else if (trimmed.Contains(">") && _deviceInfoBuffer.Length > 0)
            {
                _collectingDeviceInfo = false;
                Dispatcher.Invoke(() => UpdateDeviceInfoDisplay());
            }
        }

        LogToConsole(output, "data");
    }

    private void UpdateDeviceInfoDisplay()
    {
        string info = _deviceInfoBuffer.ToString().Trim();
        DeviceInfoLabel.Text = info.Length == 0
            ? "Device information unavailable"
            : info;
    }

    private async Task RequestDeviceInfoAsync()
    {
        if (_deviceManager?.IsConnected != true || _commandManager == null)
            return;

        _deviceInfoBuffer.Clear();
        _collectingDeviceInfo = true;
        Dispatcher.Invoke(() =>
        {
            DeviceInfoLabel.Text = "Reading device info...";
        });

        try
        {
            await _commandManager.SendCommandAsync("info", CancellationToken.None);

            _ = Task.Run(async () =>
            {
                await Task.Delay(3000);
                if (_collectingDeviceInfo)
                {
                    _collectingDeviceInfo = false;
                    Dispatcher.Invoke(() =>
                    {
                        DeviceInfoLabel.Text = _deviceInfoBuffer.Length > 0
                            ? _deviceInfoBuffer.ToString().Trim()
                            : "Device information unavailable";
                    });
                }
            });
        }
        catch (Exception ex)
        {
            _collectingDeviceInfo = false;
            LogToConsole($"Info error: {ex.Message}", "error");
        }
    }

    private void CommandManager_RawCountsReceived(object? sender, RawCountsReading reading)
    {
        if (reading.Channel != _selectedChannel)
            return;

        if (_streamMode != "b" && _streamMode != "both")
            return;

        Dispatcher.Invoke(() =>
        {
            if (!string.IsNullOrWhiteSpace(reading.ErrorMessage))
            {
                _lastWeightUpdateUtc = null;
                ClearLiveWeightDisplay(clearFault: false);
                FaultLabel.Text = reading.ErrorMessage;
                FaultLabel.Foreground = System.Windows.Media.Brushes.Red;
                return;
            }

            string last = reading.LastRaw?.ToString() ?? "---";
            string average = reading.AverageRaw?.ToString() ?? "---";
            RawCountsLabel.Text = $"L {last}  A {average}";
            FaultLabel.Text = "";
        });
    }

    private void CommandManager_RawStreamReceived(object? sender, RawStreamReading reading)
    {
        if (_streamMode != "raw")
            return;

        Dispatcher.Invoke(() =>
        {
            if (_lastRawSequence.HasValue && reading.Sequence > _lastRawSequence.Value + 1)
                _lostRawSamples += reading.Sequence - _lastRawSequence.Value - 1;
            _lastRawSequence = reading.Sequence;
            RawCountsLabel.Text = $"S {reading.Sequence}  C {reading.Counts}  Lost {_lostRawSamples}";
        });
    }

    private async void SimulatorWeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        int grams = (int)Math.Round(e.NewValue);
        if (_calibrationWindow != null)
            _calibrationWindow.SetLoad(grams);

        if (!_updatingSimulatorTextBox)
        {
            _updatingSimulatorTextBox = true;
            SimulatorLoadTextBox.Text = grams.ToString();
            _updatingSimulatorTextBox = false;
        }

        if (!_isSimulator || _deviceManager?.IsConnected != true || _commandManager == null)
            return;

        _simulatorLoadCts?.Cancel();
        _simulatorLoadCts?.Dispose();
        _simulatorLoadCts = new CancellationTokenSource();
        var ct = _simulatorLoadCts.Token;

        try
        {
            await Task.Delay(75, ct);
            await _commandManager.SendCommandAsync($"load {grams}", ct);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            LogToConsole($"Simulator load error: {ex.Message}", "error");
        }
    }

    private void SimulatorLoadTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        ApplySimulatorLoadTextBox();
    }

    private void SimulatorLoadTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            ApplySimulatorLoadTextBox();
            e.Handled = true;
        }
    }

    private void ApplySimulatorLoadTextBox()
    {
        if (_updatingSimulatorTextBox)
            return;

        if (!int.TryParse(SimulatorLoadTextBox.Text.Trim(), out int grams))
        {
            SimulatorLoadTextBox.Text = ((int)SimulatorWeightSlider.Value).ToString();
            return;
        }

        SimulatorWeightSlider.Value = Math.Clamp(grams, -1000, 18000);
    }

    private void SimulatorRangeLabels_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double width = e.NewSize.Width;
        if (width <= 0)
            return;

        double zeroRatio = 1000d / 19000d;
        double zeroX = width * zeroRatio;

        Canvas.SetLeft(SimulatorZeroLabel, Math.Max(0, zeroX - 14));

        double capacityRatio = 16000d / 19000d;
        double capacityX = width * capacityRatio;
        Canvas.SetLeft(SimulatorMaxLabel, Math.Max(0, capacityX - 55));
    }

    private void SimulatorRangeEndpoints_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double width = e.NewSize.Width;
        if (width <= 0)
            return;

        Canvas.SetLeft(SimulatorMinLabel, 0);
        Canvas.SetRight(SimulatorLimitLabel, 0);
    }

    private bool TryGetChannelInfo(string output, out int channel)
    {
        channel = 0;
        string trimmed = output.Trim();

        int equalsIndex = trimmed.IndexOf("ch=", StringComparison.OrdinalIgnoreCase);
        if (equalsIndex >= 0)
        {
            int digitsIndex = equalsIndex + 3;
            if (digitsIndex < trimmed.Length &&
                (trimmed[digitsIndex] == '1' || trimmed[digitsIndex] == '2'))
            {
                channel = trimmed[digitsIndex] - '0';
                return true;
            }
        }

        if (trimmed.Contains(" ch1", StringComparison.OrdinalIgnoreCase) ||
            trimmed.EndsWith("ch1", StringComparison.OrdinalIgnoreCase))
        {
            channel = 1;
            return true;
        }

        if (trimmed.Contains(" ch2", StringComparison.OrdinalIgnoreCase) ||
            trimmed.EndsWith("ch2", StringComparison.OrdinalIgnoreCase))
        {
            channel = 2;
            return true;
        }

        return false;
    }

    private void SetSelectedChannel(int channel, bool sendCommand)
    {
        if (channel is not (1 or 2) || _selectedChannel == channel && !sendCommand)
            return;

        _selectedChannel = channel;
        Dispatcher.Invoke(() =>
        {
            Channel1.IsChecked = channel == 1;
            Channel2.IsChecked = channel == 2;
            ClearLiveWeightDisplay(clearFault: true);

            if (!string.IsNullOrEmpty(_connectedTarget))
                StatusLabel.Text = $"Connected ✓  {_connectedTarget}  CH{channel}";
        });

        if (sendCommand)
        {
            Task.Run(async () =>
            {
                try
                {
                    await _commandManager!.SendCommandAsync("unlock", CancellationToken.None);
                    await Task.Delay(100);
                    await _commandManager.SendCommandAsync($"ch {channel}", CancellationToken.None);
                    await Task.Delay(100);
                    await _commandManager.SendCommandAsync("lock", CancellationToken.None);
                    LogToConsole($"Channel switched to {channel} and locked", "success");
                }
                catch (Exception ex)
                {
                    LogToConsole($"Channel switch error: {ex.Message}", "error");
                }
            });
        }
    }

    private void Channel_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _deviceManager?.IsConnected != true)
            return;

        int channel = Channel1.IsChecked == true ? 1 : 2;
        if (channel != _selectedChannel)
            SetSelectedChannel(channel, true);
    }

    private void UpdateStreamDisplay(string mode)
    {
        Dispatcher.Invoke(() =>
        {
            ClearLiveWeightDisplay(clearFault: false);
            if (mode == "raw")
            {
                _lastRawSequence = null;
                _lostRawSamples = 0;
            }
        });
    }

    private void StreamMode_Changed(object sender, RoutedEventArgs e)
    {
        if (_deviceManager?.IsConnected != true || _commandManager == null)
            return;

        string mode = StreamWeight.IsChecked == true ? "w"
                    : StreamRaw.IsChecked == true ? "raw"
                    : StreamBoth.IsChecked == true ? "both"
                    : "off";
        _streamMode = mode;
        UpdateStreamDisplay(mode);

        Task.Run(async () =>
        {
            try
            {
                await _commandManager.SetStreamModeAsync(mode, CancellationToken.None);
            }
            catch (Exception ex)
            {
                LogToConsole($"Stream mode error: {ex.Message}", "error");
            }
        });
    }

    private async void Zero_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceManager?.IsConnected != true) 
        {
            MessageBox.Show("Not connected", "Warning");
            return;
        }

        try
        {
            var result = await _commandManager!.SendCommandAsync("z", CancellationToken.None);
            if (result.Success)
                LogToConsole("Operating zero set", "success");
            else if (result.IsUnknown)
                LogToConsole("Operating zero result unknown", "warn");
            else
                LogToConsole($"Operating zero rejected: {result.Response}", "error");
        }
        catch (Exception ex)
        {
            LogToConsole($"Zero error: {ex.Message}", "error");
        }
    }

    private async void Tare_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceManager?.IsConnected != true)
        {
            MessageBox.Show("Not connected", "Warning");
            return;
        }

        try
        {
            var result = await _commandManager!.SendCommandAsync("t", CancellationToken.None);
            if (result.Success)
                LogToConsole("Tare set", "success");
            else if (result.IsUnknown)
                LogToConsole("Tare result unknown", "warn");
            else
                LogToConsole($"Tare rejected: {result.Response}", "error");
        }
        catch (Exception ex)
        {
            LogToConsole($"Tare error: {ex.Message}", "error");
        }
    }

    private async void PresetTare_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceManager?.IsConnected != true)
        {
            MessageBox.Show("Not connected", "Warning");
            return;
        }

        if (!int.TryParse(PresetTareInput.Text.Trim(), out int grams))
        {
            LogToConsole("Preset tare must be a whole number of grams", "error");
            return;
        }

        try
        {
            await _commandManager!.SendCommandAsync($"t {grams}", CancellationToken.None);
            LogToConsole(grams == 0
                ? "Preset tare cleared"
                : $"Preset tare set to {grams} g", "success");
        }
        catch (Exception ex)
        {
            LogToConsole($"Preset tare error: {ex.Message}", "error");
        }
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        var about = new AboutWindow
        {
            Owner = this
        };
        about.ShowDialog();
    }

    private void Calibration_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceManager?.IsConnected != true)
        {
            MessageBox.Show("Not connected", "Warning");
            return;
        }

        if (_calibrationWindow != null)
        {
            _calibrationWindow.Activate();
            return;
        }

        _calibrationStreamMode = _streamMode;
        StreamOff.IsChecked = true;
        UpdateStreamDisplay("off");
        _streamMode = "off";
        _ = _commandManager!.SetStreamModeAsync("off", CancellationToken.None);

        if (_isSimulator)
        {
            SimulatorWeightSlider.Value = 0;
            SimulatorLoadTextBox.Text = "0";
        }

        _calibrationWindow = new CalibrationWindow(_commandManager!)
        {
            Owner = this
        };
        _calibrationWindow.LoadChanged += SynchronizeCalibrationLoadFromWindow;
        _calibrationWindow.Closed += CalibrationWindow_Closed;
        _calibrationWindow.Show();
    }

    private void SynchronizeCalibrationLoadFromWindow(int grams)
    {
        Dispatcher.Invoke(() =>
        {
            SimulatorWeightSlider.Value = grams;
            SimulatorLoadTextBox.Text = grams.ToString();
        });
    }

    private async void CalibrationWindow_Closed(object? sender, EventArgs e)
    {
        if (sender is CalibrationWindow window)
        {
            window.Closed -= CalibrationWindow_Closed;
            window.LoadChanged -= SynchronizeCalibrationLoadFromWindow;
        }
        _calibrationWindow = null;

        if (_deviceManager?.IsConnected == true)
        {
            string mode = _calibrationStreamMode;
            StreamWeight.IsChecked = mode == "w";
            StreamRaw.IsChecked = mode == "raw";
            StreamBoth.IsChecked = mode == "both";
            StreamOff.IsChecked = mode == "off";
            _streamMode = mode;
            UpdateStreamDisplay(mode);

            try
            {
                await _commandManager!.SetStreamModeAsync(mode, CancellationToken.None);
            }
            catch (Exception ex)
            {
                LogToConsole($"Stream restore error: {ex.Message}", "error");
            }
        }
    }

    private async void Info_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceManager?.IsConnected != true)
        {
            MessageBox.Show("Not connected", "Warning");
            return;
        }

        try
        {
            await RequestDeviceInfoAsync();
        }
        catch (Exception ex)
        {
            LogToConsole($"Info error: {ex.Message}", "error");
        }
    }

    private void LogToConsole(string message, string level = "info")
    {
        lock (_consoleLock)
        {
            Dispatcher.InvokeAsync(() =>
            {
                var prefix = level switch
                {
                    "error" => "[ERROR] ",
                    "warn" => "[WARN] ",
                    "success" => "[OK] ",
                    "data" => "",
                    _ => "[INFO] "
                };

                ConsoleOutput.AppendText($"{prefix}{message}\r\n");

                var lines = ConsoleOutput.Text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
                if (lines.Length > 500)
                {
                    ConsoleOutput.Text = string.Join("\r\n", lines[^500..]);
                }

                ConsoleOutput.ScrollToEnd();
            });
        }
    }
}

