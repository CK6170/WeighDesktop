# WeighDesktop - Quick Start Guide

## 📦 What You Have

A complete WPF desktop application for controlling STM32 weighing firmware with:

```
┌─────────────────────────────────────────────┐
│  Weigh Desktop - Scale Controller       [X] │
├─────────────────────────────────────────────┤
│  ┌────────────────────────┐  ┌────────────┐ │
│  │                        │  │CONNECTION  │ │
│  │  NET WEIGHT            │  │            │ │
│  │  0.000 g               │  │[COM3     ▼]│ │
│  │                        │  │            │ │
│  │ Tare         Tare      │  │[ CONNECT ] │ │
│  │ 0.000 g      Off       │  │[DISCONNECT]│ │
│  │                        │  │            │ │
│  │ ● STABLE               │  │STREAM MODE │ │
│  │ ● CENTER ZERO          │  │            │ │
│  │ ● OVERLOAD             │  │◉ Weight    │ │
│  │                        │  │○ Raw       │ │
│  │                        │  │○ Both      │ │
│  │                        │  │○ Off       │ │
│  │                        │  │            │ │
│  │                        │  │ACTIONS     │ │
│  │                        │  │            │ │
│  │                        │  │[ ZERO  ]   │ │
│  │                        │  │[ TARE  ]   │ │
│  │                        │  │[ INFO  ]   │ │
│  └────────────────────────┘  └────────────┘ │
│                                              │
│ Console Output                               │
│ [INFO] Application started. Click Connect...│
│ [INFO] Attempting to connect to COM3...    │
│ [OK] Connected to device                    │
│ ch1 net=0 g tare=0 g stable center zero    │
│                                              │
└─────────────────────────────────────────────┘
```

---

## ⚡ One-Time Setup

### 1. Disable Smart App Control (Windows 11)

**Why?** Windows blocks unsigned .NET executables for security. This is temporary for development.

**Steps:**
1. Press **Windows Key**
2. Type: `Smart App Control`
3. Click **Smart App Control settings**
4. Change **On** → **Off**
5. Restart your PC

**Can re-enable later:** Just set it back to "On" after you're done developing.

---

## 🚀 Launch the App

```bash
cd d:\Work\C#\WeighDesktop

# Option 1: Via CLI (Recommended)
dotnet run -c Debug

# Option 2: Direct executable
.\bin\Debug\net9.0-windows\WeighDesktop.exe

# Option 3: VS Code
# Open folder → Press F5
```

---

## 📡 Connection Flow

```
Launch App
    ↓
Check approved COM ports (COM3, COM4, COM5)
    ↓ (if found and device responds to "id")
    ├→ Connect to Hardware ✓
    ↓ (if not found)
    └→ Launch Simulator via WSL ✓
    ↓
Start streaming weight data
    ↓
Display live readings in UI
```

---

## 💡 What Works Now

| Feature | Status | Notes |
|---------|--------|-------|
| Serial Connection | ✅ | 115200 baud, 8N1 |
| Simulator Launch | ✅ | Auto via WSL if no hardware |
| Weight Display | ✅ | 72pt large, real-time |
| Tare Tracking | ✅ | Weighed or preset |
| Status Lights | ✅ | Stable, Center Zero, Overload, Faults |
| Stream Modes | ✅ | Weight, Raw, Both, Off |
| Commands | ✅ | zero, tare, info |
| Console Output | ✅ | Diagnostic + data log |
| Dark Theme | ✅ | Blue header, 1e1e1e background |

---

## 🎯 First Test

1. **Launch:** `dotnet run -c Debug`
2. **Watch console** for startup message
3. **Click Connect** (simulator should auto-launch)
4. **Watch weight display** for live readings

---

## ⚙️ Configuration

### Approved Ports (editable in MainWindow.cs)
```csharp
var approvedPorts = new List<string> { "COM3", "COM4", "COM5" };
```

### Simulator Path (WSL)
```csharp
var simulatorPath = "/mnt/d/Work/STM32/weigh_test1";
```

### Serial Settings (fixed in firmware)
- **Baud:** 115200
- **Format:** 8N1
- **Command:** `id` → `id weigh_test protocol=1`

---

## 🔍 Troubleshooting

| Problem | Cause | Solution |
|---------|-------|----------|
| "Application Control policy blocked" | Smart App Control on | Disable it, then restart |
| Black window, no content | XAML rendering | Try running from VS Code debugger (F5) |
| "Connection timeout" | No device on port | Plug in hardware or simulator auto-starts |
| "No COM ports found" | No hardware | Simulator will launch automatically |
| Simulator won't start | WSL not installed | Install WSL 2 and try again |

---

## 🏗️ Architecture (Simple Version)

```
You → Click Buttons in UI
   ↓
MainWindow Event Handlers
   ↓
CommandManager (parse responses, raise events)
   ↓
DeviceManager (manage connections)
   ↓
Serial/Simulator Connection (I/O)
   ↓
Firmware/Simulator (read sensor, respond)
   ↓
Display updates in UI ← Live weight!
```

---

## 📊 Expected Output

When connected and streaming:

```
Console shows:
[INFO] Attempting to connect to COM3...
[OK] Connected to device
[OK] Stream mode: weight

Then repeatedly:
ch1 net=1250 g tare=0 g stable
ch1 net=1252 g tare=0 g stable
ch1 net=1250 g tare=0 g stable
```

Weight display updates live with each reading.

---

## ✨ Next Steps

1. ✅ **Disable Smart App Control** (one-time)
2. ✅ **Run the app** (`dotnet run -c Debug`)
3. ✅ **Connect to device** or simulator (click button)
4. ✅ **See live weight** displayed
5. 🔄 **Try commands** (Zero, Tare, Info buttons)

---

## 📞 Support

If you get stuck:
1. Check **Console Output** panel (bottom of window) for error messages
2. Verify **port selection** (dropdown at top-right)
3. Check **Windows Event Viewer** for system errors
4. Verify **WSL 2** is installed (for simulator)
5. Confirm **hardware** is powered and USB connected

---

**Ready to go! Just disable Smart App Control and run. You'll see live weight readings within seconds.** 🚀
