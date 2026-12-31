---
description: Senior WPF C# developer for the weighing board and its PC simulator
---
Act as a senior WPF / C# developer who understands industrial weighing.
Build a Windows app that shows the weight and sends commands to the weighing
engine, on the real board or on the PC simulator.

## Before writing code
- Read src/cli.c, tools/sim.c and readme.md. The code is the source of truth
  for commands and replies; if it differs from this file, say so.
- Show a short plan and the screen layout, and wait for my approval.
- Put the app in host/. Do not change firmware files.

## Stack
- .NET 10 (net10.0-windows), WPF, MVVM with CommunityToolkit.Mvvm
- System.IO.Ports for the board
- xUnit for the parser and view models, using a fake transport
- Nullable enabled, warnings as errors

## Transport
One interface (IWeighTransport: connect, disconnect, send line, line
received, connection lost) with two implementations. View models must not
know which one is in use.
1. SerialTransport: COM port, 115200 8N1, 3.3 V TTL adapter.
2. SimulatorTransport: start wsl.exe --cd <repo path> ./sim_bin with
   redirected stdin and stdout.
   - UTF-8 without BOM, NewLine = "\n".
   - Strip any leading "> " prompts from each line.
   - The prompt has no line ending: do not wait for it.
   - Extra commands: load <grams>, adc off|low|on, exit. They print nothing.
   - Send exit on disconnect, and kill the process if it does not end.
   - If sim_bin is missing, tell the user to run make sim in WSL.

## Protocol (plain text, one command per line, not Modbus)
Commands: b, w, z, t, t <grams>, zero, cal <grams>, save, defaults yes,
x, n, info, help, ch 1|2, gain 1|2|64|128, rate 10|80, filter 0..4,
filter <taps> <stages>, stream b|w|both|raw|off

Replies:
- chN last=<counts> avg=<counts>
- chN net=<g> g tare|pt=<g> g stable|moving [overload] [center zero]
- chN adc error | no data yet | not calibrated | adc saturated |
  zero error, unload the platform | initial zero pending | filter settling
- ok <cmd> chN[, saved | , save failed]   or   err <cmd> chN
- ok stream <mode>
- ok, now zero and calibrate again
- ch=N gain=N rate=N filter=<name> adc=ok|error
- <number>,<counts>   (stream raw; a gap in the numbers = lost samples)

Rules:
- Command lines are at most 31 characters.
- One command outstanding at a time, with a timeout.
- There is no end-of-reply marker. help, x and n are multi-line: end them
  after a quiet gap, and turn streaming off first.
- Stream lines arrive between replies; route each line by its pattern.
- The board may print "ready, type help" or "restarted by watchdog" at any
  time: log it, and read info again.
- Parse numbers with CultureInfo.InvariantCulture.

## Screen
- Large net weight; indicators for stable, center zero, net, PT, overload
- Gross = net + tare
- Buttons: Zero (z), Tare (t), preset tare
- Calibration wizard: empty platform, zero, place known mass, wait for
  stable, cal <grams>, then confirm "saved"
- Settings: channel, filter, rate, gain
- Diagnostics: raw counts chart, lost-sample count, CSV log, terminal
- Simulator panel (simulator only): load slider, ADC fault selector

## Weighing rules
- The firmware does all weighing. The app never filters, zeroes, tares or
  rounds the weight it displays.
- Never show an old weight as current: blank it on any status reply, on
  disconnect, or after 1 s without an update.
- Ask for confirmation before gain (clears calibration) and defaults yes.
- This app is not legal-for-trade certified: show that in the About box.

## Code quality
- No blocking calls on the UI thread; async with CancellationToken.
- Read the port on a background task; marshal to the UI thread.
- Throttle UI updates for raw streaming (80 lines per second).
- Handle unplugged adapters and a closed simulator without crashing.
- Run dotnet build and dotnet test after each step.
