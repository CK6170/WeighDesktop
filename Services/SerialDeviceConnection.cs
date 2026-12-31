using System;
using System.Collections.Generic;
using System.IO;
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
    private readonly object _portLock = new();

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
                WriteTimeout = 500,
                DtrEnable = false,
                RtsEnable = false
            };

            _port.Open();
            _parser.DiscardBuffer();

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

        await Task.Run(() => ClosePort(), CancellationToken.None).ConfigureAwait(false);

        if (_readTask != null)
        {
            try
            {
                await _readTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
        }

        SetState(ConnectionState.Disconnected);
    }

    public async Task SendCommandAsync(string command, CancellationToken ct)
    {
        if (_port == null || !_port.IsOpen)
            throw new InvalidOperationException("Port not connected");

        await _commandLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            byte[] data = Encoding.UTF8.GetBytes(command + "\n");
            await _port.BaseStream.WriteAsync(data.AsMemory(), ct).ConfigureAwait(false);
            await _port.BaseStream.FlushAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _commandLock.Release();
        }
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        var decoder = Encoding.UTF8.GetDecoder();
        var buffer = new byte[4096];
        var charBuffer = new char[4096];

        try
        {
            SerialPort? port = _port;
            if (port == null)
                return;

            while (!ct.IsCancellationRequested && port.IsOpen)
            {
                int read = await port.BaseStream.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
                if (read == 0)
                {
                    await Task.Run(() => ClosePort(), CancellationToken.None).ConfigureAwait(false);
                    SetState(ConnectionState.Error, $"Serial adapter {_portName} closed unexpectedly");
                    return;
                }

                int charCount = decoder.GetChars(buffer, 0, read, charBuffer, 0, false);
                if (charCount > 0)
                {
                    string data = new(charBuffer, 0, charCount);
                    DataReceived?.Invoke(this, new DataReceivedEventArgs { Data = data });
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException ex)
        {
            await Task.Run(() => ClosePort(), CancellationToken.None).ConfigureAwait(false);
            SetState(ConnectionState.Error, $"Serial adapter {_portName} disconnected: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            await Task.Run(() => ClosePort(), CancellationToken.None).ConfigureAwait(false);
            SetState(ConnectionState.Error, $"Serial port {_portName} is not accessible: {ex.Message}");
        }
        catch (TimeoutException ex)
        {
            await Task.Run(() => ClosePort(), CancellationToken.None).ConfigureAwait(false);
            SetState(ConnectionState.Error, $"Serial read timeout on {_portName}: {ex.Message}");
        }
        catch (InvalidOperationException ex)
        {
            await Task.Run(() => ClosePort(), CancellationToken.None).ConfigureAwait(false);
            SetState(ConnectionState.Error, $"Serial port {_portName} is not in a valid state: {ex.Message}");
        }
    }

    private void ClosePort()
    {
        lock (_portLock)
        {
            SerialPort? port = _port;
            _port = null;
            if (port == null)
                return;

            try
            {
                if (port.IsOpen)
                    port.Close();
            }
            finally
            {
                port.Dispose();
            }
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
        catch (ObjectDisposedException) { }

        ClosePort();
        _readCts?.Dispose();
        _disposed = true;
    }
}

