# Gopher plus

Control the Windows mouse and keyboard from a game controller. Any two buttons turn it on and off.

![Gopher plus window](screenshot.png)

## Download

1. Open **Releases** on the right side of this page and download the `.exe` file.
2. Double-click it. It installs itself for your user only and does not ask for administrator rights.
3. Press **Turn on**.

Windows may show "Windows protected your PC", because the file has no paid digital signature. Choose **More info**, then **Run anyway**, only if you downloaded it from this page.

Guides: [English](User-Guide.pdf) · [العربية](دليل-الاستعمال.pdf)

## What it does

- The left stick moves the mouse, the right stick scrolls, and every button can get its own job or keyboard key.
- Back buttons (L4, R4, L5, R5) are read under their own names, even when the controller is set to copy other buttons.
- An on-screen keyboard opens when you click a text box.
- Three mouse speeds, vibration, start with Windows.
- English and Arabic.

## Controllers

- **Tested on a real controller:** GameSir G7 Pro 8K, wireless, in Xbox mode (green light).
- **Should work, not tested on real ones:** Xbox controllers, other G7 Pro 8K editions, GameSir Cyclone 2 and Tarantula Pro 8K, and the controllers SDL3 supports (DualSense, 8BitDo and others).

## Good to know

- Needs 64-bit Windows 10 or 11.
- Windows does not let it control programs that run as administrator, such as Task Manager.
- Mouse slow on the desktop? Xbox Game Bar has its own controller cursor. Press `Win + G`, open **Settings**, then **Inputs**, and turn off **Gamepad Cursor**.
- Turn it off before you play a game.
- While it is on, it uses a keyboard hook to hold back the controller key codes Windows sends to the Start menu. It does not record keys, and it does not use the internet.
- To remove it, press **Uninstall** in its window.

## Build

You need Git Bash and .NET Framework 4.8, which is part of Windows. No Visual Studio.

```bash
cd source
bash build.sh
```

This writes `Gopher plus.exe` next to the `source` folder, and the tests to a temporary folder.

## License and credits

[GPL-3.0](LICENSE). Gopher plus is a modified version of [Gopher360](https://github.com/Tylemagne/Gopher360) by Tylemagne, rewritten in C# in December 2026. It is not made or supported by the original developer.

- [SDL3](https://www.libsdl.org) reads most controllers ([license](source/SDL3-LICENSE.txt)).
- The GameSir report format comes from the documentation of [deadband](https://github.com/broroeror/deadband) (MIT).
