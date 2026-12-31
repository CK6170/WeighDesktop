# Disable Smart App Control to Run the App

**Smart App Control** is blocking locally-compiled .NET executables. Follow these steps:

## Quick Fix (Recommended)

1. Press **Windows Key** and type `Smart App Control`
2. Click the **Smart App Control settings** option
3. Change the setting from **"On"** to **"Off"** (or **"Warn"** to allow with warnings)
4. Click **Restart now** if prompted, or restart your PC
5. After restart, the app will run normally

## Alternative: Run from VS Code (No Restart)

If you don't want to disable Smart App Control system-wide:

1. Open this folder in VS Code
2. Press `F5` to launch the debugger
3. VS Code's debugger often bypasses AppControl policies

## Why This Is Happening

Windows Smart App Control blocks unsigned applications for security. Since we're building the app locally on this PC, it's not signed by a trusted authority, so it's blocked. This is normal during development.

After disabling Smart App Control, you can run the app normally.
