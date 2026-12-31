using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace WeighDesktop.Services;

/// <summary>
/// Base interface for device connection (Serial or Simulator process).
/// Handles bidirectional communication with serialized command/response flow.
/// </summary>
public interface IDeviceConnection : IDisposable
{
    /// <summary>Raised when data is received from the device.</summary>
    event EventHandler<DataReceivedEventArgs>? DataReceived;

    /// <summary>Raised when connection state changes.</summary>
    event EventHandler<ConnectionStateChangedEventArgs>? StateChanged;

    /// <summary>Get current connection state.</summary>
    ConnectionState State { get; }

    /// <summary>Get human-readable connection description (port name, etc).</summary>
    string Description { get; }

    /// <summary>Identifier matching the connection allowlist.</summary>
    string? AllowlistId { get; }

    /// <summary>Send command and await completion. Must serialize commands.</summary>
    Task SendCommandAsync(string command, CancellationToken ct);

    /// <summary>Connect to the device.</summary>
    Task ConnectAsync(CancellationToken ct);

    /// <summary>Disconnect from the device.</summary>
    Task DisconnectAsync(CancellationToken ct);
}

public enum ConnectionState
{
    Disconnected,
    Connecting,
    Connected,
    Error
}

public class DataReceivedEventArgs : EventArgs
{
    public string Data { get; init; } = "";
}

public class ConnectionStateChangedEventArgs : EventArgs
{
    public ConnectionState NewState { get; init; }
    public string? ErrorMessage { get; init; }
}

/// <summary>Encapsulates protocol response parsing: responses, multiline data, streaming output.</summary>
public class ProtocolParser
{
    private StringBuilder _buffer = new();

    /// <summary>Add received data and extract complete lines.</summary>
    public List<string> ProcessData(string data)
    {
        var lines = new List<string>();
        _buffer.Append(data);

        // Simulator prompt "> " may arrive without newline; collect fragments
        string content = _buffer.ToString();
        int lastNewline = content.LastIndexOf('\n');

        if (lastNewline >= 0)
        {
            // Extract complete lines
            string complete = content[..(lastNewline + 1)];
            foreach (var line in complete.Split('\n', StringSplitOptions.None))
            {
                string trimmed = line.TrimEnd('\r');
                if (!string.IsNullOrEmpty(trimmed))
                    lines.Add(trimmed);
            }

            // Keep incomplete line
            _buffer.Clear();
            if (lastNewline < content.Length - 1)
                _buffer.Append(content[(lastNewline + 1)..]);
        }
        else if (content.EndsWith("> "))
        {
            // Simulator prompt: return as special marker line
            lines.Add("<PROMPT>");
            _buffer.Clear();
        }
        else if (content.Length > 1024)
        {
            // Prevent unbounded buffer; treat as line break
            lines.Add(content);
            _buffer.Clear();
        }

        return lines;
    }

    /// <summary>Flush any remaining buffered data as a line.</summary>
    public string? FlushBuffer()
    {
        if (_buffer.Length == 0)
            return null;
        string result = _buffer.ToString();
        _buffer.Clear();
        return result;
    }
}

/// <summary>Identifies weight reading output format.</summary>
public record WeightReading
{
    public int Channel { get; init; }
    public int? NetGrams { get; init; }
    public int? TareGrams { get; init; }
    public string? TareType { get; init; }  // "tare" or "pt" (preset tare)
    public bool Stable { get; init; }
    public bool CenterZero { get; init; }
    public bool Overload { get; init; }
    public string? ErrorMessage { get; init; }
}

/// <summary>Identifies raw counts output format.</summary>
public record RawCountsReading
{
    public int Channel { get; init; }
    public int? LastRaw { get; init; }
    public int? AverageRaw { get; init; }
    public string? ErrorMessage { get; init; }
}

public static class ResponseParser
{
    /// <summary>Parse firmware "id" response.</summary>
    public static bool TryParseIdentity(string line, out string family, out int protocol)
    {
        family = "";
        protocol = 0;
        // Expected: "id weigh_test protocol=1"
        var parts = line.Split(' ');
        if (parts.Length < 3 || parts[0] != "id")
            return false;
        family = parts[1];
        if (parts[2].StartsWith("protocol=") && int.TryParse(parts[2][9..], out int p))
        {
            protocol = p;
            return p == 1;
        }
        return false;
    }

