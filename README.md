# Condor UDP Splitter

Send Condor telemetry to several applications on the same Windows PC. The splitter gives each application its own UDP feed. If CoMoMap closes during a flight, XCSoar and the other receivers can keep running.

**[Download the Windows ZIP](https://github.com/JBlyth/Condor-UDP-Splitter/releases/latest)** · [Report a problem](https://github.com/JBlyth/Condor-UDP-Splitter/issues) · [Build from source](BUILD.txt) · [MIT licence](LICENSE)

Runs on Windows with .NET Framework 4.8. No installer, administrator rights, advertising or usage tracking. Telemetry stays on your PC. Only a manual update check or a link you open uses the Internet.

```text
Condor UDP.ini
      │ 55276
      ▼
Condor UDP Splitter
      ├── 55280 ──► XCSoar
      ├── 55279 ──► CoMoMap
      ├── 55277 ──► CoTASA
      └── 55278 ──► FFB-Bridge (off by default)
```

Each output has its own port and update interval. Existing installations keep their saved routes.

## First step — configure Condor to share UDP data

**Change `Port=55278` to `Port=55276` under `[Connection]` in `C:\CondorX\Settings\UDP.ini`.** This sends Condor's telemetry to the splitter's **Incoming UDP port**. Leave the FFB-Bridge output on 55278.

Close Condor and back up `UDP.ini`. Use your actual Condor installation folder in place of `C:\CondorX` (for example, `C:\Condor3`). For the recommended setup, check that these entries match the example **after editing**. Keep any unrelated entries.

```ini
[General]
Enabled=1

[Connection]
Host=127.0.0.1
Port=55276

[Misc]
SendIntervalMs=50
ExtendedData=1
ExtendedData1=1
LogToFile=0
```

Save the file before restarting Condor. If you already use a different working setup, keep your existing port assignments.


The executable is unsigned.

## Set up your first flight

1. Download the **Windows ZIP** under **Assets**. Extract everything into a writable folder. Keep `CondorSplitter.exe.config` beside `CondorSplitter.exe`.
2. Run `CondorSplitter.exe` and check that **Incoming UDP port** matches the port you saved in `UDP.ini` above.
3. Choose **Stop / Edit** to untick applications you don't use. Match each receiver to its port below. Turn off forwarding in those applications to avoid duplicate packets or loops. Choose **Save / Start**.
4. Start a flight. Check that **Packets** increases on the source row, then check live data in each receiver. Output counters count sends. UDP provides no delivery confirmation.

### Default ports for a new installation

| Application | UDP port | Purpose |
| --- | ---: | --- |
| Condor | 55276 | Sends to the splitter |
| XCSoar | 55280 | Receives Condor UDP telemetry |
| CoMoMap | 55279 | Receives telemetry including MacCready when available |
| CoTASA | 55277 | Receives directly from the splitter |
| FFB-Bridge | 55278 | Off by default. Verify your setup before enabling |

### Important — turn off existing UDP forwarding

When Condor sends directly to the splitter, each application receives its own feed. Leaving an old forwarding chain active can cause duplicate packets or a loop.

1. Close CoTASA and CoMoMap. Back up `CoTASA.ini` and `CoMoMap.ini`.
2. In each file, put `#` at the start of any active `Forward Port` and `Forward Address` lines. Your values may differ. Leave the listening port enabled. If there are no active forwarding lines, skip this step.

   Before
   ```ini
   Forward Port=55279
   Forward Address=127.0.0.1
   ```

   After
   ```ini
   # Forward Port=55279
   # Forward Address=127.0.0.1
   ```

3. Save the files and restart the applications. If you use FFB-Bridge, switch off its optional UDP forwarding too. Check live data in each receiver.

**Older setup:** If CoTASA still feeds the splitter, keep that forwarding active and leave the splitter's CoTASA output unticked until you switch Condor to send directly to the splitter.

![Compact running view showing three active outputs and FFB-Bridge unticked](docs/splitter.png)

A **tick** means the splitter forwards to that output. An **empty box** means the output is off. While forwarding, the names, ports, intervals and output ticks are locked. Select **Stop / Edit** to change them. The two startup options below the list remain available at any time.

Hover over **Interval (ms)**, **Actual Hz** or **Packets** for a short explanation.

All ports are editable. Use a different port for the input and each enabled output. All telemetry stays on `127.0.0.1`. The splitter copies each datagram unchanged. It does not convert telemetry into NMEA.

### If XCSoar doesn't list 55280

In the tested setup, XCSoar accepted a port entered in its profile even though the device menu omitted it. Close XCSoar and back up the active `Condor.prf`. Find the port belonging to the **Condor UDP telemetry** device. Change only that value from `55278` to `55280`, save and restart XCSoar. Check reception in flight. If you cannot identify the correct entry, leave the file alone.

You can also keep XCSoar on 55278. Set its splitter output to 55278 and leave FFB-Bridge disabled. If necessary, restore your profile backup with XCSoar closed.

### If CoTASA warns about the port

Condor sends to 55276 while CoTASA listens on 55277. In the tested setup, CoTASA continued to receive telemetry after the warning was dismissed. Check the live readings in your version.

## Everyday use

- **Stop / Edit** pauses forwarding. Rename the source or destinations, change ports, or use **Remove** and **+ Add output**. Removed rows stay available under **+ Add output**. Restored rows keep their port and interval and start unchecked. **Save / Start** resumes forwarding.
- **Original** sends every packet. A custom interval can reduce the rate for one receiver. For example, with a 20 ms input (50 Hz), a 50 ms output averages about 20 Hz. The splitter never invents extra packets. **Actual Hz** shows measured rates.
- **Minimise** keeps the taskbar button. Right-click the tray icon for **Minimise to tray**. Double-click the icon to restore the window. Closing the window exits the splitter.
- **Start minimised to the system tray** saves your preference. For a single launch from a batch file, use the example below with your own path.
- **Exit when Condor 3 closes** is optional. The splitter waits until it sees `Condor.exe` or `Condor3.exe` before watching for exit. Leave it off for manual control.

```bat
start "" "C:\Tools\CondorSplitter\CondorSplitter.exe" /minimized
```

![Editing view with output tick boxes, editable ports and Remove buttons](docs/editing.png)

## Updating an existing installation

Select **Check for updates** beside the startup options in the main window or right-click the tray icon and choose the same command. This requests release information from GitHub only when selected. If a newer version exists, you can open the release page. You control the download and installation.

Exit the old splitter, back up its folder and extract the new Windows ZIP into that folder. Keep `Routes.xml`, `Startup.txt` and any older `Ports.txt`. Saved settings take priority over the defaults above. If CoTASA still forwards to the splitter, keep the CoTASA output disabled to prevent a loop.

## Support and feedback

Select **Help and support** in the main window or tray menu to open this page. For offline help see [Readme.txt](Readme.txt) in the Windows ZIP.

Please [open a GitHub issue](https://github.com/JBlyth/Condor-UDP-Splitter/issues) with your splitter version, source and output ports, and what happened. For private correspondence or if you don't have a GitHub account, email [cupxtools@gmail.com](mailto:cupxtools@gmail.com).

