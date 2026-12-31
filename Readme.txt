Condor UDP Splitter 1.5.3  |  Windows, local PC only

FIRST STEP - Configure Condor to share UDP data
----------------------------------------------
In C:\CondorX\Settings\UDP.ini, under [Connection], change

    Port=55278  to  Port=55276

This sends Condor's telemetry to the splitter's Incoming UDP port.
Leave the FFB-Bridge output on 55278. Use your actual installation
folder in place of C:\CondorX (for example, C:\Condor3).

Close Condor and back up UDP.ini. For the recommended setup, check
that these entries match the example AFTER editing. Keep any unrelated
entries.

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

Save the file before restarting Condor. If you already use a different
working setup, keep your existing port assignments.

Installation
------------
Close the previous version. Extract the whole ZIP into a writable folder.
Keep CondorSplitter.exe.config beside CondorSplitter.exe for sharp text
at your Windows display scale. Run CondorSplitter.exe as before.
The ZIP contains no settings files. Extract into your existing folder.
No installer or administrator rights are needed. Uses the Windows .NET
Framework 4.8 runtime. The executable is unsigned.

Reading the compact window
--------------------------
A tick beside an application means forwarding is enabled for that row.
An empty box and a dash under Actual Hz mean the output is off.
While running, the splitter shows port numbers and intervals as plain
text and locks the output ticks. The two startup options stay editable.
Choose Stop / Edit to pause forwarding and unlock the output controls.
Choose Save / Start to save the changes and resume forwarding.
Hover over the Outputs, Interval (ms), Actual Hz and Packets headings
for explanations. Extra rows scroll after the first six.

Window and taskbar
------------------
Clicking the active taskbar button or the minimise button leaves the
splitter on the taskbar. Click the taskbar button again to restore it.
To hide the window intentionally, right-click the tray icon and choose
Minimise to tray. The /minimized option still starts directly in the tray.

After a display change, the splitter rebuilds its visible window while
keeping the relay running. An inaccessible window moves into a current
working area. If the old monitor has disappeared, the primary monitor
is the fallback. Valid positions are kept. A small screen can show
scrollbars. Hidden and minimised windows stay that way until restored.
If necessary, double-click the tray icon, choose Open from its menu,
or launch the splitter again. These actions rebuild the window
even if Windows reports it is already visible. Unsaved edits are kept.
Minimising or changing displays does not stop UDP forwarding.

Output intervals and measured rates
-----------------------------------
Keep a backup of Ports.txt if you may return to an earlier version.
Version 1.4.x settings, including intervals, are preserved.
Earlier versions default to Original on all six outputs. Click Stop / Edit
to pause forwarding. Choose a preset from each Interval (ms) list or type
a positive whole number of milliseconds. Click Save / Start to resume.
Intervals are saved even for unchecked rows.

Original sends every incoming packet. A number targets an average of
1000 divided by the interval in ms, limited by the incoming rate.
Packets are forwarded only when a new packet arrives. No old sample is
repeated. For example, 20 ms input and 50 ms output yield about 20 Hz,
usually alternating 40 and 60 ms gaps. Windows scheduling can vary.

The Source row measures your incoming stream. The first interval
is an estimate from measured Hz. Change SendIntervalMs in Condor's UDP.ini
to change the source rate. The splitter never changes that file.
Actual Hz uses received packets for Condor and successful sends for each
output over roughly two seconds. Short windows fluctuate, particularly
with slow outputs. Sent packets do not prove the application received them.

With a 50 ms Condor source, keep Original for existing applications.
If you later switch Condor to 20 ms, set XCSoar, CoTASA and CoMoMap to
50 ms to retain about 20 Hz each. Leave FFB-Bridge disabled until you
verify its listening port. Choose Original for it when using 50 Hz.

Launch alongside Condor
-----------------------
Add CondorSplitter.exe to your existing launcher. Open it normally once
to choose your settings. Both options are off by default and save as
soon as you tick or untick them in a writable folder (Startup.txt).

* Start minimised to the system tray runs without the main window.
  For just one launch, supply /minimized as a command-line argument.
  Example for a shortcut target (replace the path with your own)
  "C:\Tools\CondorSplitter\CondorSplitter.exe" /minimized
* Exit when Condor 3 closes waits for Condor.exe or Condor3.exe in the
  same Windows session. With this option off (the default), there is no
  Condor search or exit subscription. With it on, the splitter checks at
  startup and every two seconds until it finds a match. It then waits for
  a Windows process exit event. A process that opens and closes between
  searches can be missed. Launch order does not matter. After seeing the
  simulator it exits about a second after all matching processes end,
  including on a crash. A telemetry pause or stopping the relay does
  not count as an exit. Renamed executables will not be detected.
  This uses process names, so another Condor version with the same
  name also counts. The splitter does not start or stop the simulator.

