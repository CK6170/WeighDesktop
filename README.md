# Weigh Desktop Controller

WPF desktop application for controlling STM32 weighing firmware via serial port or WSL-based simulator. Provides real-time weight display, calibration, and diagnostics.

## Quick Start

### Prerequisites
- Windows 10/11
- .NET 10.0 SDK or Runtime
- For simulator: WSL with installed build tools (gcc, make)

### Build from Command Line
```bash
cd D:\Work\C#\WeighDesktop

# Restore dependencies
dotnet restore

# Build
dotnet build -c Release

# Run
dotnet run
```

### Open in Visual Studio
1. File → Open → Folder → Select `D:\Work\C#\WeighDesktop`
2. Wait for solution to load
3. Build → Build Solution (Ctrl+Shift+B)
4. Debug → Start Debugging (F5)

## Features

### Connection Management
- **Serial Port**: 115200 baud, 8N1, no handshake
  - Automatically probes approved ports (configurable allowlist)
  - Verifies device with `id` command (expects `id weigh_test protocol=1`)
  - Clean disconnect and resource cleanup

- **WSL Simulator Fallback**: 
  - Runs `make sim` in firmware source directory via WSL
  - Working directory isolation (sim_flash.bin persists settings)
  - "SIMULATOR MODE" indicator in gold
  - Supports all firmware commands

### Weight Display
- **Real-time metrics**:
  - Net weight in grams
  - Tare weight (or preset tare)
  - Stability status (Stable/Moving)
  - Center zero indicator
  - Overload warning (never shows faults as zero)
  
- **Error messages**:
  - ADC errors and saturation
  - Calibration states
  - Zero errors
  - Storage faults with recovery instructions

### Commands & Controls

**Weight Operations**:
- Zero (z) - Zero within calibrated range
- Tare (t) - Toggle weighted tare
- Preset Tare (t <grams>) - Set fixed tare offset

**Calibration Workflow**:
1. Zero (zero) - Stage empty-platform reading
2. Place known mass on platform
3. Calibrate (cal <grams>) - Calculate and save calibration
4. Cancel Cal (cal cancel) - Reset if needed

**Settings**:
- Gain (1, 2, 64, 128) - ADC amplification
- Rate (10, 80) - Samples per second
- Filter (preset or custom) - Signal smoothing
- Lock/Unlock - Prevent channel switching
- Save - Persist settings to flash
- Defaults - Restore factory settings

**Streaming Modes**:
- Off - No automatic output
- Raw Counts (b) - ADC counts
- Weight (w) - Net weight (default)
- Both - Counts and weight
- Raw Samples (raw) - Every ADC conversion

**Diagnostics**:
- Info - Display current settings
- Raw console - Send arbitrary commands
- Output buffer - View all device responses

## Architecture

### Services Layer
- `IDeviceConnection` - Abstract serial or simulator connection
- `SerialDeviceConnection` - Serial port implementation
- `SimulatorDeviceConnection` - WSL subprocess management
- `DeviceManager` - Device discovery and lifecycle
- `CommandManager` - Protocol handling and event routing
- `ProtocolParser` - Fragmented input, multiline responses, prompts
- `ResponseParser` - Device response parsing

### UI Layer
- `MainWindow` - Main application window with device controls
- `InputDialog` - Reusable numeric input dialog
- `DeviceState` - In-memory device state tracking

### Protocol Features
✅ Fragmented input handling (simulator prompt ">" without newline)
✅ CRLF termination detection  
✅ Multiline response buffering  
✅ Atomic command serialization  
✅ Timeout-based command completion  
✅ Error state preservation  

## Configuration

### Approved Ports (Allowlist)
To specify approved serial ports, modify `MainWindow_Loaded`:
```csharp
_approvedPorts = new() { "COM3", "COM4" };
```

The app will probe these in order. If none respond with valid identity, it falls back to simulator.

### Simulator Path
Default: `/mnt/d/Work/STM32/weigh_test1`

Change in `ConnectButton_Click`:
```csharp
string simulatorPath = "/mnt/d/Work/STM32/weigh_test1";
```

## Testing

### Run Unit Tests
```bash
cd Tests
dotnet test
```

Tests verify:
- Protocol parsing (identity, weight, raw counts)
- Error state detection
- Fragmented input handling
- Multiline response buffering

### Manual Testing
1. Connect to device/simulator
2. Verify weight display updates
3. Test each command button
4. Send raw commands via console
5. Check error handling and recovery

## Troubleshooting

### "No weighing device found"
- **Hardware not connected?**
  - Check USB cable and port in Device Manager
  - Verify serial settings (115200, 8N1)
  - Try manual test: open COM port in Terminal at 115200, send `id<Enter>`
  
- **Wrong port in allowlist?**
  - Use Device Manager to find correct port
  - Add to `_approvedPorts` list
  
- **Simulator unavailable?**
  - Verify WSL is installed: `wsl --version`
  - Check simulator compiles: `cd /mnt/d/Work/STM32/weigh_test1 && make sim`
  - Ensure paths are correct (uses Windows → WSL path conversion)

### "Simulator failed to start"
- Check WSL and build tools: `wsl gcc --version`
- Verify firmware path is correct
- Build simulator manually: `wsl bash -c "cd /mnt/d/Work/STM32/weigh_test1 && make sim"`
- Check working directory is writable

### Weight display shows error
- Check `info` command for storage/ADC status
- If storage error: `unlock yes` to recover
- If ADC error: restart application
- If not calibrated: perform calibration workflow

### Commands not responding
- Verify streaming is not interfering: send `stream off`
- Check console for error messages
- Try `info` to verify device state
- Reconnect if connection is stale

## Implementation Details

### Protocol Serialization
Commands are serialized via `SemaphoreSlim` to ensure UART buffer doesn't overflow. Each command waits 10ms after sending.

### Response Parsing
Responses may arrive fragmented:
- Parser buffers incomplete lines
- Multiline responses (help, x, n) have no end marker - keep reading
- Simulator prompt ">" arrives without newline - special handling

### Device State
`DeviceState` tracks:
- Selected channel (1 or 2)
- Last weight reading per channel
- Last raw counts per channel
- Lock state
- Stream mode
- Settings (gain, rate, interval mode)

### Error Handling
- Connection errors surface in `ConnectionState.Error` event
- Parse failures are silent (line skipped)
- Fault states displayed as error message, never as zero weight
- Timeouts cancel async operations (default 1-2 seconds)

### Resource Cleanup
- Dispose connections before closing application
- Cancel background tasks on disconnect
- Close serial ports explicitly
- Kill simulator process on timeout
- All streams properly disposed

## Notes for Future Enhancement

1. **Persistent Configuration**:
   - Save approved ports to config file
   - Remember last-used device
   - Save calibration profiles

2. **Data Logging**:
   - Export weight history to CSV
   - Timestamp readings
   - Graph trends over time

3. **Advanced UI**:
   - Live weight chart/graph
   - Calibration wizard dialog
   - Preset tare profiles with names
   - Batch operations

4. **Hardware Features** (when board is available):
   - Test all pins against schematic
   - Verify ADC noise handling
   - Validate storage reliability
   - Test fault recovery (ADC timeout, stuck DOUT)

## References

- [Firmware README](D:\Work\STM32\weigh_test1\readme.md)
- [CLI Commands](D:\Work\STM32\weigh_test1\src\cli.c)
- [Simulator](D:\Work\STM32\weigh_test1\tools\sim.c)
- [Implementation Details](IMPLEMENTATION.md)

## License

This controller is provided as-is for firmware development and testing. The firmware itself is experimental and not certified for legal-for-trade use.
