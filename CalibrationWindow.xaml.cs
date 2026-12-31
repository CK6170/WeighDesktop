using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using WeighDesktop.Services;

namespace WeighDesktop;

public partial class CalibrationWindow : Window
{
    private readonly WeighDesktop.Services.CommandManager _commandManager;
    private bool _zeroComplete;
    private bool _massPlaced;
    private bool _updatingLoadText;
    private bool _waitingForCalibrationResult;
    private bool _calibrationSucceeded;
    public event Action<int>? LoadChanged;

    public CalibrationWindow(WeighDesktop.Services.CommandManager commandManager)
    {
        InitializeComponent();
        _commandManager = commandManager;
        _commandManager.OutputReceived += CommandManager_OutputReceived;
        CalibrateButton.IsEnabled = false;
    }

    private async void ZeroButton_Click(object sender, RoutedEventArgs e)
    {
        ZeroButton.IsEnabled = false;
        CalibrationStatus.Text = "Setting empty-platform zero...";

        try
        {
            await _commandManager.SendCommandAsync("zero", CancellationToken.None);
            StepStatus.Text = "Step 1 complete. Step 2 of 3";
            CalibrationStatus.Text = "Empty-platform zero sent. Wait for stable, then place the known mass.";
            _zeroComplete = true;
            MassPlacedButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            CalibrationStatus.Text = $"Zero failed: {ex.Message}";
        }
        finally
        {
            ZeroButton.IsEnabled = true;
        }
    }

    private void MassPlacedButton_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(CalMassTextBox.Text.Trim(), out int grams) || grams <= -1001 || grams > 18000)
        {
            CalibrationStatus.Text = "Enter a known mass between -1000 and 18000 grams.";
            return;
        }

        _massPlaced = true;
        MassPlacedButton.IsEnabled = false;
        MassPlacedButton.Content = "KNOWN MASS CONFIRMED";
        CalibrateButton.IsEnabled = true;
        CalibrationStatus.Text = "Known mass confirmed. Wait for stable, then calibrate.";

        grams = Math.Clamp(grams, -1000, 18000);
        CalibrationLoadSlider.Value = grams;
        CalibrationLoadTextBox.Text = grams.ToString();
        LoadChanged?.Invoke(grams);
    }

    private void CommandManager_OutputReceived(object? sender, string output)
    {
        if (!_waitingForCalibrationResult)
            return;

        foreach (string rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim().TrimStart('>');
            string normalized = line.Trim();
            int okIndex = normalized.IndexOf("ok cal ", StringComparison.OrdinalIgnoreCase);
            int errIndex = normalized.IndexOf("err cal ", StringComparison.OrdinalIgnoreCase);

            if (okIndex >= 0)
            {
                _waitingForCalibrationResult = false;
                Dispatcher.Invoke(() =>
                {
                    CalibrateButton.IsEnabled = true;
                    _calibrationSucceeded = true;
                    CalibrateButton.Content = "DONE";
                    StepStatus.Text = "Calibration complete";
                    CalibrationStatus.Text = $"Calibration successful: {normalized[okIndex..].Trim()}";
                });
                return;
            }

            if (errIndex >= 0)
            {
                _waitingForCalibrationResult = false;
                Dispatcher.Invoke(() =>
                {
                    CalibrateButton.IsEnabled = true;
                    StepStatus.Text = "Calibration failed";
                    CalibrationStatus.Text = $"Calibration error: {normalized[errIndex..].Trim()}. Remove the load and repeat zero.";
                });
                return;
            }
        }
    }

    private async void CalibrateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_calibrationSucceeded)
        {
            Close();
            return;
        }

        if (!_zeroComplete)
        {
            CalibrationStatus.Text = "Complete the empty-platform zero step first.";
            return;
        }

        if (!_massPlaced)
        {
            CalibrationStatus.Text = "Place the known mass, wait for stability, then confirm it.";
            return;
        }

        if (!int.TryParse(CalMassTextBox.Text.Trim(), out int grams) || grams <= 0)
        {
            CalibrationStatus.Text = "Enter a positive known calibration mass in grams.";
            return;
        }

        CalibrateButton.IsEnabled = false;
        _waitingForCalibrationResult = true;
        CalibrationStatus.Text = "Waiting for calibration result...";

        try
        {
            await Task.Delay(1000);
            await _commandManager.SendCommandAsync($"cal {grams}", CancellationToken.None);
            StepStatus.Text = "Step 3 of 3";

            _ = Task.Run(async () =>
            {
                await Task.Delay(5000);
                if (_waitingForCalibrationResult)
                {
                    _waitingForCalibrationResult = false;
                    Dispatcher.Invoke(() =>
                    {
                        CalibrateButton.IsEnabled = true;
                        StepStatus.Text = "Calibration response timeout";
                        CalibrationStatus.Text = "No calibration result received. Check the console and repeat calibration.";
                    });
                }
            });
        }
        catch (Exception ex)
        {
            CalibrationStatus.Text = $"Calibration failed: {ex.Message}";
        }
        finally
        {
            CalibrateButton.IsEnabled = true;
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _commandManager.OutputReceived -= CommandManager_OutputReceived;
        _ = CancelCalibrationAsync();
        base.OnClosed(e);
    }

    private async Task CancelCalibrationAsync()
    {
        try
        {
            await _commandManager.SendCommandAsync("cal cancel", CancellationToken.None);
        }
        catch
        {
        }
    }

    private async void CalibrationLoadSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        int grams = (int)Math.Round(e.NewValue);
        if (!_updatingLoadText)
        {
            _updatingLoadText = true;
            CalibrationLoadTextBox.Text = grams.ToString();
            _updatingLoadText = false;
        }

        LoadChanged?.Invoke(grams);
    }

    private void CalibrationLoadTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        ApplyCalibrationLoadTextBox();
    }

    private void CalibrationLoadTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyCalibrationLoadTextBox();
            e.Handled = true;
        }
    }

    private void ApplyCalibrationLoadTextBox()
    {
        if (_updatingLoadText)
            return;

        if (int.TryParse(CalibrationLoadTextBox.Text.Trim(), out int grams))
            CalibrationLoadSlider.Value = Math.Clamp(grams, -1000, 18000);
        else
            CalibrationLoadTextBox.Text = ((int)CalibrationLoadSlider.Value).ToString();
    }

    public void SetLoad(int grams)
    {
        grams = Math.Clamp(grams, -1000, 18000);
        if (Math.Abs(CalibrationLoadSlider.Value - grams) < 0.5)
            return;

        _updatingLoadText = true;
        CalibrationLoadSlider.Value = grams;
        CalibrationLoadTextBox.Text = grams.ToString();
        _updatingLoadText = false;
    }

}
