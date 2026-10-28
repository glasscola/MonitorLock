using System;
using System.Runtime.InteropServices;

namespace MonitorLock {
    internal static class Native {
        [StructLayout(LayoutKind.Sequential)] public struct Luid { public uint Low; public int High; public override string ToString() { return High + ":" + Low; } }
        [StructLayout(LayoutKind.Sequential)] public struct Rational { public uint Numerator, Denominator; }
        [StructLayout(LayoutKind.Sequential)] public struct Source { public Luid Adapter; public uint Id, ModeIndex, Status; }
        [StructLayout(LayoutKind.Sequential)] public struct Target {
            public Luid Adapter; public uint Id, ModeIndex, Technology, Rotation, Scaling;
            public Rational Refresh; public uint Scanline; public int Available; public uint Status;
        }
        [StructLayout(LayoutKind.Sequential)] public struct Path { public Source Source; public Target Target; public uint Flags; }
        // DISPLAYCONFIG_MODE_INFO: 16 byte header and a 48 byte native union.
        [StructLayout(LayoutKind.Explicit, Size=64)] public struct Mode {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(4)] public uint Id;
            [FieldOffset(8)] public Luid Adapter;
            [FieldOffset(16)] public ulong U0;
            [FieldOffset(24)] public ulong U1;
            [FieldOffset(32)] public ulong U2;
            [FieldOffset(40)] public ulong U3;
            [FieldOffset(48)] public ulong U4;
            [FieldOffset(56)] public ulong U5;
            [FieldOffset(16)] public uint Width;
            [FieldOffset(20)] public uint Height;
            [FieldOffset(28)] public int X;
            [FieldOffset(32)] public int Y;
        }
        [StructLayout(LayoutKind.Sequential)] public struct Header { public uint Type, Size; public Luid Adapter; public uint Id; }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] public struct SourceName {
            public Header Header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Gdi;
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] public struct TargetName {
            public Header Header; public uint Flags, Technology; public ushort Manufacturer, Product; public uint Connector;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=64)] public string Friendly;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string DevicePath;
        }
        [StructLayout(LayoutKind.Sequential)] public struct Rect {
            public int Left, Top, Right, Bottom;
            public Rect(System.Drawing.Rectangle r) { Left=r.Left; Top=r.Top; Right=r.Right; Bottom=r.Bottom; }
        }
        [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct KeyboardData { public uint Vk, Scan, Flags, Time; public UIntPtr Extra; }
        public delegate IntPtr HookProc(int code, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] public static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] public static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] Path[] pathArray, ref uint modes, [Out] Mode[] modeArray, IntPtr topology);
        [DllImport("user32.dll")] public static extern int SetDisplayConfig(uint paths, [In] Path[] pathArray, uint modes, [In] Mode[] modeArray, uint flags);
        [DllImport("user32.dll", EntryPoint="DisplayConfigGetDeviceInfo")] public static extern int GetSourceName(ref SourceName info);
        [DllImport("user32.dll", EntryPoint="DisplayConfigGetDeviceInfo")] public static extern int GetTargetName(ref TargetName info);
        [DllImport("user32.dll", SetLastError=true)] public static extern bool ClipCursor(ref Rect rect);
        [DllImport("user32.dll", EntryPoint="ClipCursor", SetLastError=true)] public static extern bool ReleaseCursor(IntPtr none);
        [DllImport("user32.dll")] public static extern bool GetClipCursor(out Rect rect);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll", SetLastError=true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wp, IntPtr lp);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll", SetLastError=true)] public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("shcore.dll")] public static extern int SetProcessDpiAwareness(int value);
    }
}
