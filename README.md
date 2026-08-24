# Quick Control Battery Gauge for Lenovo

Quick Control Battery Gauge is an independent, lightweight Windows widget for supported Lenovo IdeaPad, Yoga, and ThinkPad laptops. It detects the computer model and every hardware capability at runtime instead of assuming one firmware interface.

## Features

- Compact battery percentage bar placed directly on the Windows taskbar (not in the notification tray)
- Automatic 100%-200% DPI scaling so the complete gauge remains readable on high-resolution Yoga, IdeaPad, and ThinkPad displays
- White microphone and camera indicators appear to the left of the compact battery bar only while those privacy switches are ON
- The compact bar stays visible during normal desktop use and hides only while the foreground app is truly full-screen
- Green battery bar normally, orange below 20%, and red below 10%
- Click the battery bar to open the full control panel
- Animated highlight across the large battery fill while Windows reports active charging
- Flicker-free transition from the battery bar to the fully painted control panel
- Real firmware charging modes when a verified model adapter is available; unsupported models keep these buttons safely disabled:
  - Conservation — white Lenovo-style feather leaf on the taskbar, orange in the panel
  - Rapid — white lightning bolt on the taskbar, cyan in the panel
  - Normal — white plug
- System-wide microphone mute/unmute with green ON and red OFF states; verified dedicated microphone hotkeys stay synchronized and show a smooth white status overlay plus a custom confirmation tone
- OEM camera-privacy control with green ON and red OFF states; the panel, dedicated camera key, Windows Camera, and saved sign-in state stay synchronized, with a white status overlay, custom confirmation tone, and Plug-and-Play disable fallback on cameras without the privacy property
- One capability-detected F-key mode button that shows and switches between Special Keys and standard F1-F12 keys when a verified live adapter is available
- Yellow status rows for all actively connected Bluetooth devices; battery-capable devices show their percentage and mains/USB-powered devices without battery telemetry still appear as connected
- The control panel grows vertically for additional connected Bluetooth devices and uses scrolling only when it reaches the available screen height
- Immediate AC plug/unplug and Bluetooth connection-event refresh, low-power thirty-second idle fallback, and immediate startup at sign-in
- Standard-user background operation; administrator approval is reserved for setup and rare driver-denied hardware commands
- Privacy-safe compatibility report for adding new Lenovo models without collecting serial numbers, Bluetooth names, user names, or file paths
- No background network access, telemetry, advertising, or updater

## Requirements

- A Lenovo IdeaPad, Yoga, ThinkPad, ThinkBook, or Legion laptop
- 64-bit Windows 10 or Windows 11
- .NET Framework 4.8

The Windows-level battery gauge, microphone, camera, and Bluetooth features do not require Lenovo Vantage. Firmware charging and Fn-key controls require a verified adapter for the installed Lenovo driver. The project does not bundle Vantage DLLs and the installer does not install, remove, or modify Lenovo Vantage.

## Compatibility policy

| Lenovo family | Application and gauge | Microphone, camera, Bluetooth | Charging and live Fn mode |
| --- | --- | --- | --- |
| IdeaPad | Supported baseline | Supported through Windows interfaces | Enabled only for verified adapters |
| Yoga | Supported baseline | Supported through Windows interfaces | Enabled only for verified adapters |
| ThinkPad | Supported baseline | Supported through Windows interfaces | Documented interfaces are detected; writes require model verification |

Full firmware control is currently hardware-verified on the IdeaPad Flex 4-1580, machine type 80VE. Unknown models never receive the Flex firmware commands. Lenovo documents that ThinkPad BIOS capabilities vary by model, so compatibility is expanded from real, privacy-safe reports and hardware testing rather than broad assumptions. See Lenovo's [WMI interface guide](https://docs.lenovocdrt.com/ref/bios/wmi/wmi_guide/) and [ThinkPad keyboard settings](https://docs.lenovocdrt.com/ref/bios/settings/thinkpad/keyboardmouse/).

## Installation

1. Download `QuickControlBatteryGaugeForLenovo-Setup.exe` from GitHub Releases.
2. Open it and approve the Windows administrator prompt.
3. Select **Install**.

The installer adds an uninstall entry to Windows **Apps & features** and an Uninstall shortcut to the Start menu. It leaves the current charging mode unchanged when the widget is uninstalled.

