<div align="center">

# Swappr

**Swap two windows between your screens in one move.**

A tiny tray tool for multi-monitor setups, for Windows and macOS. Pull the browser from your side screen onto the big one, read, and put it back, without dragging windows around by hand.

![Swappr: the edge lip and the glass screen map](docs/hero.png)

</div>

## Why

You have a big main screen and a side screen split between two apps. Every now and then you want one of those side apps big for a minute, then back where it was. Dragging, snapping and resizing by hand every time gets old fast. Swappr does it in one drop: the two windows trade places, sizes, screens and maximized state.

## Four ways to swap

### 1. Drop on a badge

Drag any window by its title bar. A round ⇄ badge appears in the middle of every other visible window. Drop on one and the two windows trade places.

Don't want badges over your apps? Set **Swap badge** in Customize to Small, Medium or Large, or turn it Off and swap only from the screen map.

![Dragging a window onto the swap badge](docs/badge.png)

### 2. The edge lip and the screen map

A small handle sits on the edge of your main screen, a bit like a phone's dynamic island. Drag it up or down to park it wherever you like. Click it and a glass map of all your screens opens, with every open window on it:

- drag a window onto another window to **swap** them
- drag a window onto another screen to **move** it there, maximized
- click a window to **bring it to the front**

![Dragging Chat onto the browser in the map](docs/map-drag.png)

### 3. One shortcut for your last two windows

`Ctrl+Alt+X` (`⌃⌥X` on a Mac) swaps the window you're in with the one you used just before it. Reading in the small window on your side screen? Press it and that window takes the big spot while the big one moves over. Press it again to put them back. No dragging, no aiming.

### 4. Swap back

Changed your mind? `Ctrl+Alt+S` (`⌃⌥S` on a Mac), the ↺ button on the map, or a double-click on the tray icon puts the last pair back. On Windows there is also a small button just above the lip that does the same.

Both shortcuts can be changed in Customize: click one and press the keys you want. Esc cancels, Backspace (Delete on a Mac) turns it off. If another app already uses a combination, Swappr marks it "in use".

## Make it yours

Right-click the lip, use the sliders button on the map, or pick **Customize…** in the tray menu. Theme, accent, lip, badge size and shortcuts all live here. Changes apply and save straight away.

![The Customize view in the Glass and Frost themes](docs/customize.png)

### Themes

Five looks, each with any of seven accent colors (Coral, Azure, Violet, Mint, Amber, Rose, Pearl). The panel is real frosted glass: a blurred, tinted copy of whatever is behind it.

![All five themes](docs/themes.png)

| Theme | Feel |
|---|---|
| **Glass** | Dark frosted glass, the default |
| **Frost** | Light frosted glass |
| **Midnight** | Deep blue glass |
| **Obsidian** | Near-solid black, minimal |
| **Aurora** | Dark glass with a glow of your accent color |

### Lip styles

Five handles, in three sizes, on the left or right edge of your main screen. Each one grows a little when you hover over it and lights up while the map is open.

![The five lip styles: idle, hover and open](docs/lips.png)

| Style | Looks like |
|---|---|
| **Island** | A small black capsule with a colored light, the default |
| **Pill** | A slim glass bar hugging the edge |
| **Tab** | A glass tab with an arrow |
| **Dot** | A small glowing dot |
| **Line** | A thin line of your accent color |

The lip hides itself while a full-screen game or video covers the main screen.

## Install

### Windows

No installer and nothing to download besides this repo. Swappr builds with the C# compiler that ships with every Windows 10 and 11 machine.

1. Clone or download this repository.
2. Double-click `build.bat`. It writes `Swappr.exe` next to it.
3. Double-click `Swappr.exe`. It runs in the tray.
4. Optional: turn on **Start with Windows** in Customize.

### macOS

A native Swift app for macOS 13 or later, Apple silicon and Intel. It lives in the menu bar.

![Swappr on macOS](docs/mac/hero.png)

1. Install Xcode or just its command line tools: `xcode-select --install`.
2. Clone this repository and run `macos/build.sh`. It writes `macos/build/Swappr.app`.
3. Move `Swappr.app` to Applications and open it.
4. macOS asks for **Accessibility** access: Swappr needs it to see and move other apps' windows. Allow it in System Settings → Privacy & Security → Accessibility.

Everything works as on Windows: the lip, the glass map (using the system's own blur), the drag badges, themes and lip styles. "Maximized" on a Mac means filling the screen without going full screen. Rebuilding the app means granting Accessibility again, since macOS ties the permission to the exact build.

## Good to know

- **Local only.** Swappr makes no network connections. On Windows its settings (`swappr.ini`) and a small log of swaps (`swappr.log`) sit next to the exe; on a Mac the settings live in the app's own preferences.
- **Mixed scaling works.** Screens with different DPI settings and portrait screens are handled.
- **Apps running as administrator** can't be moved on Windows: it blocks that for normal programs.
- **Full-screen apps** on a Mac live in their own Space, so the lip and map stay out of them.

## For developers

**Windows:** everything is in one file, `Swappr.cs` (C# 5, .NET Framework 4, WinForms plus Win32 calls).

- `Swappr.exe --selftest` opens throwaway windows on your non-main screens, swaps them in every combination (normal, maximized, across screens with different scaling), checks the results, and writes `selftest.log` plus preview renders.
- `Swappr.exe --screenshots` renders the images in `docs/` from a made-up desktop, so no real windows end up in them.

**macOS:** Swift and AppKit in `macos/Sources`, built with plain `swiftc`, no Xcode project. Windows are moved through the Accessibility API.

- `Swappr.app/Contents/MacOS/Swappr --selftest [dir]` checks drawing, layout, hit-testing and settings. With Accessibility access it also opens two real windows, swaps, swaps back and moves them, drags one onto the other's badge with simulated mouse events, swaps the last two focused windows, and records a real ⌃⌥K key press as a new shortcut. It writes `selftest.log`.
- `... --screenshots [dir]` renders the images in `docs/mac/`.
- GitHub Actions builds, tests and renders on every push that touches `macos/`, and keeps `Swappr.zip` as a build artifact.

## License

MIT
