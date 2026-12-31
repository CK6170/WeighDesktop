using Xunit;
using WeighDesktop.Services;
using System.Threading;
using System.Threading.Tasks;

namespace WeighDesktop.Tests;

public class ResponseParserTests
{
    [Fact]
    public void TryParseIdentity_ValidResponse_ReturnsTrue()
    {
        bool result = ResponseParser.TryParseIdentity("id weigh_test protocol=1", out string family, out int protocol);

        Assert.True(result);
        Assert.Equal("weigh_test", family);
        Assert.Equal(1, protocol);
    }

    [Fact]
    public void TryParseIdentity_InvalidFormat_ReturnsFalse()
    {
        bool result = ResponseParser.TryParseIdentity("id weigh_test protocol=2", out _, out _);
        Assert.False(result);

        result = ResponseParser.TryParseIdentity("bad", out _, out _);
        Assert.False(result);

        result = ResponseParser.TryParseIdentity("id weigh_test", out _, out _);
        Assert.False(result);
    }

    [Fact]
    public void TryParseWeight_ValidWeight_ReturnsCorrectValues()
    {
        bool result = ResponseParser.TryParseWeight("ch1 net=1234 g tare=100 g stable", out var reading);

        Assert.True(result);
        Assert.Equal(1, reading.Channel);
        Assert.Equal(1234, reading.NetGrams);
        Assert.Equal(100, reading.TareGrams);
        Assert.Equal("tare", reading.TareType);
        Assert.True(reading.Stable);
        Assert.False(reading.Overload);
        Assert.False(reading.CenterZero);
    }

    [Fact]
    public void TryParseWeight_PresetTare_ReturnsCorrectValues()
    {
        bool result = ResponseParser.TryParseWeight("ch2 net=500 g pt=250 g moving overload", out var reading);

        Assert.True(result);
        Assert.Equal(2, reading.Channel);
        Assert.Equal(500, reading.NetGrams);
        Assert.Equal(250, reading.TareGrams);
        Assert.Equal("pt", reading.TareType);
        Assert.False(reading.Stable);
        Assert.True(reading.Overload);
    }

    [Fact]
    public void TryParseWeight_CenterZero_ParsesFlag()
    {
        bool result = ResponseParser.TryParseWeight("ch1 net=0 g tare=0 g stable center zero", out var reading);

        Assert.True(result);
        Assert.True(reading.CenterZero);
    }

    [Fact]
    public void TryParseWeight_ErrorStates_ReturnsErrorMessage()
    {
        // Not calibrated
        bool result = ResponseParser.TryParseWeight("ch1 not calibrated", out var reading);
        Assert.True(result);
        Assert.NotNull(reading.ErrorMessage);
        Assert.Contains("not calibrated", reading.ErrorMessage);

        // No data yet
        result = ResponseParser.TryParseWeight("ch1 no data yet", out reading);
        Assert.True(result);
        Assert.NotNull(reading.ErrorMessage);

        // ADC saturated
        result = ResponseParser.TryParseWeight("ch1 adc saturated", out reading);
        Assert.True(result);
        Assert.NotNull(reading.ErrorMessage);

        // Zero error
        result = ResponseParser.TryParseWeight("ch1 zero error, unload the platform", out reading);
        Assert.True(result);
        Assert.NotNull(reading.ErrorMessage);

        // ADC error
        result = ResponseParser.TryParseWeight("ch1 adc error", out reading);
        Assert.True(result);
        Assert.NotNull(reading.ErrorMessage);
    }

    [Fact]
    public void TryParseRawCounts_ValidCounts_ReturnsCorrectValues()
    {
        bool result = ResponseParser.TryParseRawCounts("ch1 last=12345 avg=12300", out var reading);

        Assert.True(result);
        Assert.Equal(1, reading.Channel);
        Assert.Equal(12345, reading.LastRaw);
        Assert.Equal(12300, reading.AverageRaw);
        Assert.Null(reading.ErrorMessage);
    }

    [Fact]
    public void TryParseWeight_RawCountsLine_ReturnsFalse()
    {
        bool result = ResponseParser.TryParseWeight("ch1 last=12345 avg=12300", out _);

        Assert.False(result);
    }

    [Fact]
    public void TryParseRawCounts_ErrorStates_ReturnsErrorMessage()
    {
        bool result = ResponseParser.TryParseRawCounts("ch2 no data yet", out var reading);

        Assert.True(result);
        Assert.Equal(2, reading.Channel);
        Assert.NotNull(reading.ErrorMessage);
    }

    [Fact]
    public void TryParseRawCounts_NegativeValues_ParsesCorrectly()
    {
        bool result = ResponseParser.TryParseRawCounts("ch1 last=-100 avg=-50", out var reading);

        Assert.True(result);
        Assert.Equal(-100, reading.LastRaw);
        Assert.Equal(-50, reading.AverageRaw);
    }

