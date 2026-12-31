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
    private readonly SemaphoreSlim _commandLock = new(1);
    private TaskCompletionSource<CommandResult>? _pendingCommand;
    private string? _pendingCommandName;

    public event EventHandler<WeightReading>? WeightReceived;
    public event EventHandler<RawCountsReading>? RawCountsReceived;
    public event EventHandler<RawStreamReading>? RawStreamReceived;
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

    public void DiscardProtocolBuffer()
    {
        _parser.DiscardBuffer();
    }

    private void ProcessLine(string line)
    {
        if (string.IsNullOrEmpty(line))
            return;

        // Handle special markers
        if (line == "<PROMPT>")
        {
            OutputReceived?.Invoke(this, "> ");
            CompletePendingCommandIfMatch(line);
            return;
        }

        if (ResponseParser.TryParseRawStream(line, out ulong sequence, out int counts))
        {
            RawStreamReceived?.Invoke(this, new RawStreamReading
            {
                Sequence = sequence,
                Counts = counts
            });
            return;
        }

        if (line.Contains("restarted by watchdog", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("ready, type help", StringComparison.OrdinalIgnoreCase))
        {
            CompletePendingCommand(CommandResult.Unknown(line));
        }

        // Try to parse as weight reading
        if (ResponseParser.TryParseWeight(line, out var weight))
        {
            WeightReceived?.Invoke(this, weight);
            if (IsPendingFor("w"))
                CompletePendingCommand(CommandResult.FromWeight(weight));
            return;
        }

        // Try to parse as raw counts
        if (ResponseParser.TryParseRawCounts(line, out var raw))
        {
            RawCountsReceived?.Invoke(this, raw);
            OutputReceived?.Invoke(this, line);
            if (IsPendingFor("b"))
                CompletePendingCommand(CommandResult.FromRaw(raw));
            return;
        }

        // Generic output (commands responses, help, errors)
        OutputReceived?.Invoke(this, line);
        CompletePendingCommandIfMatch(line);
    }

    /// <summary>Send command without waiting for response.</summary>
    public async Task<CommandResult> SendCommandAsync(string command, CancellationToken ct = default)
    {
        if (_deviceManager.CurrentConnection == null)
            throw new InvalidOperationException("Not connected");

        await _commandLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string commandName = command.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            var completion = new TaskCompletionSource<CommandResult>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingCommand = completion;
            _pendingCommandName = commandName;

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

            try
            {
                await _deviceManager.CurrentConnection.SendCommandAsync(command, linked.Token).ConfigureAwait(false);
                return await completion.Task.WaitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                return CommandResult.Unknown("Command timed out");
            }
            catch (TimeoutException)
            {
                return CommandResult.Unknown("Command timed out");
            }
            finally
            {
                if (ReferenceEquals(_pendingCommand, completion))
                {
                    _pendingCommand = null;
                    _pendingCommandName = null;
                }
            }
        }
        finally
        {
            _commandLock.Release();
        }
    }

    /// <summary>Set stream mode (w, b, both, off).</summary>
    public async Task<CommandResult> SetStreamModeAsync(string mode, CancellationToken ct = default)
    {
        if (_deviceManager.CurrentConnection == null)
            throw new InvalidOperationException("Not connected");

        return await SendCommandAsync($"stream {mode}", ct).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _deviceManager.DataReceived -= OnDataReceived;
        _commandLock.Dispose();
    }

    private bool IsPendingFor(string commandName) =>
        string.Equals(_pendingCommandName, commandName, StringComparison.Ordinal);

    private void CompletePendingCommandIfMatch(string line)
    {
        if (_pendingCommandName == null)
            return;

        string name = _pendingCommandName;
        if (string.Equals(name, "id", StringComparison.Ordinal))
        {
            if (ResponseParser.TryParseIdentity(line.Trim(), out _, out int protocol))
                CompletePendingCommand(protocol == 1
                    ? CommandResult.Successful(line)
                    : CommandResult.Error(line));
            return;
        }

        if (string.Equals(name, "info", StringComparison.Ordinal))
        {
            if (line.StartsWith("ch=", StringComparison.OrdinalIgnoreCase))
                CompletePendingCommand(CommandResult.Successful(line));
            return;
        }

        if (line.StartsWith("ok,", StringComparison.OrdinalIgnoreCase) &&
            (string.Equals(name, "gain", StringComparison.Ordinal) ||
             string.Equals(name, "defaults", StringComparison.Ordinal)))
        {
            CompletePendingCommand(CommandResult.Successful(line));
            return;
        }

        if (line.StartsWith("ok ", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("err ", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("err,", StringComparison.OrdinalIgnoreCase))
        {
            bool matches = line.StartsWith($"ok {name}", StringComparison.OrdinalIgnoreCase) ||
                           line.StartsWith($"err {name}", StringComparison.OrdinalIgnoreCase) ||
                           line.StartsWith("err,", StringComparison.OrdinalIgnoreCase);

            if (matches)
            {
                bool successful = line.StartsWith("ok ", StringComparison.OrdinalIgnoreCase);
                CompletePendingCommand(successful
                    ? CommandResult.Successful(line)
                    : CommandResult.Error(line));
            }
        }
    }

    private void CompletePendingCommand(CommandResult result)
    {
        _pendingCommand?.TrySetResult(result);
    }
}

public sealed record RawStreamReading
{
    public ulong Sequence { get; init; }
    public int Counts { get; init; }
}

public sealed record CommandResult
{
    public bool Success { get; init; }
    public bool IsUnknown { get; init; }
    public string Response { get; init; } = "";

    public static CommandResult Successful(string response) =>
        new() { Success = true, Response = response };

    public static CommandResult Error(string response) =>
        new() { Success = false, IsUnknown = false, Response = response };

    public static CommandResult Unknown(string response) =>
        new() { Success = false, IsUnknown = true, Response = response };

    public static CommandResult FromWeight(WeightReading reading) =>
        reading.ErrorMessage == null
            ? Successful("weight")
            : Error(reading.ErrorMessage);

    public static CommandResult FromRaw(RawCountsReading reading) =>
        reading.ErrorMessage == null
            ? Successful("raw")
            : Error(reading.ErrorMessage);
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

