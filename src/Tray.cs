using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AgyWindowsTray
{
    internal sealed class Tray : ApplicationContext
    {
        private readonly MinimizeMonitor monitor;
        private readonly Recovery recovery;
        private readonly EventWaitHandle stop;
        private readonly TrayWindow window;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 650 };
        private readonly ContextMenuStrip menu = new ContextMenuStrip();

        internal Tray(MinimizeMonitor monitor, Recovery recovery, EventWaitHandle stop)
        {
            this.monitor = monitor;
            this.recovery = recovery;
            this.stop = stop;
            var restore = new ToolStripMenuItem(Program.Text("Restore Antigravity", "恢复 Antigravity"));
            restore.Click += delegate { Restore(); };
            var exit = new ToolStripMenuItem(Program.Text("Exit tray helper", "退出托盘助手"));
            exit.Click += delegate { ExitThread(); };
            menu.Items.AddRange(new ToolStripItem[] { restore, exit });
            window = new TrayWindow(Restore, Popup, ExitThread);
            recovery.RestoreAll();
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        private void Tick()
        {
            if (stop.WaitOne(0)) { ExitThread(); return; }
            bool wasReady = window.Ready;
            if (window.EnsureRegistered())
            {
                if (!wasReady || window.RegistrationChanged)
                {
                    monitor.Reset();
                    window.RegistrationChanged = false;
                }
                monitor.Poll(delegate { return window.Ready; });
            }
            else
            {
                monitor.Reset();
                if (recovery.HasEntries) recovery.RestoreAll();
            }
        }

        private void Restore()
        {
            recovery.RestoreAll();
            monitor.Reset();
        }

        private void Popup()
        {
            Windows.SetForegroundWindow(window.Handle);
            menu.Show(Cursor.Position);
            Windows.PostMessage(window.Handle, Windows.WmNull, IntPtr.Zero, IntPtr.Zero);
        }

        protected override void ExitThreadCore()
        {
            timer.Stop();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                menu.Dispose();
                window.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class TrayWindow : NativeWindow, IDisposable
        {
            private const uint NotificationFlags = 1 | 2 | 4; // message, icon, tooltip
            private readonly uint taskbarCreated = Windows.RegisterWindowMessage("TaskbarCreated");
            private readonly Action restore, popup, exit;
            private Windows.NotifyData icon;
            private IntPtr shell;
            private uint shellPid;
            private bool registered;
            internal bool RegistrationChanged;

            internal TrayWindow(Action restore, Action popup, Action exit)
            {
                this.restore = restore;
                this.popup = popup;
                this.exit = exit;
                // TaskbarCreated is broadcast to top-level windows.
                CreateHandle(new CreateParams { Caption = Program.Caption, ExStyle = 0x80 });
                icon = new Windows.NotifyData {
                    Size = (uint)Marshal.SizeOf(typeof(Windows.NotifyData)), Window = Handle, Id = 1,
                    Flags = NotificationFlags, Message = Windows.WmTray, Icon = SystemIcons.Application.Handle,
                    Tip = Program.Caption
                };
            }

            internal bool Ready
            {
                get
                {
                    uint pid;
                    return registered && Windows.FindWindow("Shell_TrayWnd", null) == shell &&
                        Windows.GetWindowThreadProcessId(shell, out pid) != 0 && pid == shellPid;
                }
            }

            internal bool EnsureRegistered()
            {
                if (Ready) return true;
                registered = false;
                shell = Windows.FindWindow("Shell_TrayWnd", null);
                if (shell == IntPtr.Zero || Windows.GetWindowThreadProcessId(shell, out shellPid) == 0) return false;
                registered = Windows.Shell_NotifyIcon(Windows.NimAdd, ref icon);
                if (registered) RegistrationChanged = true;
                return Ready;
            }

            protected override void WndProc(ref Message message)
            {
                if (taskbarCreated != 0 && (uint)message.Msg == taskbarCreated)
                {
                    registered = false;
                    EnsureRegistered();
                    return;
                }
                switch ((uint)message.Msg)
                {
                    case Windows.WmTray:
                        if (message.WParam.ToInt64() == 1)
                        {
                            if (message.LParam.ToInt64() == Windows.WmLeftUp) restore();
                            if (message.LParam.ToInt64() == Windows.WmRightUp) popup();
                        }
                        return;
                    case Windows.WmClose:
                        exit();
                        return;
                    default: base.WndProc(ref message); return;
                }
            }

            public void Dispose()
            {
                Windows.Shell_NotifyIcon(Windows.NimDelete, ref icon);
                DestroyHandle();
            }
        }
    }
}