    [Fact]
    public void TryParseWeight_NegativeNet_ParsesCorrectly()
    {
        // Weight can be negative if tare is higher than gross
        bool result = ResponseParser.TryParseWeight("ch1 net=-50 g tare=200 g stable", out var reading);

        Assert.True(result);
        Assert.Equal(-50, reading.NetGrams);
    }

    [Fact]
    public void TryParseWeight_UnknownLine_ReturnsFalse()
    {
        Assert.False(ResponseParser.TryParseWeight("ch1 net=100 something", out _));
        Assert.False(ResponseParser.TryParseWeight("ch3 net=100 g tare=0 g stable", out _));
        Assert.False(ResponseParser.TryParseWeight("ch1 mystery status", out _));
    }

    [Fact]
    public void TryParseRawStream_ValidSequence_Parses()
    {
        Assert.True(ResponseParser.TryParseRawStream("123,-456", out ulong sequence, out int counts));
        Assert.Equal((ulong)123, sequence);
        Assert.Equal(-456, counts);
    }

    [Fact]
    public void TryParseRawStream_MalformedLine_ReturnsFalse()
    {
        Assert.False(ResponseParser.TryParseRawStream("123", out _, out _));
        Assert.False(ResponseParser.TryParseRawStream("123,12 trailing", out _, out _));
    }
}

public class ProtocolParserTests
{
    [Fact]
    public void ProcessData_CrOnlyLine_ReturnsLine()
    {
        var parser = new ProtocolParser();

        var lines = parser.ProcessData("id weigh_test protocol=1\r");

        Assert.Single(lines);
        Assert.Equal("id weigh_test protocol=1", lines[0]);
    }

    [Fact]
    public void ProcessData_SingleCompleteLine_ReturnsLine()
    {
        var parser = new ProtocolParser();
        var lines = parser.ProcessData("ch1 net=0 g tare=0 g stable\r\n");

        Assert.Single(lines);
        Assert.Equal("ch1 net=0 g tare=0 g stable", lines[0]);
    }

    [Fact]
    public void ProcessData_MultipleLines_ReturnsBothLines()
    {
        var parser = new ProtocolParser();
        var lines = parser.ProcessData("ch1 net=0 g tare=0 g stable\r\nch1 net=100 g tare=0 g stable\r\n");

        Assert.Equal(2, lines.Count);
        Assert.Equal("ch1 net=0 g tare=0 g stable", lines[0]);
        Assert.Equal("ch1 net=100 g tare=0 g stable", lines[1]);
    }

    [Fact]
    public void ProcessData_FragmentedLine_BuffersAndReturnsWhenComplete()
    {
        var parser = new ProtocolParser();
        
        // Send partial line
        var lines1 = parser.ProcessData("ch1 net=");
        Assert.Empty(lines1);

        // Send rest of line
        var lines2 = parser.ProcessData("100 g tare=0 g stable\r\n");
        Assert.Single(lines2);
        Assert.Equal("ch1 net=100 g tare=0 g stable", lines2[0]);
    }

    [Fact]
    public void ProcessData_SimulatorPrompt_ReturnsPromptMarker()
    {
        var parser = new ProtocolParser();
        var lines = parser.ProcessData("> ");

        Assert.Single(lines);
        Assert.Equal("<PROMPT>", lines[0]);
    }

    [Fact]
    public void ProcessData_SimulatorPromptWithCrLf_ReturnsPromptMarker()
    {
        var parser = new ProtocolParser();
        var lines = parser.ProcessData("> \r\n");

        Assert.Single(lines);
        Assert.Equal("<PROMPT>", lines[0]);
    }

    [Fact]
    public void ProcessData_StreamingMultipleLines_HandlesCRLFCorrectly()
    {
        var parser = new ProtocolParser();
        string data = "ch1 net=0 g tare=0 g stable\r\nch1 net=10 g tare=0 g stable\r\nch1 net=20 g tare=0 g stable\r\n";
        
        var lines = parser.ProcessData(data);

        Assert.Equal(3, lines.Count);
        Assert.Equal("ch1 net=0 g tare=0 g stable", lines[0]);
        Assert.Equal("ch1 net=10 g tare=0 g stable", lines[1]);
        Assert.Equal("ch1 net=20 g tare=0 g stable", lines[2]);
    }

    [Fact]
    public void ProcessData_FlushBuffer_ReturnsRemainingData()
    {
        var parser = new ProtocolParser();
        parser.ProcessData("ch1 net=");

        string? remaining = parser.FlushBuffer();

        Assert.NotNull(remaining);
        Assert.Equal("ch1 net=", remaining);
    }

    [Fact]
    public void ProcessData_EmptyFlushBuffer_ReturnsNull()
    {
        var parser = new ProtocolParser();

        string? remaining = parser.FlushBuffer();

        Assert.Null(remaining);
    }
}

