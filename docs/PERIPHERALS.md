# Mouse and power supply support

## Mouse

Windows pointer speed remains available for generic mice. When Windows reports a Bluetooth mouse battery it can also appear in the title bar. The Viper V3 Pro receiver keeps its dedicated settings adapter.

For Logitech USB devices, EmberRGB reads eligible 20-byte HID++ long-report collections on usage page FF00 or FF43. It checks Windows physical USB identity or device container, the HID++ version response, and the reported device type. The Mouse page can show more than one mouse or trackball, including devices in receiver slots 1–6. Ambiguous interfaces and short-only receivers remain unsupported. The title bar shows a generic mouse battery when there is a single identifiable battery reading.

The Mouse page reads the name (0005), numerical battery and charge state (1004 or 1000), DPI (2201 or 2202) and report rate (8060 or 8061) when supported. Extended readings include separate X and Y DPI where the mouse reports that capability and polling rates up to 8,000 Hz. See the [Solaar HID++ feature definitions](https://github.com/pwr-Solaar/Solaar/blob/master/lib/logitech_receiver/settings_templates.py) for protocol references. The visible title bar skips DPI and report interval on its existing two-minute refresh. No pairing, profile, DPI or polling changes are sent to Logitech devices. Protocol fixtures cover these responses. Physical Logitech validation remains open.

Protocol reference: [Exo HID++ definitions at f088363](https://github.com/hexawyz/Exo/tree/f0883634b15fbdd529728dd9fe2f4d877976c61b/src/DeviceTools/DeviceTools.Logitech.HidPlusPlus).

## Corsair digital PSUs

Connect the PSU's USB cable. One matching Corsair device (1B1C) with a vendor FF00:01 interface, 65-byte input and output and no feature report is required. Exclusive access is preferred. If Windows denies exclusive access, close other PSU monitors before opting into shared USB in Sensor settings. The shared mutex only coordinates participating clients.

| USB product IDs | Series | Evidence |
| --- | --- | --- |
| 1C09–1C0D | RM550i through RM1000i | RM1000i tested on USB |
| 1C03–1C08, 1C1E, 1C1F | HX550i through HX1500i variants | Protocol and ID coverage |
| 1C23, 1C27 | HX1200i ATX 3.1 | ID coverage |

The DC output command EE runs on the dashboard. The first successful discovery per device, Power details and pinned extra sensors also request VRM temperature (8D), case temperature (8E), fan RPM (90), AC voltage (88) and optional AC current (89). All requests share one 250 ms budget and one initialization. A failed optional reply ends that sequence. Unavailable readings are omitted. No rail selection, fan or protection settings are sent. Voltage times current is not used as wall power.

The RM1000i returned DC output, both temperatures, fan RPM and AC voltage on the reference desktop. AC current was unavailable. The dashboard showed 154 W DC in a separate sample. These are spot checks, not accuracy or efficiency benchmarks.

Protocol references: [LibreHardwareMonitor 0.9.6 Corsair group and USB protocol](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6/LibreHardwareMonitorLib/Hardware/Psu/Corsair) and [liquidctl at 292dc56](https://github.com/liquidctl/liquidctl/blob/292dc561361cfbc0cdee155c26662131fe160989/liquidctl/driver/corsair_hid_psu.py). EmberRGB uses its own constrained HID transport. No Exo or liquidctl runtime, extra service or driver is installed.
