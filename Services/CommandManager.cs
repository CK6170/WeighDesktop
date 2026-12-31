using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WeighDesktop.Services;

/// <summary>Handles higher-level command interactions with the device.</summary>
public class CommandManager
{
    private readonly DeviceManager _deviceManager;
    private readonly ProtocolParser _parser = new();
    private readonly SemaphoreSlim _outputLock = new(1);

    public event EventHandler<WeightReading>? WeightReceived;
    public event EventHandler<RawCountsReading>? RawCountsReceived;
    public event EventHandler<string>? OutputReceived;
    public event EventHandler<Exception>? ErrorReceived;

    public CommandManager(DeviceManager deviceManager)
    {
        _deviceManager = deviceManager;
        _deviceManager.DataReceived += OnDataReceived;
    }

    private void OnDataReceived(object? sender, DataReceivedEventArgs e)
    {
        var lines = _parser.ProcessData(e.Data);
        foreach (var line in lines)
        {
            ProcessLine(line);
        }
    }

    /// <summary>Process raw data from device connection.</summary>
    public void ProcessRawData(string data)
    {
        var lines = _parser.ProcessData(data);
        foreach (var line in lines)
        {
            ProcessLine(line);
        }
    }

    private void ProcessLine(string line)
    {
        if (string.IsNullOrEmpty(line))
            return;

        // Handle special markers
        if (line == "<PROMPT>")
        {
            OutputReceived?.Invoke(this, "> ");
            return;
        }

        // Try to parse as weight reading
        if (ResponseParser.TryParseWeight(line, out var weight))
        {
            WeightReceived?.Invoke(this, weight);
            return;
        }

        // Try to parse as raw counts
        if (ResponseParser.TryParseRawCounts(line, out var raw))
        {
            RawCountsReceived?.Invoke(this, raw);
            OutputReceived?.Invoke(this, line);
            return;
        }

        // Generic output (commands responses, help, errors)
        OutputReceived?.Invoke(this, line);
    }

    /// <summary>Send command without waiting for response.</summary>
    public async Task SendCommandAsync(string command, CancellationToken ct = default)
    {
        if (_deviceManager.CurrentConnection == null)
            throw new InvalidOperationException("Not connected");

        await _deviceManager.CurrentConnection.SendCommandAsync(command, ct).ConfigureAwait(false);
    }

    /// <summary>Set stream mode (w, b, both, off).</summary>
    public async Task SetStreamModeAsync(string mode, CancellationToken ct = default)
    {
        if (_deviceManager.CurrentConnection == null)
            throw new InvalidOperationException("Not connected");

        await _deviceManager.CurrentConnection.SendCommandAsync($"stream {mode}", ct).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _deviceManager.DataReceived -= OnDataReceived;
        _outputLock?.Dispose();
    }
}

/// <summary>Encapsulates firmware device state and responses.</summary>
public class DeviceState
{
    public int SelectedChannel { get; set; } = 1;
    public bool ChannelLocked { get; set; }
    public string StreamMode { get; set; } = "off";
    public Dictionary<int, WeightReading?> LastWeight { get; set; } = new() { { 1, null }, { 2, null } };
    public Dictionary<int, RawCountsReading?> LastRawCounts { get; set; } = new() { { 1, null }, { 2, null } };
    public string? StorageStatus { get; set; }
    public string? AdcStatus { get; set; }
    public int? Gain { get; set; }
    public int? SamplesPerSecond { get; set; }
    public string? FilterInfo { get; set; }
    public string? IntervalMode { get; set; }

    public void UpdateFromWeight(WeightReading reading)
    {
        LastWeight[reading.Channel] = reading;
    }

    public void UpdateFromRawCounts(RawCountsReading reading)
    {
        LastRawCounts[reading.Channel] = reading;
    }
}