public class DeviceManagerProbeTests
{
    [Fact]
    public async Task ProbeDeviceAsync_FragmentedIdentity_ReturnsTrue()
    {
        var connection = new FakeDeviceConnection();
        var manager = new DeviceManager(@"D:\Work\STM32\weigh_test1");

        Task<bool> probe = manager.ProbeDeviceAsync(connection, CancellationToken.None);
        await connection.SentCommand;
        connection.Receive("id weigh_test ");
        connection.Receive("protocol=1\r\n");

        Assert.True(await probe);
        Assert.Equal("id", connection.LastCommand);
    }

    [Fact]
    public async Task ProbeDeviceAsync_NoIdentityReply_ReturnsFalseBeforeHanging()
    {
        var connection = new FakeDeviceConnection();
        var manager = new DeviceManager(@"D:\Work\STM32\weigh_test1");

        bool result = await manager.ProbeDeviceAsync(connection, CancellationToken.None);

        Assert.False(result);
    }

    private sealed class FakeDeviceConnection : IDeviceConnection
    {
        private readonly TaskCompletionSource _sentCommand =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public event EventHandler<DataReceivedEventArgs>? DataReceived;
        public event EventHandler<ConnectionStateChangedEventArgs>? StateChanged;

        public ConnectionState State => ConnectionState.Connected;
        public string Description => "Fake";
        public string? AllowlistId => "Fake";
        public Task SentCommand => _sentCommand.Task;
        public string? LastCommand { get; private set; }

        public Task ConnectAsync(CancellationToken ct) => Task.CompletedTask;

        public Task DisconnectAsync(CancellationToken ct) => Task.CompletedTask;

        public Task SendCommandAsync(string command, CancellationToken ct)
        {
            LastCommand = command;
            _sentCommand.TrySetResult();
            return Task.CompletedTask;
        }

        public void Receive(string data)
        {
            DataReceived?.Invoke(this, new DataReceivedEventArgs { Data = data });
        }

        public void Dispose()
        {
        }
    }

    public class CommandManagerTests
    {
        [Fact]
        public async Task SendCommandAsync_MatchingReply_ReturnsSuccess()
        {
            var connection = new FakeCommandConnection();
            var manager = new DeviceManager(@"D:\Work\STM32\weigh_test1");
            manager.AttachConnection(connection);
            var commands = new CommandManager(manager);

            Task<CommandResult> send = commands.SendCommandAsync("z");
            await connection.SentCommand;
            connection.Receive("ok z ch1\r\n");

            CommandResult result = await send;
            Assert.True(result.Success);
            Assert.False(result.IsUnknown);
            Assert.Equal("ok z ch1", result.Response);
        }

        [Fact]
        public async Task SendCommandAsync_NoReply_ReturnsUnknownAfterTimeout()
        {
            var connection = new FakeCommandConnection();
            var manager = new DeviceManager(@"D:\Work\STM32\weigh_test1");
            manager.AttachConnection(connection);
            var commands = new CommandManager(manager);

            CommandResult result = await commands.SendCommandAsync("w");

            Assert.False(result.Success);
            Assert.True(result.IsUnknown);
            Assert.Contains("timed out", result.Response, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task SendCommandAsync_ErrorReply_ReturnsError()
        {
            var connection = new FakeCommandConnection();
            var manager = new DeviceManager(@"D:\Work\STM32\weigh_test1");
            manager.AttachConnection(connection);
            var commands = new CommandManager(manager);

            Task<CommandResult> send = commands.SendCommandAsync("t");
            await connection.SentCommand;
            connection.Receive("err t ch1\r\n");

            CommandResult result = await send;
            Assert.False(result.Success);
            Assert.False(result.IsUnknown);
            Assert.Equal("err t ch1", result.Response);
        }

        private sealed class FakeCommandConnection : IDeviceConnection
        {
            private readonly TaskCompletionSource _sentCommand =
                new(TaskCreationOptions.RunContinuationsAsynchronously);

            public event EventHandler<DataReceivedEventArgs>? DataReceived;
            public event EventHandler<ConnectionStateChangedEventArgs>? StateChanged;

            public ConnectionState State => ConnectionState.Connected;
            public string Description => "Fake";
            public string? AllowlistId => "Fake";
            public Task SentCommand => _sentCommand.Task;

            public Task ConnectAsync(CancellationToken ct) => Task.CompletedTask;
            public Task DisconnectAsync(CancellationToken ct) => Task.CompletedTask;

            public Task SendCommandAsync(string command, CancellationToken ct)
            {
                _sentCommand.TrySetResult();
                return Task.CompletedTask;
            }

            public void Receive(string data)
            {
                DataReceived?.Invoke(this, new DataReceivedEventArgs { Data = data });
            }

            public void Dispose()
            {
            }
        }
    }
}
