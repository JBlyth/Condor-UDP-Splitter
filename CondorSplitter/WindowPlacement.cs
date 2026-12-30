using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CondorSplitter
{
    internal static class WindowPlacement
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public Rect Monitor, Work;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromRect(ref Rect bounds, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        // Query Windows directly so a display switch cannot leave a cached screen list.
        // MONITOR_DEFAULTTOPRIMARY chooses primary only when no monitor intersects.
        internal static Rectangle WorkingArea(Rectangle window)
        {
            var r = new Rect { Left=window.Left, Top=window.Top, Right=window.Right, Bottom=window.Bottom };
            var monitor = MonitorFromRect(ref r, 1);
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return Rectangle.Empty;
            return Rectangle.FromLTRB(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom);
        }

        internal static Rectangle Fit(Rectangle window, Size desired, Rectangle work)
        {
            if (work.Width <= 0 || work.Height <= 0) return window;
            int width = Math.Min(desired.Width, work.Width);
            int height = Math.Min(desired.Height, work.Height);
            if (!work.IntersectsWith(window))
                return new Rectangle(work.Left + (work.Width-width)/2, work.Top + (work.Height-height)/2, width, height);
            int x = Math.Max(work.Left, Math.Min(window.Left, work.Right-width));
            int y = Math.Max(work.Top, Math.Min(window.Top, work.Bottom-height));
            return new Rectangle(x,y,width,height);
        }
    }

    public partial class MainForm
    {
        private bool rebuildPending, placementQueued, background, constrained;
        private bool InBackground => !Visible || WindowState == FormWindowState.Minimized;

        private void SyncWindowState()
        {
            if (!ready || released || background == InBackground) return;
            background = InBackground;
            timer.Interval = background ? 1000 : 400;
            if (!background)
            {
                QueuePlacement();
                UpdateStats();
            }
        }

        // Windows broadcasts these messages for topology, working area and scale
        // changes. Wait for the current batch of layout messages to finish.
        protected override void WndProc(ref Message m)
        {
            const int DisplayChange = 0x007E, SettingChange = 0x001A, DpiChanged = 0x02E0;
            base.WndProc(ref m);
            if (m.Msg == DisplayChange) rebuildPending = true;
            if (m.Msg == DisplayChange || m.Msg == SettingChange || m.Msg == DpiChanged)
                QueuePlacement();
        }

        private void QueuePlacement()
        {
            if (placementQueued || !ready || released || !IsHandleCreated || InBackground) return;
            placementQueued = true;
            BeginInvoke((Action)(() => {
                placementQueued = false;
                if (released || InBackground || !IsHandleCreated) return;
                if (rebuildPending) RebuildWindow();
                EnsureOnScreen();
            }));
        }

        // Replace the native top-level window once per display change batch.
        // Keep the form, controls, edits, tray icon and relay alive.
        private void RebuildWindow()
        {
            rebuildPending = false;
            RecreateHandle();
            Invalidate(true);
            Update();
        }

        private void EnsureOnScreen()
        {
            if (!ready || released || InBackground || WindowState != FormWindowState.Normal) return;
            var bounds = Bounds;
            Rectangle work = WindowPlacement.WorkingArea(bounds);
            if (work.IsEmpty) return;
            // The form has AutoScroll enabled. Limit its frame on small displays,
            // then recover its natural size once there is room on a larger display.
            Size desired = bounds.Size;
            if (constrained)
            {
                Size client = new Size(action.Right - AutoScrollPosition.X + Px(16),
                                       action.Bottom - AutoScrollPosition.Y + Px(14));
                desired = SizeFromClientSize(client);
            }
            Rectangle target = WindowPlacement.Fit(bounds, desired, work);
            constrained = target.Size != desired;
            if (target != bounds) Bounds = target;
        }
    }
}
