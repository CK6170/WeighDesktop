using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WeighDesktop.Services;

/// <summary>Serial port connection to hardware firmware device.</summary>
public class SerialDeviceConnection : IDeviceConnection
{
    private readonly string _portName;
    private SerialPort? _port;
    private ConnectionState _state = ConnectionState.Disconnected;
    private Task? _readTask;
    private CancellationTokenSource? _readCts;
    private readonly ProtocolParser _parser = new();
    private readonly SemaphoreSlim _commandLock = new(1);
    private bool _disposed = false;

    public event EventHandler<DataReceivedEventArgs>? DataReceived;
    public event EventHandler<ConnectionStateChangedEventArgs>? StateChanged;

    public ConnectionState State => _state;
    public string Description => $"COM {_portName}";
    public string? AllowlistId => _portName;

    public SerialDeviceConnection(string portName)
    {
        _portName = portName;
    }

    public async Task ConnectAsync(CancellationToken ct)
    {
        try
        {
            SetState(ConnectionState.Connecting);

            _port = new SerialPort(_portName, 115200, Parity.None, 8, StopBits.One)
            {
                Handshake = Handshake.None,
                ReadTimeout = 500,
                WriteTimeout = 500
            };

            _port.Open();

            // Start background read task
            _readCts = new CancellationTokenSource();
            _readTask = ReadLoopAsync(_readCts.Token);

            // Give it a moment to start
            await Task.Delay(100, ct).ConfigureAwait(false);

            SetState(ConnectionState.Connected);
        }
        catch (Exception ex)
        {
            _port?.Dispose();
            _port = null;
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

        _port?.Close();
        _port?.Dispose();
        _port = null;

        SetState(ConnectionState.Disconnected);
    }

    public async Task SendCommandAsync(string command, CancellationToken ct)
    {
        if (_port == null || !_port.IsOpen)
            throw new InvalidOperationException("Port not connected");

        await _commandLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _port.WriteLine(command);
            // Give device time to process
            await Task.Delay(10, ct).ConfigureAwait(false);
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
            while (!ct.IsCancellationRequested && _port?.IsOpen == true)
            {
                try
                {
                    // Non-blocking read with timeout
                    if (_port.BytesToRead > 0)
                    {
                        string data = _port.ReadExisting();
                        if (!string.IsNullOrEmpty(data))
                        {
                            DataReceived?.Invoke(this, new DataReceivedEventArgs { Data = data });
                        }
                    }
                }
                catch (TimeoutException)
                {
                    // Expected; keep reading
                }

                await Task.Delay(10, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            SetState(ConnectionState.Error, ex.Message);
        }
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
            _port?.Dispose();
        }
        catch { }

        _disposed = true;
    }
}

