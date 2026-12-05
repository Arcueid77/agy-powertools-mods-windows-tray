using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyProduct("Antigravity")]

internal static class Fixture
{
    private const string WindowClass = "Chrome_WidgetWin_1";
    private const string Heartbeat = "agy-tray-fixture-heartbeat";
    private static readonly WindowProc Callback = Dispatch;
    private static string title;
    private static IntPtr window, module;
    private static int counter;

    [STAThread]
    private static int Main(string[] args)
    {
        title = args[0];
        module = GetModuleHandle(null);
        var spec = new WindowClassSpec { Instance = module, Class = WindowClass, Procedure = Callback };
        if (RegisterClass(ref spec) == 0) throw new InvalidOperationException("Could not register the fixture window.");
        Create(args.Length > 1);
        using (var timer = new Timer { Interval = 120 })
        {
            timer.Tick += delegate { SetProp(window, Heartbeat, new IntPtr(++counter)); };
            timer.Start();
            Application.Run(new ApplicationContext());
        }
        DestroyWindow(window);
        return 0;
    }

    private static void Create(bool iconic)
    {
        window = CreateWindowEx(0, WindowClass, title, 0x00cf0000, 88, 100, 630, 450,
            IntPtr.Zero, IntPtr.Zero, module, IntPtr.Zero);
        if (window == IntPtr.Zero) throw new InvalidOperationException("Could not create the fixture window.");
        ShowWindow(window, iconic ? 7 : 4);
    }

    private static IntPtr Dispatch(IntPtr hwnd, uint message, IntPtr wparam, IntPtr lparam)
    {
        if (message == 0x80c1)
        {
            DestroyWindow(window);
            Create(true);
            return IntPtr.Zero;
        }
        if (message == 0x10)
        {
            Application.ExitThread();
            return IntPtr.Zero;
        }
        return DefWindowProc(hwnd, message, wparam, lparam);
    }

    private delegate IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr wparam, IntPtr lparam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClassSpec
    {
        internal uint Style;
        internal WindowProc Procedure;
        internal int ClassExtra, WindowExtra;
        internal IntPtr Instance, Icon, Cursor, Brush;
        internal string Menu, Class;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string module);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClass(ref WindowClassSpec spec);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowEx(uint style, string name, string title,
        uint type, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DefWindowProc(IntPtr hwnd, uint message,
        IntPtr wparam, IntPtr lparam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(IntPtr hwnd, string name, IntPtr value);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
}
