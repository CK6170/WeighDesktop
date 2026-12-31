using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace WeighDesktop.Services;

/// <summary>Discovers and manages weighing firmware devices via serial ports or simulator.</summary>
public class DeviceManager
{
    private readonly string _simulatorPath;
    private IDeviceConnection? _connection;
    private bool _disposed = false;
    private CancellationTokenSource? _reconnectCts;
    private Task? _reconnectTask;

    public event EventHandler<ConnectionStateChangedEventArgs>? StateChanged;
    public event EventHandler<DataReceivedEventArgs>? DataReceived;

    public IDeviceConnection? CurrentConnection => _connection;
    public bool IsConnected => _connection?.State == ConnectionState.Connected;
    public string ConnectedTarget { get; private set; } = "";

    public DeviceManager(string simulatorPath)
    {
        _simulatorPath = simulatorPath;
    }

    /// <summary>Get available COM ports.</summary>
    public static string[] GetAvailableComPorts() => SerialPort.GetPortNames();

    /// <summary>Probe a device with "id" command to verify it's a weighing firmware.</summary>
    public async Task<bool> ProbeDeviceAsync(IDeviceConnection conn, CancellationToken ct)
    {
        try
        {
            var identityReceived = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var parser = new ProtocolParser();
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

            EventHandler<DataReceivedEventArgs> handler = (s, e) =>
            {
                foreach (string line in parser.ProcessData(e.Data))
                {
                    if (ResponseParser.TryParseIdentity(line.Trim(), out _, out int protocol))
                        identityReceived.TrySetResult(protocol == 1);
                }
            };

            conn.DataReceived += handler;
            try
            {
                await conn.SendCommandAsync("id", linkedCts.Token).ConfigureAwait(false);
                bool result = await identityReceived.Task.WaitAsync(linkedCts.Token).ConfigureAwait(false);
                return result;
            }
            finally
            {
                conn.DataReceived -= handler;
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Try to connect to approved serial ports, then fall back to simulator.
    /// </summary>
    public async Task ConnectAsync(CancellationToken ct)
    {
        var ports = GetAvailableComPorts();

        foreach (var port in ports)
        {
            try
            {
                var conn = new SerialDeviceConnection(port);
                await conn.ConnectAsync(ct).ConfigureAwait(false);

                bool valid = await ProbeDeviceAsync(conn, ct).ConfigureAwait(false);
                if (valid)
                {
                    ConnectedTarget = port;
                    AttachConnection(conn);
                    return;
                }

                await conn.DisconnectAsync(ct).ConfigureAwait(false);
                conn.Dispose();
            }
            catch
            {
                // Port unavailable or error; try next
            }
        }

        // Fall back to simulator
        try
        {
            var conn = new SimulatorDeviceConnection(_simulatorPath, Directory.GetCurrentDirectory());
            await conn.ConnectAsync(ct).ConfigureAwait(false);
            ConnectedTarget = "SIM";
            AttachConnection(conn);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("No weighing device found and simulator failed to start", ex);
        }
    }

    public async Task DisconnectAsync(CancellationToken ct)
    {
        _reconnectCts?.Cancel();
        if (_reconnectTask != null)
        {
            try
            {
                await _reconnectTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
        }

        if (_connection != null)
        {
            await _connection.DisconnectAsync(ct).ConfigureAwait(false);
            _connection.Dispose();
            _connection = null;
        }
    }

    public void AttachConnection(IDeviceConnection conn)
    {
        _connection = conn;
        conn.StateChanged += (s, e) =>
        {
            StateChanged?.Invoke(this, e);
            if (e.NewState == ConnectionState.Error && conn.AllowlistId != null)
                ScheduleReconnect(conn.AllowlistId);
        };
        conn.DataReceived += (s, e) => DataReceived?.Invoke(this, e);
    }

    private void ScheduleReconnect(string portName)
    {
        if (_disposed)
            return;

        _reconnectCts?.Cancel();
        _reconnectCts?.Dispose();
        _reconnectCts = new CancellationTokenSource();
        _reconnectTask = ReconnectAsync(portName, _reconnectCts.Token);
    }

    private async Task ReconnectAsync(string portName, CancellationToken ct)
    {
        int delaySeconds = 1;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), ct).ConfigureAwait(false);

                if (!GetAvailableComPorts().Contains(portName, StringComparer.OrdinalIgnoreCase))
                    continue;

                var conn = new SerialDeviceConnection(portName);
                await conn.ConnectAsync(ct).ConfigureAwait(false);
                bool valid = await ProbeDeviceAsync(conn, ct).ConfigureAwait(false);
                if (!valid)
                {
                    await conn.DisconnectAsync(ct).ConfigureAwait(false);
                    conn.Dispose();
                    continue;
                }

                _connection?.Dispose();
                ConnectedTarget = portName;
                AttachConnection(conn);
                delaySeconds = 1;
                return;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                // Retry with the next growing delay.
            }
            catch (UnauthorizedAccessException)
            {
                // Retry with the next growing delay.
            }
            catch (TimeoutException)
            {
                // Retry with the next growing delay.
            }
            catch (InvalidOperationException)
            {
                // Retry with the next growing delay.
            }
            finally
            {
                delaySeconds = Math.Min(delaySeconds * 2, 30);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _reconnectCts?.Cancel();
        _connection?.Dispose();
        _disposed = true;
    }
}