Windows SmartScreen may display an "Unknown publisher" warning because community release builds are not code-signed.

## Code signing and privacy

The current v1.2.3 GitHub binary is unsigned. Future signed releases will use a publicly trusted signing service and will be built from this public repository through GitHub Actions.

- Committer, reviewer, and release approver: [onkar-cybersec](https://github.com/onkar-cybersec)
- Privacy policy: [PRIVACY.md](PRIVACY.md)
- The application does not transmit information to networked systems.

### Command-line options

```powershell
# Silent install
.\QuickControlBatteryGaugeForLenovo-Setup.exe --silent

# Silent uninstall
& 'C:\Program Files\Quick Control Battery Gauge for Lenovo\Uninstall.exe' --uninstall-silent
```

## Usage

- Left-click the green battery bar to open or hide the full controls.
- Right-click it to open the controls or exit the widget.
- Right-click it and select **Save compatibility report** when testing a new Lenovo model. Review the text file before sharing it in the public repository.
- Click anywhere outside the large panel to dismiss it. The small taskbar bar remains visible, and the panel intentionally has no close button.
- Microphone and camera changes from either the panel or Lenovo privacy keys keep an already-open panel visible so their confirmed ON/OFF state can be read.
- Bluetooth devices appear only while their Classic Bluetooth or Bluetooth LE connection is active. Paired but offline devices are hidden. Accessories such as speakers that do not expose battery telemetry still appear as **Connected** instead of being omitted.
- The charging-mode symbol is shown only while AC power is connected and a verified charging adapter is active; it disappears when the laptop is unplugged or the model is unsupported.
- The full control panel animates the battery fill only when Windows reports that the battery is actively charging; plugged-in-but-not-charging remains static.
- The camera ON/OFF choice is saved for the current Windows user and enforced when the widget starts at sign-in. On the verified EasyCamera, Quick Control Battery Gauge uses the same standard DirectShow camera-privacy property as Lenovo Utility and verifies its readback.
- On the verified Flex 4-1580 (machine type 80VE), Quick Control Battery Gauge listens directly for Lenovo ACPI privacy-key events. The printed microphone and camera keys therefore work as one-press toggles without Fn; standard F4 and F8 keystrokes are never registered or intercepted. The application does not trust the camera event's state payload because this firmware can report OFF on both presses.
- Privacy ON uses a short ascending two-tone sound and OFF uses a descending two-tone sound. These sounds are generated by Quick Control Battery Gauge and do not use Windows mail or notification sound assignments.
- The small **Designed & built by Onkar · GitHub** credit opens [Onkar's public GitHub profile](https://github.com/onkar-cybersec) only when clicked.
- On a verified live adapter, the F-key mode button is the software equivalent of **Fn+Esc**. Unsupported models show the button as unavailable instead of receiving an unverified command.

Lenovo describes Conservation mode as useful when the computer stays plugged in, Rapid Charge as charging faster than normal, and Normal as the balanced default. The exact battery threshold is enforced by laptop firmware and can vary by model.

## Build from source

Use 64-bit Windows PowerShell on a Windows 10 or Windows 11 machine with .NET Framework 4.8:

```powershell
.\Build-App.ps1
.\Build-Installer.ps1
.\Run-SecurityChecks.ps1
```

The finished single-file installer is written to `build\QuickControlBatteryGaugeForLenovo-Setup.exe`.

For a public GitHub release, follow [SIGNING.md](SIGNING.md) to sign the inner application before it is embedded and then sign the finished installer.

## Scope and safety

The cross-Lenovo baseline and the full legacy adapter are regression-tested on machine type 80VE. Other models receive only capabilities detected through Windows or a verified model adapter. Camera control uses the built-in camera driver's privacy property when supported and falls back to disabling the selected USB camera device through Windows; microphone control mutes the default capture endpoint. The widget runs at standard-user integrity and uses a short-lived, allow-listed elevated command only when a verified adapter explicitly requires it.

See [SECURITY.md](SECURITY.md) for supported releases, vulnerability reporting, and the security trust boundary.

Lenovo and Lenovo Vantage are trademarks of Lenovo. This independent project is not affiliated with or endorsed by Lenovo.

## License

MIT. See [LICENSE](LICENSE).
