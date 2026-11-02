# EmberRGB interface system

The interface uses one native WPF control family across the main window, detail views, saved-preset dialog and tray panel. Templates live in MainWindow.xaml and are shared through window resources. No web runtime or animation loop is involved.

- Base: #17191C; surface: #202328; fields: #25282E.
- Primary text: #F1EDE8; secondary text: #B2B0B0; accent: #F39485.
- Cards use 14-pixel corners; fields and choice controls use 7-pixel corners; buttons use 8-pixel corners. Selection is indicated with a coral tint/border, while the sidebar uses a filled selection rather than outlined pills.
- Segoe UI is used throughout controls and page headings. Page headings are 20 pixels, section headings 16–17, body/control text 12, supporting text 10–11. The small lettermark is the only serif element.
- Spacing follows 8/12/16/20-pixel steps. Dense monitoring uses its established smaller padding to keep four app rows visible at 960 x 640. Larger views retain roomier spacing.
- Apply controls stay anchored below page scrolling. Lighting content uses its natural height rather than fixed 480/500-pixel blocks; its smaller colour wheel leaves room for saved presets at the current compact size.
- Inputs, radio choices, buttons, dropdowns and expanders share foreground, disabled, focus and selection treatments. Scrollbars support both orientations. Standard WPF control parts, keyboard behaviour and input hosting are retained.

The common-control checks cover single-line field height, expander toggling, vertical/horizontal scroll commands and ComboBox selection/popup parts. Production renders cover Monitoring, Lighting, Ambient, Mouse, Preferences, specs, details and tray controls. A physical Windows sign-in, mixed-DPI transitions and accessibility at elevated text scaling remain separate validation tasks. Visual refinement does not imply all remaining hardware/recovery limitations are resolved.

Gauges use native, unscaled text inside a bounded inner area. CPU/GPU values stay at 24 DIP and memory values at 22 DIP as the window resizes; compact memory rings are 88 DIP. CPU/GPU gauge tops align even when only the GPU has a VRAM caption. Summary cards share bottom-aligned leader rows, the four auxiliary readings use equal columns, and the Top apps title is the list disclosure control.

Processor cards keep the device name beside the title and use 100/112-pixel gauges. CPU and GPU expose four aligned sensor rows on the verified hardware. Network uses a pair of label/value rows with the common footer; its setup action lives in Preferences. Wheel input over the app table scrolls the page, while Shift+wheel scrolls horizontally.


## 0.11.0 live interaction

The hamburger sits above the navigation destinations and toggles between the icon rail and named sidebar. A saved manual choice wins over the default responsive breakpoint. System specs uses a lightweight GPU board line icon. CPU/GPU headers retain the hardware names and show muted, unit-labelled component watts separated by a middle dot; unavailable watts collapse. The lower auxiliary row contains PSU output/input and coolant temperature only.

Lighting has no Apply step. Device selection defines the targets of subsequent edits; selection itself never changes hardware. Existing status/off controls remain. Ambient controls apply live while preserving explicit pause state. Mouse polling commits on selection; numeric fields commit on Enter or focus leave. Validation and errors stay visible beside their controls; background reads do not turn into writes.


## 0.13.2 responsive layout and text

The desktop executable declares Per-Monitor V2 DPI awareness and targets .NET Framework 4.8 explicitly. WPF Display text metrics, ClearType on the opaque main window, layout rounding and pixel snapping avoid fractional font scaling. No Windows display or ClearType settings are changed. Monitoring secondary labels use at least 11 DIP. Text does not shrink with window size: spacing compresses and cards reflow, with vertical scrolling at the minimum size. Sensor labels and numeric readings occupy separate columns. Ethernet, Wi-Fi and mixed-link states have small matching vector icons.

Regression coverage sweeps 22 combinations of size and sidebar state from 720 by 480 to 2560 by 1440, including both sides of the responsive breakpoints. It checks 100-percent meter labels, stable font sizes, aligned CPU/GPU meters, non-overlapping sensor values and a complete Top apps card at 960 by 640. Physical mixed-DPI monitor transitions still need separate acceptance testing.
