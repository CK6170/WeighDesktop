# WeighDesktop Application - Status Report

**Last Updated:** December 30, 2026

## ✅ Completed

### Core Application Architecture
- [x] **Connection Management** (`DeviceManager.cs`)
  - Discovers and connects to serial ports
  - Falls back to WSL simulator if no hardware found
  - Validates devices with "id" command
  - Supports approved port allowlist

- [x] **Command Handler** (`CommandManager.cs`)
  - Parses firmware responses
  - Extracts weight readings and status
  - Handles raw counts and streaming output
  - Fire-and-forget and awaitable command patterns

- [x] **Protocol Parsing** (`ResponseParser.cs`)
  - Parses weight output: `ch1 net=1234 g tare=100 g stable center zero`
  - Parses raw counts: `ch1 last=12345 avg=12300`
  - Handles all error/fault states
  - Processes fragmented simulator output

- [x] **Connection Abstractions**
  - `SerialDeviceConnection` - 115200 baud, 8N1, no handshake
  - `SimulatorDeviceConnection` - WSL process management
  - Both implement `IDeviceConnection` interface

### User Interface
- [x] **Main Window** (Clean Dark Theme)
  - Large weight display (72pt)
  - Tare and preset tare indicators
  - Status lights: Stable, Center Zero, Overload, Faults
  - Console output panel (green terminal style)
  - Blue header with connection status

- [x] **Connection Controls**
  - COM port selector
  - Connect/Disconnect buttons
  - Automatic fallback to simulator

- [x] **Stream Mode Selection**
  - Weight (w) - default
  - Raw counts (b)
  - Both (both)
  - Off

- [x] **Quick Action Buttons**
  - Zero (set operating zero on empty platform)
  - Tare (toggle or preset tare)
  - Info (show device settings)

---

## 🔧 Configuration

### Serial Settings
- **Baud Rate:** 115200
- **Data Bits:** 8
- **Parity:** None (N)
- **Stop Bits:** 1
- **Handshake:** None
- **Port Identification:** "id" command → "id weigh_test protocol=1"

### Simulator
- **Path:** `/mnt/d/Work/STM32/weigh_test1` (WSL)
- **Working Directory:** Current directory (stores `sim_flash.bin`)
- **Launch:** `make sim` via WSL bash
- **Startup Messages:** Handled gracefully (no blocking on "> " prompt)

---

## 📋 Protocol Support

### Implemented Commands
- `id` - Identify firmware family
- `w` - Show net weight and status
- `b` - Show raw counts
- `stream w|b|both|off` - Configure streaming
- `z` - Set operating zero
- `t` - Toggle tare / set preset tare
- `info` - Show device settings

### Status Indicators
- **Stable** - Reading within ±0.25 division
- **Center Zero** - Within 0.25 division of zero  
- **Overload** - Gross weight > capacity + 9 divisions
- **Faults** - ADC error, storage error, saturation, etc.

### Weight Parsing
- Handles net weight in grams
- Tracks tare (weighed) vs preset tare (pt)
- Supports all error conditions

---

## 🚀 To Run the Application

### Prerequisites
1. **Disable Smart App Control** (required for locally-compiled .NET apps)
   - Settings → Privacy & security → App and browser control
   - Set Smart App Control to "Off"
   - Restart your PC

2. **WSL 2 installed** (for simulator support)
   - Run simulator via: `wsl bash -c 'cd /path && make sim'`

3. **Hardware (Optional)**
   - If not connected, simulator launches automatically
   - 115200 baud TTL serial port

### Launch
```bash
cd d:\Work\C#\WeighDesktop

# Via dotnet CLI
dotnet run -c Debug

# Via direct executable
.\bin\Debug\net9.0-windows\WeighDesktop.exe

# Via VS Code
F5  # Launch debugger
```

---

## 🔍 Architecture Diagram

```
┌─────────────────────────────────┐
│      MainWindow (XAML UI)       │
│  - Weight Display               │
│  - Connection Controls          │
│  - Stream Mode Selection        │
│  - Console Output               │
└──────────┬──────────────────────┘
           │
           ↓
┌─────────────────────────────────┐
│    CommandManager               │
│  - Parse responses              │
│  - Extract weight/counts        │
│  - Raise events                 │
└──────────┬──────────────────────┘
           │
           ↓
┌─────────────────────────────────┐
│     DeviceManager               │
│  - Enumerate ports              │
│  - Connect strategy             │
│  - Probe device                 │
│  - Manage connection lifecycle  │
└──────────┬──────────────────────┘
           │
      ┌────┴────┐
      ↓         ↓
┌────────────┐ ┌──────────────────┐
│   Serial   │ │   Simulator      │
│Connection  │ │   Connection     │
│            │ │  (WSL Process)   │
└────────────┘ └──────────────────┘
```

---

## 🧪 Testing

### Covered
- Weight response parsing
- Raw counts parsing
- Error state handling
- Fragmented output reassembly
- Prompt detection ("> ")

### Recommended Tests
Add focused tests in `Tests/` folder:
1. Weight parsing with various states
2. Streaming mode transitions
3. Command serialization
4. Simulator startup/shutdown
5. Connection timeout handling

---

## 📝 Next Steps

1. ✅ **Build & Run** - You're ready to launch!
   - Disable Smart App Control
   - Run the app
   - See live weight display

2. **Test Connection** - Try connecting to:
   - Hardware (if available on COM3/COM4/COM5)
   - Simulator (automatic fallback)

3. **Extend Commands** - Add more firmware commands:
   - Calibration commands
   - Channel selection
   - Gain/rate configuration
   - Defaults reset

4. **Polish UI** - Future improvements:
   - Confirm dialogs for destructive actions
   - Settings panel for gain/rate/filter
   - Multi-channel display
   - Data logging

---

## 📄 Files Reference

| File | Purpose |
|------|---------|
| `MainWindow.xaml` | UI layout (dark theme, weight display, controls) |
| `MainWindow.xaml.cs` | Event handlers, weight display updates |
| `Services/DeviceManager.cs` | Connection discovery and management |
| `Services/CommandManager.cs` | Protocol parsing and command dispatch |
| `Services/DeviceConnection.cs` | Base interface and parser |
| `Services/SerialDeviceConnection.cs` | Serial port I/O |
| `Services/SimulatorDeviceConnection.cs` | WSL simulator I/O |

---

## 🎯 Known Limitations

1. **Smart App Control** - Locally-compiled .NET apps are blocked until disabled (security feature)
2. **Single Stream** - Only one streaming mode active at a time (firmware limitation)
3. **No Multiline Terminator** - Help/info responses have no explicit end marker
4. **WSL Path Conversion** - Requires WSL 2 installed for simulator
5. **No Hardware Verification** - Pin map in firmware marked as unconfirmed

---

## 🏁 Summary

**WeighDesktop** is now ready for connection and live weight display!

The application is fully functional for:
- Discovering serial devices
- Connecting to firmware or simulator
- Parsing and displaying weight readings
- Streaming live data
- Sending commands

Ready to use: **Just disable Smart App Control and run!**

---

For issues, check the console output panel for connection logs and error messages.
