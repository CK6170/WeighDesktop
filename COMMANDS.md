# Firmware Command Reference

## Quick Command Guide

### Display & Status
| Command | Response | Notes |
|---------|----------|-------|
| `id` | `id weigh_test protocol=1` | Identify device (verify on startup) |
| `w` | `ch1 net=X g tare=Y g [stable\|moving] ...` | Show weight (requires calibration) |
| `b` | `ch1 last=X avg=Y` | Show raw counts |
| `info` | Multiline settings display | Check lock, storage, ADC status |
| `help` | List of all commands | Multiline response |

### Weight Operations
| Command | Effect | Notes |
|---------|--------|-------|
| `z` | Set zero within ±2% of capacity | Requires calibration, stable reading |
| `t` | Toggle weighted tare | Clears on channel switch or reboot |
| `t 0` | Clear preset tare | Removes tare offset |
| `t <grams>` | Set preset tare to X grams | Alternative to `t` toggle |

### Calibration Workflow
| Step | Command | Input | Output |
|------|---------|-------|--------|
| 1 | `zero` | Empty platform | Stages zero reading |
| 2 | (wait) | Add known mass | Let it settle |
| 3 | `cal <grams>` | Known mass value | Calculates span factor |
| Cancel | `cal cancel` | - | Resets stage |

**Note**: ADC fault or rate change invalidates staged zero; repeat `zero` before `cal`.

### Channel & Lock
| Command | Effect | Notes |
|---------|--------|-------|
| `ch 1` | Select channel 1 | Clears tare if not locked |
| `ch 2` | Select channel 2 | Clears tare if not locked |
| `lock` | Lock current channel | Prevents switching, requires `unlock` |
| `unlock` | Unlock current channel | Allows switching and defaults |

### ADC & Hardware Settings
| Command | Values | Effect | Notes |
|---------|--------|--------|-------|
| `gain` | 1,2,64,128 | Set amplification factor | Clears calibration |
| `rate` | 10,80 | ADC samples per second | Invalidates staged zero |
| `interval` | single,dual | Weight division strategy | Clears tare on change |
| `filter` | 0-4 or `<taps> <stages>` | Signal smoothing preset or custom | - |

**Presets**: 0=3×4, 1=4×3, 2=6×2, 3=4×4, 4=8×4

### Streaming (Real-time Output)
| Command | Output | Interval | Notes |
|---------|--------|----------|-------|
| `stream b` | Raw counts: `ch1 last=X avg=Y` | 250 ms | Automatic every 250ms |
| `stream w` | Weight line (see `w` command) | 250 ms | Default for UI |
| `stream both` | Both raw and weight | 250 ms | Two lines per report |
| `stream raw` | Numbered samples: `0,10234` `1,10245` ... | Per sample | Every ADC conversion |
| `stream off` | No automatic output | - | Only on-demand commands |

**Important**: Only ONE stream mode active at a time. Multiline responses (help, x, n) may arrive while streaming.

### Settings & Storage
| Command | Effect | Notes |
|---------|--------|-------|
| `save` | Persist current settings to flash | Required to keep changes |
| `defaults yes` | Restore factory settings and clear calibration | Requires confirmation |
| `info` | Display all current settings and status | Use to check lock/storage state |

### Diagnostic Commands
| Command | Output | Notes |
|---------|--------|-------|
| `x` | Dump stored records (CRC, format version) | Multiline, no end marker |
| `n` | Dump stored records as hex | Multiline, no end marker |

## Response Format Examples

### Valid Weight
```
ch1 net=1234 g tare=100 g stable center zero
ch2 net=-50 g pt=250 g moving overload
```

**Fields** (optional in order):
- `netX g` - Net weight in grams
- `tare|ptX g` - Weighted or preset tare
- `stable|moving` - Stability status
- `center` and `zero` - Center zero flag (always together)
- `overload` - Gross exceeds capacity + 9 divisions

### Error States
```
ch1 not calibrated          # Needs calibration
ch1 no data yet             # Initial startup
ch1 adc error               # ADC read failed
ch1 adc saturated           # Reading out of range
ch1 zero error, unload the platform  # Initial zero out of range
ch1 calibration pending     # Waiting for `cal` command
ch1 initial zero pending    # Needs re-zero after settings change
ch1 filter settling         # Average filter not ready
ch1 storage error, unlock yes to recover  # Storage fault
```

## Typical Workflow

### Initial Calibration
```
> ch 1          # Select channel 1
ok ch ch1

> zero          # Stage empty-platform reading
ok zero ch1

> (wait 5 seconds for stability)

> cal 2000      # Calibrate with 2kg test mass
ok cal ch1, saved

> w             # Verify reading
ch1 net=0 g tare=0 g stable center zero

> stream w      # Start continuous weight display
ok stream w
ch1 net=5 g tare=0 g moving
ch1 net=10 g tare=0 g moving
ch1 net=2000 g tare=0 g stable  # Test mass loaded
```

### Tare a Load
```
> t             # Tare (zeros at current weight)
ok t ch1

> (move container)

> w
ch1 net=500 g tare=1500 g stable
```

### Set Preset Tare
```
> t 500         # Preset tare to 500g
ok t ch1

> (reload with any weight)

> w             # Net = Gross - 500
ch1 net=1200 g pt=500 g stable
```

### Emergency Unlock (After Storage Error)
```
> info
...storage=error...

> unlock yes    # Recover by accepting newest valid record
ok unlock ch1, saved

> info          # Verify storage now OK
...storage=ok...
```

## Common Issues

### "calibration pending"
- Means `zero` was sent but `cal` wasn't completed
- Fix: `cal cancel` to reset, then repeat workflow
- Or: Save and restart: `save` then reboot

### "zero error, unload the platform"
- Initial zero is outside ±5% to +15% range
- Fix: Ensure platform is empty, repeat `zero`
- If stuck: `defaults yes` to reset

### "adc error" / "adc saturated"
- Hardware fault or noise
- Try: Check power, reduce noise, restart
- If persistent: Hardware needs service

### "storage error"
- Flash write failure or CRC mismatch
- Fix: `unlock yes` to recover
- Recalibrate if needed

### No response to `stream raw`
- May be very fast or delayed
- Check: Send `stream off` then `stream w` to verify device is alive
- Note: `stream raw` sends per ADC conversion, not rate-limited

## Serial Connection Check

If device isn't responding:

```bash
# From PowerShell or Terminal
# Test serial connection (replace COM3 with actual port)

# Check identification
mode COM3:115200,n,8,1  # Windows
stty -F /dev/ttyUSB0 115200  # Linux/WSL

# Manual test (send "id" with newline)
echo id > COM3:  # Windows
echo id | tee /dev/ttyUSB0  # Linux/WSL

# Expected response: "id weigh_test protocol=1"
```

## Notes

- All command inputs are case-sensitive (lowercase)
- Responses always end with CRLF (`\r\n`)
- Multiline responses (`help`, `x`, `n`) have no end marker—read until prompt
- Streaming and replies share the connection—may interleave
- Maximum command length: 31 printable characters
- Port buffer: 512 bytes (may show buffer full warning on huge data)
