using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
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

    public MainWindow()
    {
        InitializeComponent();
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
            // Initialize device manager
            var simulatorPath = "/mnt/d/Work/STM32/weigh_test1"; // WSL path
            _deviceManager = new DeviceManager(simulatorPath);
            _deviceManager.StateChanged += DeviceManager_StateChanged;

            // Initialize command manager
            _commandManager = new CommandManager(_deviceManager);
            _commandManager.WeightReceived += CommandManager_WeightReceived;
            _commandManager.RawCountsReceived += CommandManager_RawCountsReceived;
            _commandManager.OutputReceived += CommandManager_OutputReceived;

            LogToConsole("Application started. Click Connect to begin.", "info");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Initialization error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        DisconnectButton_Click(this, null!);
        _simulatorLoadCts?.Cancel();
        _simulatorLoadCts?.Dispose();
        _deviceManager?.Dispose();
        _connectionCts?.Dispose();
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
                _isSimulator = _deviceManager.CurrentConnection is SimulatorDeviceConnection;
                var target = _isSimulator ? "SIM" : _deviceManager.ConnectedTarget;
                StatusLabel.Text = $"Connected ✓  {target}";
                Title = $"Weigh Desktop - {target}";
                SimulatorWeightPanel.Visibility = _isSimulator ? Visibility.Visible : Visibility.Collapsed;
                if (_isSimulator)
                {
                    SimulatorWeightSlider.Value = 0;
                    SimulatorLoadTextBox.Text = "0";
                }
                LogToConsole(_isSimulator ? "Connected to SIMULATOR" : $"Connected to device on {_deviceManager.ConnectedTarget}", "success");

                StreamOff.IsChecked = true;
                UpdateStreamDisplay("off");
                await _commandManager!.SetStreamModeAsync("off", CancellationToken.None);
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

    private void DisconnectButton_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceManager?.IsConnected == true)
        {
            _connectionCts?.Cancel();
            _deviceManager.CurrentConnection?.Dispose();
            StatusLabel.Text = "Disconnected";
            LogToConsole("Disconnected", "info");
            Title = "Weigh Desktop - Scale Controller";
            _simulatorLoadCts?.Cancel();
            _simulatorLoadCts?.Dispose();
            _simulatorLoadCts = null;
            SimulatorWeightPanel.Visibility = Visibility.Collapsed;
            
            // Clear weight display
            WeightLabel.Text = "------";
            RawCountsLabel.Text = "------------";
            WeightLabel.Visibility = Visibility.Visible;
            RawCountsLabel.Visibility = Visibility.Visible;
            TareLabel.Text = "---";
            PresetTareLabel.Text = "---";
            StableLabel.Foreground = System.Windows.Media.Brushes.Gray;
        }
    }

    private void DeviceManager_StateChanged(object? sender, ConnectionStateChangedEventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            StatusLabel.Text = e.NewState == ConnectionState.Connected ? "Connected ✓" : "Disconnected";
        });
    }

    private void CommandManager_WeightReceived(object? sender, WeightReading reading)
    {
        if (_streamMode != "w" && _streamMode != "both")
            return;

        Dispatcher.Invoke(() =>
        {
            if (reading.ErrorMessage != null)
            {
                FaultLabel.Text = reading.ErrorMessage;
                FaultLabel.Foreground = System.Windows.Media.Brushes.Red;
                return;
            }

            if (reading.NetGrams.HasValue)
                WeightLabel.Text = $"{reading.NetGrams.Value} g";
            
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
        if (_streamMode != "b" && _streamMode != "both")
            return;

        Dispatcher.Invoke(() =>
        {
            string last = reading.LastRaw?.ToString() ?? "---";
            string average = reading.AverageRaw?.ToString() ?? "---";
            RawCountsLabel.Text = $"L {last}  A {average}";

            if (!string.IsNullOrWhiteSpace(reading.ErrorMessage))
                FaultLabel.Text = reading.ErrorMessage;
        });
    }

    private async void SimulatorWeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        int grams = (int)Math.Round(e.NewValue);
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

    private void UpdateStreamDisplay(string mode)
    {
        Dispatcher.Invoke(() =>
        {
            WeightLabel.Visibility = Visibility.Visible;
            RawCountsLabel.Visibility = Visibility.Visible;
            WeightLabel.Text = "------";
            RawCountsLabel.Text = "------------";
        });
    }

    private void StreamMode_Changed(object sender, RoutedEventArgs e)
    {
        if (_deviceManager?.IsConnected != true || _commandManager == null)
            return;

        string mode = StreamWeight.IsChecked == true ? "w"
                    : StreamRaw.IsChecked == true ? "b"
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
            await _commandManager!.SendCommandAsync("z", CancellationToken.None);
            LogToConsole("Operating zero set", "success");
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
            await _commandManager!.SendCommandAsync("t", CancellationToken.None);
            LogToConsole("Tare command sent", "success");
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

