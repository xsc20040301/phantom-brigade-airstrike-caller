# Airstrike & Fire Support Designators

![Preview](workshop_preview.png)

[简体中文](README.zh-CN.md) · [Download](https://github.com/xsc20040301/phantom-brigade-airstrike-caller/releases/latest) · [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3765832330)

## Overview

Adds six back-slot fire-support designators to Phantom Brigade:

- 12-round cannon strafe
- 12-missile line strike
- 6-missile wide strike
- 8-missile high-altitude strike
- 10-round wide off-map barrage
- 10-round tight off-map barrage

Select the strike center first, then select a second point for the approach direction.

The designators are player-only equipment. They can appear as rare back-slot rewards or be manufactured after unlocking them.

Compatible with Phantom Brigade 2.2.2.

## Installation

Download the latest release and extract `airstrike-caller` to `%LOCALAPPDATA%\PhantomBrigade\Mods`.

## Building

Requires a .NET SDK and the managed assemblies from an installed copy of Phantom Brigade:

```powershell
powershell -ExecutionPolicy Bypass -File .\source\build.ps1 -ManagedPath "<game>\PhantomBrigade_Data\Managed"
```

Output: `build/AirstrikeCaller.dll`

## License

[MIT](LICENSE)
