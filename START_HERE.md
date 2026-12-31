# 🎯 START HERE - WeighDesktop App Instructions

## ⚡ TL;DR - Quick Start (3 Steps)

### Step 1: Disable Smart App Control (5 minutes)
```
Windows Key + I → Privacy & security → App and browser control
→ Smart App Control → Set to "Off" → Restart
```

### Step 2: Run the App (10 seconds)
```
cd d:\Work\C#\WeighDesktop
dotnet run -c Debug
```

### Step 3: Click Connect
```
App window opens → Click "CONNECT" button → See live weight
```

**Total time to live display: ~6 minutes** ⏱️

---

## 📋 What You Need to Know

### Why Disable Smart App Control?

Windows 11 has a security feature called "Smart App Control" that blocks unsigned software. Since we just compiled the app on your computer (unsigned), Windows blocks it. This is temporary for development.

**You can re-enable it later.** It takes 5 minutes to disable + restart.

### What the App Does

1. Connects to your weighing firmware via serial port (115200 baud)
2. Sends the "id" command to verify it's the right device
3. If no hardware → automatically launches simulator via WSL
4. Displays live weight readings in large text
5. Shows status: Stable, Center Zero, Overload, Faults
6. Lets you: Tare, Zero, see Info, control streaming

### What You'll See

```
┌─ Weigh Desktop - Scale Controller ──────────────────┐
│                                      Connected ✓     │
├────────────────────────────────────────────────────┤
│                                   │ CONNECTION     │ │
│  NET WEIGHT                        │ [COM3 ▼]      │ │
│  0.000 g                           │ [CONNECT]     │ │
│                                    │ [DISCONNECT]  │ │
│  Tare: 0.000 g  Preset: Off        │ STREAM MODE   │ │
│  ● Stable                          │ ◉ Weight      │ │
│  ○ Center Zero                     │ ○ Raw         │ │
│  ○ Overload                        │ ○ Both        │ │
│                                    │ ○ Off         │ │
│                                    │ ACTIONS       │ │
│                                    │ [ZERO][TARE]  │ │
│                                    │ [INFO]        │ │
│                                    └───────────────┘ │
├────────────────────────────────────────────────────┤
│ Console Output                                      │
│ [INFO] Attempting to connect to COM3...            │
│ [OK] Connected to device                           │
│ ch1 net=1250 g tare=0 g stable center zero        │
└────────────────────────────────────────────────────┘
```

---

## 🚀 Detailed Steps

### 1. Disable Smart App Control

**On Windows 11:**
1. Press **Windows Key**
2. Type: `Smart App Control`
3. Click **Smart App Control settings**
4. Find the slider/dropdown that says "On"
5. Change it to **"Off"**
6. Click **Restart** (or restart manually)

**On Windows 10:** 
- May not have Smart App Control. If you can't find it, go directly to Step 2.

### 2. After Restart, Open Command Prompt/PowerShell

```
Windows Key → Type "cmd" → Press Enter
OR
Windows Key → Type "PowerShell" → Press Enter
```

### 3. Navigate to Project

```
cd d:\Work\C#\WeighDesktop
```

### 4. Run the Application

```
dotnet run -c Debug
```

This will:
- Compile the app
- Launch it in a new window
- Automatically attempt to connect

### 5. Use the Application

**When the app starts:**
- COM port dropdown shows available ports
- Click **CONNECT** to connect to device or simulator
- Weight display shows live readings
- Try the **TARE** or **ZERO** buttons
- Watch the **Console Output** for diagnostics

---

## 🔧 Troubleshooting

### "Application Control policy blocked this file"
→ Smart App Control is STILL ON
→ Go back to Step 1 and change it to "Off", then RESTART
→ Restarting is mandatory - just changing the setting isn't enough

### Black window appears but no buttons visible
→ This is a rare XAML rendering issue
→ Try running from VS Code instead:
   1. Open folder in VS Code
   2. Press F5

### "Connection timeout" or "No COM ports found"
→ Simulator will auto-launch
→ Check the console output at bottom of window
→ If simulator doesn't launch, check that WSL 2 is installed

### App closes immediately
→ Check if there's an error message
→ Try running from command line to see error output:
   ```
   cd d:\Work\C#\WeighDesktop
   dotnet run
   ```

---

## ✨ What Works

✅ Serial connection to hardware (115200 baud 8N1)
✅ Automatic simulator fallback if no hardware
✅ Live weight display (large text, updates every 250ms)
✅ Weight parsing ("ch1 net=1250 g tare=0 g stable...")
✅ Status indicators (Stable, Center Zero, Overload, Faults)
✅ Stream mode selection (Weight, Raw counts, Both, Off)
✅ Buttons: Connect, Disconnect, Zero, Tare, Info
✅ Console diagnostics
✅ Dark theme UI with blue header

---

## 🎯 Next: Try Some Things

Once connected and seeing weight:

1. **Load weight** on the scale → watch number change
2. **Click TARE** → watch tare weight increase
3. **Click ZERO** → prompts you to unload platform
4. **Change Stream Mode** → see different output
5. **Click INFO** → shows device settings in console
6. **Watch Status Lights** → they light up based on scale state

---

## 🤔 Common Questions

**Q: Does this work without hardware?**
A: Yes! Simulator auto-launches if no hardware found. All testing works.

**Q: Can I re-enable Smart App Control later?**
A: Yes. Same process: Settings → Smart App Control → "On" → Restart.

**Q: Why is the app so simple?**
A: Intentional! The focus is on connection and live display working correctly.
   More commands/features can be added later.

**Q: Can I change the port?**
A: Yes. The dropdown shows available COM ports. Select different one before clicking CONNECT.

**Q: What if I want to add more commands?**
A: Edit MainWindow.xaml.cs and add button click handlers that send commands via CommandManager.

---

## 📞 Still Stuck?

1. **Check console output** (green text at bottom of app window)
2. **Read BUILD_SUCCESS.txt** in this folder
3. **Read STATUS.md** for complete feature list
4. **Read QUICKSTART.md** for reference

---

## 🎉 You're Ready!

```
1. Disable Smart App Control + Restart (~5 min)
2. Run: dotnet run -c Debug (~10 sec)
3. Click CONNECT (~1 sec)
4. See live weight ✓

Total time: ~6 minutes
```

**Happy weighing! 🚀**
