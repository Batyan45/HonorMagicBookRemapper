# HONOR MagicBook Remapper

A small, portable Windows tray application for remapping the otherwise inaccessible
special keys and touchpad edge gestures on the HONOR MagicBook Art 14.

![Honor MagicBook Remapper settings window](images/window.png)

The application was developed and tested on:

- HONOR MagicBook Art 14, model `MRB-XXX`, SKU `C233`
- BIOS `2.06`
- Windows 11 x64
- touchpad device `TOPS0102`, VID/PID `35CC:0104`, collection `COL05`

Other MagicBook models may use different OEM event codes, HID collections, or report
formats. They are not supported unless their hardware events match the values documented
below. But you can still try the application and send feedback or create issues on GitHub if it works for you.

## Features

- Runs as a single lightweight tray process; there is no service or installer.
- Does not require HONOR PC Manager.
- Reads the three special function-key events directly from HONOR's OEM WMI provider.
- Reads only the dedicated vendor-defined touchpad HID collection, not normal keyboard
  input or pointer movement.
- Supports built-in actions, user-defined keyboard shortcuts, and launching a selected
  program or shortcut.
- Stores portable settings next to the executable in `settings.ini`.
- Uses event-driven WMI and a blocking HID read instead of continuous polling.
- Can apply the four documented HONOR battery protection presets directly through the
  firmware WMI interface.
- Can set the touchpad haptic motor to low, medium, or high directly through HID.
- Can set the keyboard backlight to off, low, or high and optionally restore the saved
  level whenever the tray application starts.
- Provides on-demand, read-only firmware diagnostics for battery thresholds, keyboard
  backlight state, CPU/battery temperatures, and both fan speeds.
- Has no network access, telemetry, updater, registry changes, or automatic startup entry.

## Default mappings

| Physical control | Hardware event | Default action |
| --- | --- | --- |
| Fn+F10 special key | OEM WMI `0x28A` | Task Manager (`Ctrl+Shift+Esc`) |
| Fn+F11 special key | OEM WMI `0x28B` | Clipboard history (`Win+V`) |
| Fn+F12 special key | OEM WMI `0x28E` | Windows Snipping Tool overlay (`Win+Shift+S`) |
| Touchpad left edge, up/down | HID `0E 03 01/02` | Display brightness, 10 percentage-point step |
| Touchpad right edge, up/down | HID `0E 04 01/02` | System volume |

The touchpad reports are nine bytes long. The table shows the first three significant
bytes. A 70 ms per-edge rate limiter prevents a single physical movement from producing
an excessive number of actions.

## Installation and use

1. Download `HonorMagicBookRemapper.exe` from the latest release, or download the release
   ZIP and extract it to a writable folder.
2. Run the executable. The tray application and all remapping work without administrator
   rights. Firmware reads and writes request one-time UAC approval when needed.
3. Find the green **H** icon in the notification area.
4. Right-click the icon to pause/resume remapping, open **Settings**, inspect status, or
   exit.

The application creates `settings.ini` and `HonorMagicBookRemapper.log` beside the EXE.
Keep the executable in a folder where your account can write if you want settings and
diagnostic logging to persist.

To start it with Windows, create a shortcut yourself in `shell:startup`. The application
intentionally does not modify startup configuration.

## Configuration

Each of the three special keys can be assigned to:

- Task Manager, Clipboard history, or Screen snipping;
- F10, F11, or F12;
- a custom shortcut made from Ctrl, Alt, Shift, Win, and a selected key;
- a program, script, executable, or `.lnk` shortcut selected from disk.

Each touchpad edge can independently control:

- display brightness;
- system volume;
- vertical scrolling;
- zoom (`Ctrl` + plus/minus);
- Page Up/Page Down.

The **Device controls** section also provides explicit **Apply** buttons for:

- battery protection: Home (40-70%), Office (70-90%), Travel (95-100%), or Disabled;
- touchpad vibration: Low, Medium, or High;
- keyboard backlight: Off, Low, or High.

Opening Settings performs an on-demand firmware read after UAC approval. The battery
selector is updated to the thresholds actually returned by the embedded controller.
The touchpad vendor collection has no readable feature report, so the vibration selector
shows the last level successfully applied by this application; on a clean configuration
it explicitly reports that the current level is unavailable.

Battery settings are written to the embedded controller and normally remain active after
the application exits or Windows is reinstalled. The application never writes a battery
setting merely by opening Settings or starting the program. If the firmware denies a
normal-user WMI write, the application launches the same executable with the validated
`--apply-battery` command through standard UAC. That elevated process performs one WMI
call, verifies the firmware response code, and exits; the resident tray process remains
non-elevated. Firmware access is additionally restricted to the tested
`HONOR MRB-XXX / C233` model and the exact `HWMI_0` instance.

The vibration setting is sent as a nine-byte vendor HID output report to `TOPS0102 COL05`. It does
not require HONOR PC Manager or a background service.

