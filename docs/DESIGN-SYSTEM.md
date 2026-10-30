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

Gauges keep labels inside a bounded inner Viewbox; compact rings are 84 pixels with 20-pixel text. Summary cards share bottom-aligned leader rows, the four auxiliary readings use equal columns, and the Top apps title is the list disclosure control.

Processor cards keep the device name beside the title and use 100/112-pixel gauges. CPU and GPU expose four aligned sensor rows on the verified hardware. Network uses a pair of label/value rows with the common footer; its setup action lives in Preferences. Wheel input over the app table scrolls the page, while Shift+wheel scrolls horizontally.