Double-click the branching icon or start a second copy to restore the
window. Right-click for relay controls, updates, help or Exit. Hover for incoming
packets per second (Hz) and the total received since the last Start.
Both minimised and hidden windows suspend display updates. The tray tooltip refreshes
about once per second when data changes. On opening the window its current
counts and measured rates appear without restarting the splitter.
Green means receiving, amber means waiting, grey means stopped and red
means error. Check the window for details. A failed input bind opens
the window even on a minimised launch. Use Stop / Edit, then Save / Start to
save changes. Minimise keeps the splitter running. The X exits.
No changes to Windows startup, firewall, registry or Condor files.

Using an existing setup
-----------------------
Close the old splitter before extracting the ZIP into the same folder.
Keep Routes.xml and Startup.txt beside the program. If you move to a
new folder, copy these files before launching. Saved routes override the
new defaults, including removed rows and the FFB-Bridge checkbox.
If you still use CoTASA upstream, leave its splitter output disabled.

Without Routes.xml the splitter imports an existing Ports.txt and leaves
it in place. Legacy imports assume the label CoTASA for incoming port
55276 and Condor 3 otherwise. Edit the label if needed. It affects only
the display. After a successful start the splitter saves Routes.xml.
Your batch command and /minimized switch still work.

Editing and restoring outputs
-----------------------------
Click Stop / Edit to pause forwarding. Change the source label and
Incoming UDP port at the top. Edit output names and ports below.
Remove hides the row and keeps it for later restoration. It does not
uninstall the application or remove the source. Use + Add output to restore a removed row
or create a new one. Restored rows keep their port and interval.
New and restored rows start unchecked. Verify the settings before
ticking the desired rows. Click Save / Start to save and resume.
At least one active output is required. Active ports must be distinct
from one another and from the incoming port. Scroll for extra outputs.

First installation with Condor as the source
--------------------------------------------
Enable UDP in Condor's UDP.ini. Use Host=127.0.0.1 and Port=55276.
Set each application's receive port to match the splitter output.
Turn off forwarding in receiving apps to avoid loops and duplicates.
All intervals start at Original. Untick unused applications.

XCSoar      55280  On   Use the Condor UDP telemetry device.
CoMoMap     55279  On   Check MacCready updates in the application.
CoTASA      55277  On   May warn that Condor sends to a different port.
FFB-Bridge  55278  Off  Verify compatibility before enabling.

IMPORTANT - Turn off existing UDP forwarding
--------------------------------------------
When Condor sends directly to the splitter, each application receives
its own feed. An old forwarding chain can cause duplicates or a loop.

1. Close CoTASA and CoMoMap. Back up CoTASA.ini and CoMoMap.ini.
2. In each file, put # at the start of any active Forward Port and
   Forward Address lines. Your values may differ. Leave the listening
   port enabled. Skip this step if no forwarding lines are active.

   Before
   Forward Port=55279
   Forward Address=127.0.0.1

   After
   # Forward Port=55279
   # Forward Address=127.0.0.1

3. Save the files and restart the applications. If you use FFB-Bridge,
   switch off its optional UDP forwarding too. Check live data in each
   receiver.

Older setup - If CoTASA still feeds the splitter, keep that forwarding
active and leave the splitter's CoTASA output unticked until you switch
Condor to send directly to the splitter.

XCSoar and CoTASA port settings
------------------------------
If XCSoar's list omits 55280, close XCSoar and back up the active
Condor.prf. In a text editor find the UDP port for the Condor telemetry
device. Change only that port value (often 55278) to 55280. Save, restart
XCSoar and verify reception. Restore the backup if necessary. This is a
user-tested workaround and may vary by version. Alternatively leave
XCSoar on 55278, set its splitter row to match and keep FFB-Bridge off.
CoTASA has been observed to work after dismissing the port warning.
Verify live data. The splitter never edits another app's settings.

Updates and support
-------------------
Both links are beside the startup options in the main window. You can
also right-click the tray icon for the same commands.

Check for updates contacts GitHub only when you select it. If a newer
release is available, choose Yes to open the release page. Download
the Windows ZIP and follow the upgrade steps above. The splitter never
installs updates automatically. UDP data and settings stay local.

Help and support opens the project README in your browser.
https://github.com/JBlyth/Condor-UDP-Splitter
Report problems under Issues or email cupxtools@gmail.com.
If the repository or release is unavailable, this guide works offline.

Troubleshooting
---------------
If an incoming port is busy, close the conflicting listener or select
a free port and match the upstream application's forwarding destination.
If the incoming packet count moves but an application shows no data,
check that its receive port matches the corresponding output. Actual
Hz measures sends, not acknowledgement. UDP has no delivery confirmation.
If the settings cannot be saved, check the application folder is writable.




