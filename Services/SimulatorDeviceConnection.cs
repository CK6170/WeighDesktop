using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WeighDesktop.Services;

/// <summary>
/// Connection to firmware simulator running via WSL process.
/// Manages simulator process lifetime and I/O redirection.
/// </summary>
public class SimulatorDeviceConnection : IDeviceConnection
{
    private readonly string _simulatorPath;
    private readonly string _workingDirectory;
    private Process? _process;
    private ConnectionState _state = ConnectionState.Disconnected;
    private Task? _readTask;
    private CancellationTokenSource? _readCts;
    private readonly ProtocolParser _parser = new();
    private readonly SemaphoreSlim _commandLock = new(1);
    private bool _disposed = false;

    public event EventHandler<DataReceivedEventArgs>? DataReceived;
    public event EventHandler<ConnectionStateChangedEventArgs>? StateChanged;

    public ConnectionState State => _state;
    public string Description => $"Simulator ({_workingDirectory})";
    public string? AllowlistId => null;  // Simulator cannot be in allowlist

    public SimulatorDeviceConnection(string simulatorPath, string workingDirectory)
    {
        _simulatorPath = simulatorPath;
        _workingDirectory = workingDirectory;
    }

    public async Task ConnectAsync(CancellationToken ct)
    {
        try
        {
            SetState(ConnectionState.Connecting);

            // Ensure working directory has sim_flash.bin from simulator source
            await EnsureFlashBinaryAsync(ct);

            // Convert Windows path to WSL path if needed
            string wslWorkingDir = ConvertToWslPath(_workingDirectory);
            string wslSimulatorPath = ConvertToWslPath(_simulatorPath);

            // Log the command for diagnostics
            string command = $"bash -c 'cd {wslWorkingDir} && make -C {wslSimulatorPath} sim'";
            System.Diagnostics.Debug.WriteLine($"[Simulator] Starting WSL with: {command}");
            DataReceived?.Invoke(this, new DataReceivedEventArgs { Data = $"[INFO] Starting simulator: {command}\n" });

            var psi = new ProcessStartInfo
            {
                FileName = "wsl",
                Arguments = command,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardInputEncoding = Encoding.UTF8,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = _workingDirectory
            };

            _process = Process.Start(psi);
            if (_process == null)
                throw new InvalidOperationException("Failed to start simulator process");

            System.Diagnostics.Debug.WriteLine($"[Simulator] Process started with PID {_process.Id}");
            DataReceived?.Invoke(this, new DataReceivedEventArgs { Data = $"[INFO] Simulator process started (PID: {_process.Id})\n" });

            // Start background read task
            _readCts = new CancellationTokenSource();
            _readTask = ReadLoopAsync(_readCts.Token);

            // Give it a moment to start
            await Task.Delay(500, ct);

            // Check if process is still running
            if (_process.HasExited)
            {
                string exitMsg = $"Simulator process exited immediately with code {_process.ExitCode}";
                DataReceived?.Invoke(this, new DataReceivedEventArgs { Data = $"[ERROR] {exitMsg}\n" });
                throw new InvalidOperationException(exitMsg);
            }

            SetState(ConnectionState.Connected);
            DataReceived?.Invoke(this, new DataReceivedEventArgs { Data = $"[INFO] Simulator connected and ready\n" });
        }
        catch (Exception ex)
        {
            _process?.Dispose();
            _process = null;
            string errMsg = $"Simulator connection failed: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[Simulator] {errMsg}");
            DataReceived?.Invoke(this, new DataReceivedEventArgs { Data = $"[ERROR] {errMsg}\n" });
            SetState(ConnectionState.Error, ex.Message);
            throw;
        }
    }

    public async Task DisconnectAsync(CancellationToken ct)
    {
        _readCts?.Cancel();
        if (_readTask != null)
        {
            try
            {
                await _readTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
        }

        if (_process != null)
        {
            try
            {
                _process.StandardInput.WriteLine("exit");
                _process.StandardInput.Flush();
            }
            catch { }

            if (!_process.WaitForExit(2000))
            {
                _process.Kill();
            }

            _process.Dispose();
            _process = null;
        }

        SetState(ConnectionState.Disconnected);
    }

    public async Task SendCommandAsync(string command, CancellationToken ct)
    {
        if (_process == null || _process.HasExited)
            throw new InvalidOperationException("Simulator process not running");

        await _commandLock.WaitAsync(ct);
        try
        {
            _process.StandardInput.WriteLine(command);
            _process.StandardInput.Flush();
            System.Diagnostics.Debug.WriteLine($"[Simulator] Sent: {command}");
            // Give simulator time to process
            await Task.Delay(10, ct);
        }
        finally
        {
            _commandLock.Release();
        }
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && _process?.HasExited == false)
            {
                try
                {
                    string? line = await _process.StandardOutput.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line != null)
                    {
                        string data = line + "\n";
                        DataReceived?.Invoke(this, new DataReceivedEventArgs { Data = data });
                    }
                }
                catch (System.IO.EndOfStreamException)
                {
                    // Process stdout closed
                    break;
                }

                await Task.Delay(10, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Simulator] Read loop error: {ex.Message}");
            SetState(ConnectionState.Error, ex.Message);
        }
    }

    private async Task EnsureFlashBinaryAsync(CancellationToken ct)
    {
        // Check if sim_flash.bin exists in working directory
        string flashPath = System.IO.Path.Combine(_workingDirectory, "sim_flash.bin");
        if (!System.IO.File.Exists(flashPath))
        {
            // Copy from simulator directory if available
            string sourceFlash = System.IO.Path.Combine(_simulatorPath, "sim_flash.bin");
            if (System.IO.File.Exists(sourceFlash))
            {
                try
                {
                    System.IO.File.Copy(sourceFlash, flashPath, overwrite: false);
                    System.Diagnostics.Debug.WriteLine($"[Simulator] Copied sim_flash.bin to {flashPath}");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Simulator] Failed to copy sim_flash.bin: {ex.Message}");
                }
            }
        }

        await Task.CompletedTask;
    }

    private string ConvertToWslPath(string windowsPath)
    {
        // Convert D:\Work\... to /mnt/d/work/...
        windowsPath = windowsPath.Replace("\\", "/");
        if (windowsPath.Length >= 2 && windowsPath[1] == ':')
        {
            char drive = char.ToLowerInvariant(windowsPath[0]);
            return $"/mnt/{drive}{windowsPath[2..]}";
        }
        return windowsPath;
    }

    private void SetState(ConnectionState state, string? error = null)
    {
        _state = state;
        StateChanged?.Invoke(this, new ConnectionStateChangedEventArgs
        {
            NewState = state,
            ErrorMessage = error
        });
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        try
        {
            _readCts?.Cancel();
        }
        catch { }

        try
        {
            _readCts?.Dispose();
        }
        catch { }

        try
        {
            _process?.Dispose();
        }
        catch { }

        _disposed = true;
    }
}

