# Lantern identity

Lantern uses four irregular frame strokes and a floating ember. The SVG paths are editable source artwork; no raster tracing or external font is required for the symbol.

- `assets/Lantern.svg`: master symbol, charcoal frame and clay ember, for light backgrounds.
- `assets/Lantern-small.svg`: optical variant with wider gaps for 16–24 pixel use.
- `assets/brand/Lantern-coral.svg`: coral symbol for the app's charcoal surfaces.
- `assets/brand/Lantern-light.svg`: warm-white frame with coral ember.
- `assets/brand/Lantern-monochrome.svg` and `Lantern-white.svg`: single-colour versions.
- `assets/brand/Lantern-lockup.svg`: serif wordmark with symbol. Text uses the system Georgia font with a serif fallback and remains editable; it is not converted to outlines and no font file is distributed.
- `assets/EmberRGB.ico`: Windows executable/shortcut icon, on a charcoal tile.
- `assets/EmberRGB.Tray.ico`: transparent coral tray symbol.
- `assets/brand/lantern-{app,tray}-{size}.png`: exports at 16, 20, 24, 32, 48, 64, 128 and 256 pixels. `lantern-coral-512.png` is a transparent large symbol.

Run `Make-Icon.ps1` to regenerate all exports. The build embeds the dedicated tray icon and compact vector mark. UI images share one frozen DrawingImage; no image download, animation, timer or external graphics runtime is required. The symbol is used in the header and quick-access menu. Georgia is reserved for the brand name; controls retain Segoe UI.

Keep the frame and floating ember together, retain the optical spacing, and use a single-colour mark where colour contrast is uncertain. Small app icons use a simplified light mark on charcoal; the tray variant omits the tile.
