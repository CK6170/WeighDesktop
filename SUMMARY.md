# Weigh Desktop Controller - Implementation Summary

## Project Overview
A complete WPF desktop application for controlling STM32 weighing firmware. The controller connects via serial port or falls back to a WSL-based simulator, providing real-time weight display, calibration controls, and diagnostics.

## Files Created

### Core Services
1. **Services/DeviceConnection.cs** (228 lines)
   - `IDeviceConnection` interface (abstract layer)
   - `ConnectionState` enum
   - `ProtocolParser` class (handles fragmented input, multiline responses, simulator prompts)
   - `ResponseParser` class (parses firmware responses)
   - Data models: `WeightReading`, `RawCountsReading`

2. **Services/SerialDeviceConnection.cs** (146 lines)
   - Serial port implementation (115200 baud, 8N1)
   - Background read loop
   - Command serialization with SemaphoreSlim
   - Proper resource cleanup

3. **Services/SimulatorDeviceConnection.cs** (200 lines)
   - WSL subprocess management
   - Path conversion (Windows → WSL)
   - Process lifecycle (connect, send commands, disconnect)
   - Fallback device when hardware unavailable

4. **Services/DeviceManager.cs** (103 lines)
   - Device discovery and selection
   - Approved port allowlist
   - Fallback to simulator
   - Device probe with identity verification

5. **Services/CommandManager.cs** (165 lines)
   - High-level command interface
   - Response routing to events
   - Command serialization
   - Device state tracking

### User Interface
6. **MainWindow.xaml** (220 lines)
   - Status bar (connection, device, simulator indicator)
   - Weight display (net, tare, stability, overload)
   - Channel selection (with lock indicator)
   - Streaming mode buttons
   - Command buttons (weight, calibration, settings, diagnostics)
   - Raw console (command input, output buffer)

7. **MainWindow.xaml.cs** (380 lines)
   - Connection management
   - UI state machine
   - Event handlers for all commands
   - Weight display updates
   - Console output buffering
   - Input dialogs for numeric parameters

8. **InputDialog.xaml** (13 lines)
   - Reusable numeric input dialog
   - Prompt text, default value, OK/Cancel

9. **InputDialog.xaml.cs** (26 lines)
   - Dialog event handlers

### Testing
10. **Tests/ParserTests.cs** (285 lines)
    - Identity response parsing
    - Weight reading parsing (all states)
    - Raw counts parsing (positive, negative)
    - Protocol parser (fragmented, multiline, prompts)
    - Error state detection

11. **Tests/WeighDesktop.Tests.csproj**
    - Xunit test framework configuration
    - Project reference to main application

### Documentation
12. **README.md** (253 lines)
    - Quick start guide
    - Feature overview
    - Build instructions
    - Configuration guide
    - Troubleshooting
    - Architecture overview

13. **IMPLEMENTATION.md** (248 lines)
    - Detailed protocol specification
    - Connection flow diagram
    - Command categories
    - Testing procedures
    - Troubleshooting by symptom
    - Thread safety notes

14. **WeighDesktop.csproj** (updated)
    - Added System.IO.Ports package reference

## Key Features Implemented

### ✅ Connection Management
- Serial port with proper handshake settings (115200, 8N1)
- WSL simulator process management
- Approved port allowlist
- Device probe with timeout
- Graceful fallback to simulator

### ✅ Protocol Parsing
- Fragmented input handling (simulator prompt ">" without newline)
- CRLF line termination
- Multiline response buffering (help, storage dumps)
- Atomic command serialization

### ✅ Weight Display
- Net/tare/preset tare (never displays faults as zero)
- Stability status (Stable/Moving)
- Center zero indicator
- Overload warning
- Raw count display (last, average)
- Error messages with recovery instructions

### ✅ User Commands
- Weight operations (zero, tare, preset tare)
- Calibration workflow (zero → cal → save)
- ADC settings (gain, rate, filter)
- Channel management (select, lock, unlock)
- Streaming modes (off, raw counts, weight, both, raw samples)
- System commands (info, save, defaults)
- Raw console for expert use

### ✅ Diagnostics
- Connection status indicator
- Simulator mode indicator (gold, only when active)
- Device description (port name or working directory)
- Error state display
- Raw count display for troubleshooting
- Output console buffer with scrolling
- Command/response history

### ✅ Error Handling
- Distinguishes missing hardware from busy ports
- Shows unsupported response errors
- Displays connection failures with reasons
- Properly handles ADC/storage faults
- Surfaces calibration pending states
- Never silently hides errors

