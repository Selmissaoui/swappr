# Swappr

A tiny Windows tray tool to swap two windows between screens in one move.

- **Drag to swap:** drag any window by its title bar. A round ⇄ badge appears over every other visible window. Drop on one and the two windows trade places: size, screen and maximized state.
- **Edge lip:** a small pill on the left edge of the main screen. Drag it up or down to park it. Click it to open a map of all your screens with the windows on them:
  - drag a window onto another one to swap them
  - drag a window onto another screen to move it there (maximized)
  - click a window to bring it to the front
- **Swap back:** `Ctrl+Alt+S`, or double-click the tray icon.
- **Customize:** right-click the lip, use the sliders button on the panel, or pick Customize… in the tray menu:
  - theme: Glass, Frost, Midnight, Obsidian, Aurora
  - accent color: seven choices
  - lip style: Island, Pill, Tab, Dot, Line
  - lip size and screen side (left or right)
  - start with Windows

The panel and badges are frosted glass: a blurred copy of what is behind them, tinted by the theme.

The lip hides itself while a full-screen app (a game or video) covers the main screen.

## Build

No installs needed. Run `build.bat`. It uses the C# compiler that ships with Windows (.NET Framework 4) and writes `Swappr.exe`.

`Swappr.exe --selftest` opens throwaway windows on the non-main screens, swaps them, and writes `selftest.log` plus `preview-*.png` renders of the panel, the Customize view and every lip style.

## Limits

- Windows does not let it move apps that run as administrator.
- Windows only, multi-monitor with mixed scaling supported.

## License

MIT