    /// <summary>Parse weight output: "ch1 net=0 g tare=0 g stable center zero"</summary>
    public static bool TryParseWeight(string line, out WeightReading reading)
    {
        reading = default!;
        if (line.Contains("last=", StringComparison.Ordinal) ||
            line.Contains("avg=", StringComparison.Ordinal))
            return false;

        // ch1 net=0 g tare=0 g stable center zero overload
        // ch1 net=X g pt=X g stable center zero overload
        // ch1 not calibrated
        // ch1 no data yet
        // ch1 zero error, unload the platform
        // ch1 adc error
        // ch1 adc saturated
        // ch1 calibration pending
        // ch1 initial zero pending
        // ch1 filter settling

        var parts = line.Split(' ');
        if (parts.Length < 1 || !parts[0].StartsWith("ch"))
            return false;

        if (!int.TryParse(parts[0][2..], out int channel))
            return false;

        // Check for error states
        if (line.Contains("not calibrated") || line.Contains("no data yet") ||
            line.Contains("zero error") || line.Contains("adc error") ||
            line.Contains("adc saturated") || line.Contains("calibration pending") ||
            line.Contains("initial zero pending") || line.Contains("filter settling") ||
            line.Contains("storage error"))
        {
            reading = new WeightReading
            {
                Channel = channel,
                ErrorMessage = string.Join(" ", parts[1..])
            };
            return true;
        }

        // Parse weight line
        int? net = null, tare = null;
        string? tareType = null;
        bool stable = false, centerZero = false, overload = false;

        for (int i = 1; i < parts.Length; i++)
        {
            if (parts[i].StartsWith("net=") && int.TryParse(parts[i][4..].TrimEnd('g'), out int n))
                net = n;
            else if (parts[i].StartsWith("tare=") && int.TryParse(parts[i][5..].TrimEnd('g'), out int t))
            {
                tare = t;
                tareType = "tare";
            }
            else if (parts[i].StartsWith("pt=") && int.TryParse(parts[i][3..].TrimEnd('g'), out int pt))
            {
                tare = pt;
                tareType = "pt";
            }
            else if (parts[i] == "stable") stable = true;
            else if (parts[i] == "center") centerZero = true;
            else if (parts[i] == "zero") { }  // already handled
            else if (parts[i] == "overload") overload = true;
        }

        reading = new WeightReading
        {
            Channel = channel,
            NetGrams = net,
            TareGrams = tare,
            TareType = tareType,
            Stable = stable,
            CenterZero = centerZero,
            Overload = overload
        };
        return true;
    }

    /// <summary>Parse raw counts: "ch1 last=0 avg=0"</summary>
    public static bool TryParseRawCounts(string line, out RawCountsReading reading)
    {
        reading = default!;
        // ch1 last=0 avg=0
        // ch1 no data yet
        // ch1 adc error
        // etc (same error cases as weight)

        var parts = line.Split(' ');
        if (parts.Length < 1 || !parts[0].StartsWith("ch"))
            return false;

        if (!int.TryParse(parts[0][2..], out int channel))
            return false;

        // Check for error states
        if (line.Contains("not calibrated") || line.Contains("no data yet") ||
            line.Contains("adc error") || line.Contains("storage error"))
        {
            reading = new RawCountsReading
            {
                Channel = channel,
                ErrorMessage = string.Join(" ", parts[1..])
            };
            return true;
        }

        int? last = null, avg = null;

        for (int i = 1; i < parts.Length; i++)
        {
            if (parts[i].StartsWith("last=") && long.TryParse(parts[i][5..], out long l))
                last = (int)l;
            else if (parts[i].StartsWith("avg=") && long.TryParse(parts[i][4..], out long a))
                avg = (int)a;
        }

        reading = new RawCountsReading
        {
            Channel = channel,
            LastRaw = last,
            AverageRaw = avg
        };
        return true;
    }
}