### ✅ Code Quality
- Nullable reference types enabled (#nullable enable)
- Proper async/await throughout
- SemaphoreSlim for thread safety
- CancellationToken support
- Event-driven architecture
- No blocking calls in UI thread
- Resource cleanup in Dispose patterns

## Protocol Implementation

### Device Identification
```
> id
id weigh_test protocol=1
```

### Weight Output Example
```
ch1 net=1234 g tare=100 g stable center zero
ch2 net=5000 g pt=500 g moving overload
```

### Streaming Modes (default: "stream w")
- `b` - Raw counts: `ch1 last=12345 avg=12300`
- `w` - Weight (shown above)
- `both` - Both raw and weight
- `raw` - Numbered samples: `0,10234` `1,10245` ...
- `off` - No automatic output

### Error States Handled
- `adc error` - ADC read failure
- `adc saturated` - Out of range reading
- `not calibrated` - Channel needs calibration
- `no data yet` - Initial startup
- `zero error, unload the platform` - Initial zero out of safe range
- `calibration pending` - Waiting for `cal` command
- `initial zero pending` - Repeating zero after gain/interval change
- `filter settling` - Averaging filter not ready
- `storage error` - Flash fault (recoverable with `unlock yes`)

## Testing Coverage

### Protocol Parser Tests
- ✅ Identity response parsing
- ✅ Weight reading with all state flags
- ✅ Preset tare vs weighted tare
- ✅ Error message extraction
- ✅ Raw counts (positive, negative)
- ✅ Fragmented line buffering
- ✅ Multiline response handling
- ✅ Simulator prompt detection

### Response Parser Tests
- ✅ Valid weight format
- ✅ All error state variations
- ✅ Center zero flag parsing
- ✅ Overload detection
- ✅ Stability status

## Architecture Decisions

### Abstraction Layers
1. **IDeviceConnection** - Interchangeable serial/simulator backend
2. **ProtocolParser** - Handles fragmented protocol details
3. **ResponseParser** - Firmware response semantics
4. **CommandManager** - High-level command interface
5. **MainWindow** - UI state machine

### Thread Safety
- Background read loops on separate tasks
- UI updates dispatched to WPF Dispatcher
- CommandManager serializes commands with SemaphoreSlim
- Parser maintains no mutable shared state

### Error Handling Philosophy
- Surface all errors to user (never silently fail)
- Provide recovery instructions for known faults
- Timeout-based command completion (don't block forever)
- Graceful degradation (simulator fallback if hardware unavailable)

## Build & Run

### Prerequisites
- .NET 10.0 SDK
- Windows 10/11
- WSL (optional, only needed for simulator)

### Build
```bash
cd D:\Work\C#\WeighDesktop
dotnet restore
dotnet build -c Release
```

### Run
```bash
dotnet run
```

### Tests
```bash
cd Tests
dotnet test
```

## Configuration Points

1. **Approved Ports** (MainWindow.xaml.cs, MainWindow_Loaded):
   ```csharp
   _approvedPorts = new() { "COM3", "COM4" };
   ```

2. **Simulator Path** (MainWindow.xaml.cs, ConnectButton_Click):
   ```csharp
   string simulatorPath = "/mnt/d/Work/STM32/weigh_test1";
   ```

3. **Command Timeouts** (CommandManager.SendCommandAsync):
   - Default: 1-2 seconds
   - Customizable per command

4. **Connection Settings** (SerialDeviceConnection):
   - Baud: 115200 (fixed)
   - Data bits: 8 (fixed)
   - Parity: None (fixed)
   - Stop bits: 1 (fixed)
   - Handshake: None (fixed)

## Known Limitations

1. **Filter Configuration**: Not implemented in UI (use raw console: `filter 0..4`)
2. **Data Logging**: Not implemented (future enhancement)
3. **Calibration Wizard**: Basic dialogs only (could be more guided)
4. **Multiple Devices**: Only one device at a time
5. **Port Persistence**: Allowlist not saved to config (reload each startup)

## Future Enhancements

1. **Configuration File**: Save approved ports, last device, preferences
2. **Data Export**: CSV export of weight history with timestamps
3. **Charting**: Real-time weight trend graph
4. **Calibration Wizard**: Step-by-step guided calibration with validation
5. **Profiles**: Named preset tare/gain configurations
6. **Batch Operations**: Queue multiple commands, generate reports
7. **Networking**: Allow remote access via TCP/serial tunnel
8. **Hardware Test**: Complete pin verification checklist

## Notes for Integration

### When Hardware Becomes Available
1. Update port allowlist with actual COM port
2. Verify serial connection and baud rate
3. Test `id` command manually
4. Run through all command workflows
5. Verify ADC fault handling (stuck DOUT, timeout, overrun)
6. Test storage reliability (power cycle during save)
7. Validate error recovery (unlock after fault)

### For Production Deployment
1. Add configuration file (XML/JSON)
2. Persist approved port list
3. Implement proper logging
4. Add crash reporting
5. Secure saved settings
6. Add firmware version checking
7. Create installer with driver setup

## References

- Firmware: `D:\Work\STM32\weigh_test1\readme.md`
- CLI Commands: `D:\Work\STM32\weigh_test1\src\cli.c`
- Simulator: `D:\Work\STM32\weigh_test1\tools\sim.c`

---

**Total Lines of Code**: ~2,500 (including UI, services, tests, docs)
**Languages**: C# (WPF), XAML
**.NET Target**: net10.0-windows
**Key Dependencies**: System.IO.Ports
**Test Framework**: Xunit
