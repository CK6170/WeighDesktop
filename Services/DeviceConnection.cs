using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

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

        while (_buffer.Length > 0)
        {
            string content = _buffer.ToString();
            int delimiter = content.IndexOfAny(['\r', '\n']);

            if (delimiter < 0)
            {
                if (content.EndsWith("> ", StringComparison.Ordinal))
                {
                    lines.Add("<PROMPT>");
                    _buffer.Clear();
                }
                else if (content.Length > 1024)
                {
                    lines.Add(content);
                    _buffer.Clear();
                }
                break;
            }

            string line = content[..delimiter].Trim();
            if (line == ">")
            {
                lines.Add("<PROMPT>");
            }
            else if (line.Length > 0)
            {
                lines.Add(line);
            }

            int next = delimiter + 1;
            if (content[delimiter] == '\r' && next < content.Length && content[next] == '\n')
                next++;

            _buffer.Clear();
            if (next < content.Length)
                _buffer.Append(content[next..]);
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

    public void DiscardBuffer()
    {
        _buffer.Clear();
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
        Match match = Regex.Match(line,
            @"^id ([A-Za-z0-9_-]+) protocol=(\d+)$",
            RegexOptions.CultureInvariant);
        if (!match.Success)
            return false;
        family = match.Groups[1].Value;
        if (!int.TryParse(match.Groups[2].Value, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out protocol))
            return false;
        return string.Equals(family, "weigh_test", StringComparison.Ordinal) && protocol == 1;
    }

    /// <summary>Parse weight output: "ch1 net=0 g tare=0 g stable center zero"</summary>
    public static bool TryParseWeight(string line, out WeightReading reading)
    {
        reading = default!;
        Match channelMatch = Regex.Match(line,
            @"^ch([12])(?: (.*))?$",
            RegexOptions.CultureInvariant);
        if (!channelMatch.Success)
            return false;
        int channel = int.Parse(channelMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        string remainder = channelMatch.Groups[2].Value;

        string[] knownStatus =
        [
            "adc error",
            "no data yet",
            "not calibrated",
            "adc saturated",
            "zero error, unload the platform",
            "initial zero pending",
            "calibration pending",
            "filter settling",
            "storage error"
        ];
        if (Array.Exists(knownStatus, status =>
                string.Equals(remainder, status, StringComparison.Ordinal)))
        {
            reading = new WeightReading
            {
                Channel = channel,
                ErrorMessage = remainder
            };
            return true;
        }

        Match weight = Regex.Match(remainder,
            @"^net=(-?\d+) g (tare|pt)=(-?\d+) g (stable|moving)( overload)?( center zero)?$",
            RegexOptions.CultureInvariant);
        if (!weight.Success)
            return false;
        if (!int.TryParse(weight.Groups[1].Value, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int net) ||
            !int.TryParse(weight.Groups[3].Value, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int tare))
            return false;
        reading = new WeightReading
        {
            Channel = channel,
            NetGrams = net,
            TareGrams = tare,
            TareType = weight.Groups[2].Value,
            Stable = weight.Groups[4].Value == "stable",
            Overload = weight.Groups[5].Success,
            CenterZero = weight.Groups[6].Success
        };
        return true;
    }

    /// <summary>Parse raw counts: "ch1 last=0 avg=0"</summary>
    public static bool TryParseRawCounts(string line, out RawCountsReading reading)
    {
        reading = default!;
        Match channelMatch = Regex.Match(line,
            @"^ch([12])(?: (.*))?$",
            RegexOptions.CultureInvariant);
        if (!channelMatch.Success)
            return false;
        int channel = int.Parse(channelMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        string remainder = channelMatch.Groups[2].Value;

        string[] knownStatus =
        [
            "adc error",
            "no data yet",
            "not calibrated",
            "adc saturated",
            "storage error"
        ];
        if (Array.Exists(knownStatus, status =>
                string.Equals(remainder, status, StringComparison.Ordinal)))
        {
            reading = new RawCountsReading
            {
                Channel = channel,
                ErrorMessage = remainder
            };
            return true;
        }

        Match counts = Regex.Match(remainder,
            @"^last=(-?\d+) avg=(-?\d+)$",
            RegexOptions.CultureInvariant);
        if (!counts.Success)
            return false;
        if (!long.TryParse(counts.Groups[1].Value, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out long last) ||
            !long.TryParse(counts.Groups[2].Value, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out long average))
            return false;
        if (last < int.MinValue || last > int.MaxValue ||
            average < int.MinValue || average > int.MaxValue)
            return false;
        reading = new RawCountsReading
        {
            Channel = channel,
            LastRaw = (int)last,
            AverageRaw = (int)average
        };
        return true;
    }

    public static bool TryParseRawStream(string line, out ulong sequence, out int counts)
    {
        sequence = 0;
        counts = 0;
        Match match = Regex.Match(line,
            @"^(\d+),(-?\d+)$",
            RegexOptions.CultureInvariant);
        if (!match.Success)
            return false;
        return ulong.TryParse(match.Groups[1].Value, NumberStyles.Integer,
                   CultureInfo.InvariantCulture, out sequence) &&
               int.TryParse(match.Groups[2].Value, NumberStyles.Integer,
                   CultureInfo.InvariantCulture, out counts);
    }
}
