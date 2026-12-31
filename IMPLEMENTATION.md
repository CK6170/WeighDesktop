# Weigh Desktop Controller - Implementation Guide

## Overview
This WPF desktop controller connects to weighing firmware via serial port or WSL-based simulator. It provides real-time weight display, calibration controls, and diagnostics.

## Project Structure

### Services/
Core connection and protocol handling:
- `DeviceConnection.cs` - Interface, enums, protocol parser, response models
- `SerialDeviceConnection.cs` - Serial port implementation (115200 baud, 8N1)
- `SimulatorDeviceConnection.cs` - WSL simulator process integration
- `DeviceManager.cs` - Device discovery, connection lifecycle, fallback to simulator
- `CommandManager.cs` - High-level command interface and event routing

### UI/
- `MainWindow.xaml` - Layout with device status, weight display, command buttons, console
- `MainWindow.xaml.cs` - Event handlers, state management, UI updates
- `InputDialog.xaml` - Reusable dialog for numeric input

### Tests/
- `ParserTests.cs` - Protocol parsing unit tests (Xunit)

## Building the Project

### Prerequisites
- .NET 10.0 or later
- Windows 10/11
- WSL with accessible firmware simulator (at `/mnt/d/Work/STM32/weigh_test1`)

### From Command Line
```bash
cd D:\Work\C#\WeighDesktop

# Restore packages
dotnet restore

# Build release
dotnet build -c Release

# Run application
dotnet run

# Run tests
cd Tests
dotnet test
```

### From Visual Studio
1. Open `WeighDesktop.sln` or the folder in Visual Studio 2022
2. Build > Build Solution (Ctrl+Shift+B)
3. Debug > Start Debugging (F5)

## Connection Flow

1. **Startup**: User clicks "Connect" button
2. **Discovery**: 
   - Try approved COM ports (from allowlist) in order
   - Send `id` command and verify `protocol=1` response
   - If successful, attach to serial port
3. **Fallback**:
   - If no hardware device found, launch simulator via WSL
   - Simulator runs in app-specific working directory
   - `sim_flash.bin` persists settings across runs
4. **UI Mode**:
   - Serial: Shows port name and "SIMULATOR MODE" label is hidden
   - Simulator: Shows working directory and "SIMULATOR MODE" label (gold)

## Protocol Details

### Device Identification
```
> id
id weigh_test protocol=1
```

### Weight Output (default: "stream w")
```
ch1 net=1234 g tare=100 g stable center zero
ch2 net=5000 g pt=500 g moving overload
```

### Error States
- `adc error` - ADC read failure, no data available
- `adc saturated` - Reading out of range
- `not calibrated` - Channel needs calibration
- `no data yet` - Initial startup before first reading
- `zero error, unload the platform` - Initial zero out of safe range (-5% to +15%)
- `calibration pending` - Waiting for `cal` command after `zero`
- `storage error` - Firmware flash read/write failure (fix with `unlock yes`)

### Raw Counts (stream b/raw)
```
ch1 last=12345 avg=12300
0,10234
1,10245
...
```

### Command Categories
- **Weight**: `w`, `b`, `z`, `t`, `t <grams>`
- **Calibration**: `zero`, `cal <grams>`, `cal cancel`
- **Control**: `ch 1|2`, `lock`, `unlock`, `rate 10|80`, `gain 1|2|64|128`
- **Streaming**: `stream b|w|both|raw|off`
- **Settings**: `save`, `defaults yes`, `info`

**Important**: Only one stream mode may be active. Default to "stream w" for weight display.

## Key Features Implemented

### Connection Management
✅ Serial port with proper handshake settings  
✅ WSL simulator process management  
✅ Approved port allowlist  
✅ Device probe with timeout and fallback  
✅ Graceful disconnect and resource cleanup  

### Protocol Parsing
✅ Fragmented input handling (simulator prompt ">" without newline)  
✅ CRLF line termination  
✅ Multiline response buffering (help, storage dump)  
✅ Atomic command serialization  

### Weight Display
✅ Net/tare/preset tare display  
✅ Stability indicator (Stable/Moving)  
✅ Center zero flag  
✅ Overload detection (never shows as zero)  
✅ Fault states with error messages  

### User Commands
✅ Channel selection (with lock detection)  
✅ Zero/tare/preset tare  
✅ Calibration workflow (zero → cal → save)  
✅ ADC gain/rate configuration  
✅ Stream mode selection  
✅ Defaults restore with confirmation  
✅ Raw console for expert use  

### Diagnostics
✅ Console output buffer with scrolling  
✅ Connection status indicator  
✅ Simulator mode indicator  
✅ Error message display  
✅ Raw count display (for troubleshooting)  

## Testing

Run parser tests to verify protocol handling:
```bash
cd Tests
dotnet test
```

Tests cover:
- Identity response parsing
- Weight reading with all state combinations
- Raw counts parsing with negative values
- Error message formatting
- Fragmented input (prompt handling)
- Multiline response buffering

## Troubleshooting

### Connection Issues
- **"No weighing device found"**: 
  - Verify serial port is correct (COM3, COM4, etc.)
  - Try `ch1` → `id` manually to test port
  - Ensure simulator path is correct

- **"Simulator failed to start"**:
  - Verify WSL is installed and working (`wsl --version`)
  - Check simulator source compiles: `cd /mnt/d/Work/STM32/weigh_test1 && make sim`
  - Verify working directory permissions

### Protocol Issues
- **Missing responses**: Multiline responses (help, x, n) have no end marker. Keep reading.
- **Stuck streaming**: Send `stream off` to stop. Streaming doesn't pause for commands.
- **Stale data**: Check simulator time (`stream rate <ms>` defaults to 250ms). On hardware, timing is determined by ADC rate.

### Device Status
- Use `info` command to check:
  - Lock state (channel locked prevents switching)
  - Storage status (error means invalid calibration record)
  - ADC status (error indicates hardware fault)
  - Filter and gain configuration

## Next Steps

1. **Build & Test**:
   - Restore NuGet packages
   - Run unit tests for parser
   - Build solution
   - Run application and test Connect button

2. **Hardware Testing** (when available):
   - Verify serial settings: 115200 baud, 8N1
   - Test with known test mass for calibration
   - Verify lock/unlock channel workflow
   - Test gain changes (requires re-calibration)

3. **Enhancements**:
   - Add calibration wizard dialog
   - Persist approved port list to config file
   - Add data export (CSV)
   - Implement chart/graph for weight history
   - Add preset tare profiles
   - Implement scheduled exports/logging

## Architecture Notes

### Abstraction Layers
1. **IDeviceConnection**: Serial or Simulator subprocess (interchangeable)
2. **ProtocolParser**: Handles fragmented, multiline, and prompt-based protocol
3. **ResponseParser**: Parses specific firmware responses
4. **CommandManager**: Serializes commands, routes responses to events
5. **MainWindow**: UI state machine consuming events

### Thread Safety
- All device I/O happens on background threads
- UI updates dispatched to WPF Dispatcher
- CommandManager serializes commands with SemaphoreSlim
- Parser maintains no mutable shared state

### Error Handling
- Connection errors surface in ConnectionState.Error
- Protocol parse failures are silent (don't match, skip line)
- Device faults displayed as ErrorMessage in readings
- Timeouts use Task cancellation tokens (default 1-2 seconds)

### Resource Cleanup
- Dispose all connections before closing
- CancellationTokens are linked to window lifetime
- Background tasks cancelled on disconnect
- Serial ports and processes explicitly closed
