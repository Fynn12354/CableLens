<p align="center"><img src="assets/logo.png" width="128" alt="CableLens logo"></p>
<h1 align="center">CableLens</h1>
<p align="center">A small Windows 11 tool that shows what is going on at your USB-C and USB-A ports.</p>

## Features
- USB-C ports: direction, partner, negotiated volts, amps and watts (as far as the controller reports them)
- USB-A ports: device name, USB version, speed, requested power
- Live history window, copyable diagnostics, device / battery / controller info
- Light and dark mode, English and German

## Limits
- Cable e-marker data (240 W, USB4, certification ID) is only shown if the PC's USB-C controller exposes it. Many do not.
- Charge-only connections cannot always be matched to a physical port.
- With several devices the controller may report power for one connection only; replug to refresh.

## Run
Download `CableLens.exe` from **Releases** and start it. It asks for admin rights and, once, to enable the Windows UCSI test interface. While enabled, other programs can use that interface too; disable it in the menu when you are done.

## Build
`powershell -ExecutionPolicy Bypass -File build.ps1` (uses the C# compiler that ships with Windows).

`Trust-CableLens.ps1` (run as admin) signs the exe with a certificate that is valid on your PC only.

## Deutsch
CableLens zeigt, was an den USB-C- und USB-A-Anschlüssen passiert. Deutsch wählst du im Menü unter *Language*. Chip-Daten des Kabels erscheinen nur, wenn der PC sie herausgibt.