When a keyboard backlight level is selected and saved, the application reapplies that
level on every launch because the firmware resets it after a reboot. The short helper
process may display a UAC prompt at startup; it exits immediately after the validated WMI
command. Selecting **Not managed at application startup** disables this behavior.

The key and edge mappings are applied after **Save**. Firmware and HID device controls are
applied only by their adjacent **Apply** buttons. **Save** also remembers the keyboard
backlight level used for startup restoration. Existing settings are preserved when
replacing the executable with a newer version.

## Brightness and the Windows system OSD

Touchpad brightness uses the documented monitor WMI interface
`WmiMonitorBrightnessMethods.WmiSetBrightness`. It is fast, works without an OEM utility,
and keeps the application entirely in user mode, but Windows does not display its built-in
brightness flyout for a direct WMI change.

On the tested laptop, the real brightness keys produce HONOR OEM WMI events `0x281`
(decrease) and `0x282` (increase). Replaying those numeric WMI notifications from a normal
application is not equivalent to a hardware key press. Windows' standardized brightness
buttons are HID Consumer Control usages `0x006F` and `0x0070`; ordinary Win32 input
injection only supports keyboard and mouse input streams.

The reliable way to make Windows receive a synthetic hardware brightness button and show
its system flyout is a signed kernel-mode virtual HID source driver. Microsoft VHF supports
such HID source drivers only in kernel mode. That driver, its installer, signing, and
elevated setup would be substantially heavier and less portable than this application, so
it is intentionally **not** included. There is no custom brightness overlay either.

References:

- [Microsoft: Display Brightness Control](https://learn.microsoft.com/windows-hardware/drivers/hid/display-brightness-control)
- [Microsoft: Virtual HID Framework](https://learn.microsoft.com/windows-hardware/drivers/hid/virtual-hid-framework--vhf-)
- [Microsoft: `SendInput`](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-sendinput)

## Diagnostics

The Settings window has an on-demand **Refresh** action. It performs no continuous sensor
polling and starts one elevated read-only helper only when requested. On the tested C233
BIOS the diagnostic commands report CPU and battery temperature, two fan RPM values,
the active battery thresholds, and keyboard backlight mode. Zero RPM is a valid result
when a fan is stopped.

The application intentionally does not provide direct fan control. The retained official
HONOR hardware SDK exposes fan-speed and temperature getters but no corresponding fan
setter, and guessing an embedded-controller write command would be unsafe. Firmware
performance modes may still alter the fan policy indirectly.

The official `C233HONORSP3` package contains a dedicated Performance Center component, so
the MagicBook Art 14 C233 does support an OEM performance mode even though this keyboard
has no marked Fn+P shortcut. That component installs a demand-start `Root\HNOs2Ec`
kernel driver and uses model-specific fan/power configuration. The lightweight remapper
does not install or reuse that driver. A lone, undocumented WMI "power unlock" write is
not treated as a complete or safe replacement for the OEM power and fan policy.

The tray status reports whether the OEM WMI listener and touchpad reader are connected.
The rotating log file records startup/shutdown, connection state, recognized WMI events,
and gesture direction changes. It does not log normal keystrokes or raw continuous pointer
input. When the log reaches 1 MiB, the previous copy is kept as
`HonorMagicBookRemapper.log.old`.

Expected hardware identifiers and events for this build:

```text
OEM WMI GUID: ABBC0F5C-8EA1-11D1-A000-C90629100000
Fn+F10:       0x28A
Fn+F11:       0x28B
Fn+F12:       0x28E
Brightness-:  0x281 (observed from the physical key only)
Brightness+:  0x282 (observed from the physical key only)

Touchpad:     TOPS0102 / VID 35CC / PID 0104 / COL05
Left up:      0E 03 01
Left down:    0E 03 02
Right up:     0E 04 01
Right down:   0E 04 02
Haptic level: 0E 02 00/01/02 (9-byte output report: low/medium/high)

Battery WMI:  OemWMIMethod / ACPI\PNP0C14\HWMI_0 / OemWMIfun
Home:         03 10 28 46 (first four bytes of a 64-byte input)
Office:       03 10 46 5A
Travel:       03 10 5F 64
Disabled:     03 10 00 64
Read limits:  03 11 00 00 -> response bytes 1/2 are start/end percentages

Keyboard read:       06 13 00 00
Keyboard set level:  06 14 02/03/04 (off/low/high)
Fan speed read:      02 08 00/01 (two fans; RPM in response bytes 1/2)
Temperature read:    02 02 00/0E (CPU/battery zones)
```

## Building locally

Requirements:

- Windows x64
- .NET Framework 4.x runtime/MSBuild (the project targets .NET Framework 4.0)

From a PowerShell prompt in the repository root:

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" `
  .\HonorMagicBookRemapper.csproj /t:Rebuild /p:Configuration=Release /p:Platform=AnyCPU
```

Output: `bin\Release\HonorMagicBookRemapper.exe`.

The project deliberately uses one C# source file and only Windows/.NET Framework inbox
assemblies. There are no NuGet packages or runtime files to deploy.
