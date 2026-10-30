# Live controls — 0.11.0

## Device lighting

Select the devices or zones to edit, then drag the colour wheel, choose a colour/preset, change brightness or select a supported effect. Changes apply automatically. Selecting or deselecting a target alone never paints it. For different colours, select one device, choose its colour, then select another and choose that colour. Previously edited targets keep their values. A preset uses its saved target selection.

Rapid changes keep only the newest pending value for each zone. Requests capture their targets before transmission, so changing selection during a write cannot redirect it. Controls stay usable during live writes; the final edit follows the current request. No timer runs when there is nothing to send. RGB settings are remembered after successful writes, with a short disk-save debounce. Quit drains committed changes before releasing devices.

Saved per-zone colours, brightness and effects restore independently when restoration is enabled. Older settings migrate from the previous single Last selection. This app still uses runtime lighting commands only: no VIA keymap/EEPROM save, firmware flashing or OpenRGB SaveMode command is introduced.

Hardware effects can apply to an entire physical controller. The existing requirement to select all affected zones when changing a controller-wide mode remains. Unsupported operations show an error rather than silently recolouring other zones. Hardware effect capabilities and the single combined VIA keyboard zone remain unchanged.

## Ambient lighting

Static colour and Screen sync take effect when selected. Sliders, colours and valid settings update automatically while being edited, with one coalesced request in flight. Old acknowledgements cannot replace a newer draft. Existing strip setup validation remains. Invalid/incomplete values stop pending updates until corrected.

Changing settings while explicitly paused keeps the strip paused; Start resumes it. Pause, Turn off and Refresh supersede unsent edits. A connection error stops live updates and explains how to reconnect. The existing AmbientLite companion remains the only screen-capture pipeline.

## Mouse

Polling buttons save automatically. DPI and sleep fields save on Enter or when focus leaves the field. Text entry does not issue a sequence of partial DPI writes. Polling changes do not silently commit unfinished numeric fields. Linked X/Y DPI remains available; invalid ranges are explained before a write.

Only settings that changed are written. Each request checks the current device state first and reads back the result; conflicts or failed readback require Refresh rather than blind retries. Queued edits merge while preserving newer text during readback. Battery, charging status, DPI stages and low-battery threshold retain their existing read-only behavior. Normal mouse input is not intercepted.

## Navigation and monitoring

The hamburger expands/collapses the sidebar and remembers that choice. New/legacy installations retain the responsive default until a choice is made. System specs has a GPU board icon. CPU/GPU component power appears as a small `· 66 W` style value in each header, with a descriptive tooltip; the strip below focuses on PSU power and coolant temperature. No additional metric polling is needed.

In 0.11.2 the device-lighting page retains the earlier side-by-side device list and colour/preset controls even with the sidebar expanded. Each column scrolls independently on small windows; live editing behavior is unchanged.
