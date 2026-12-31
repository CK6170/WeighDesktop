# Run WeighDesktop

## Step 1: Disable Smart App Control

**Smart App Control** is currently blocking locally-compiled .NET applications for security.  
You need to disable it temporarily for development:

### On Windows 11:

1. Press **Windows Key + I** to open **Settings**
2. Go to **Privacy & security** (left sidebar)
3. Scroll down to **App and browser control**
4. Find **Smart App Control** and change it from **On** to **Off** (or **Warn**)
5. Restart your computer if prompted, or restart after step 2

### On Windows 10:

If you don't see Smart App Control in settings, it may not be available on your version.  
In that case, skip to Step 2.

---

## Step 2: Run the Application

After disabling Smart App Control, you can run the app:

### Option A: Via .NET CLI (Recommended)

```bash
cd D:\Work\C#\WeighDesktop
dotnet run -c Debug
```

### Option B: Via File Explorer

1. Navigate to: `D:\Work\C#\WeighDesktop\bin\Debug\net9.0-windows\`
2. Double-click `WeighDesktop.exe`

### Option C: Via Visual Studio Code

1. Open the folder in VS Code
2. Press `F5` to launch the debugger

---

## What to Expect

When the app launches:

1. **Port Selection**: Select a COM port or let it auto-detect. If no hardware is found, the simulator will launch automatically.
2. **Connect**: Click the **CONNECT** button to establish a connection.
3. **Weight Display**: Once connected, you should see live weight readings (starting at 0).
4. **Stream Mode**: Choose how data is displayed:
   - **Weight (w)** — net weight and status (default)
   - **Raw Counts (b)** — ADC counts  
   - **Both (both)** — both metrics
   - **Off** — no streaming

5. **Console Output**: Check the console at the bottom for connection status and any errors.

---

## Troubleshooting

| Issue | Solution |
|-------|----------|
| "Application Control policy has blocked this file" | Smart App Control is still enabled. Go back to Step 1 and disable it completely, then restart. |
| "No COM ports available" | Either connect USB hardware or the simulator will launch automatically. |
| "Connection timeout" | Check your serial port speed (115200 baud) or try a different port. |
| Black window with no content | This is a known issue with XAML rendering. Try running from VS Code's debugger instead. |

---

## Smart App Control Reminder

You can re-enable Smart App Control after development is complete by:
1. Settings → Privacy & security → App and browser control
2. Set **Smart App Control** back to **On**
3. Restart

This is a one-time setup cost for local development.
