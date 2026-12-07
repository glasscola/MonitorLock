using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace MonitorLock {
    internal sealed class AppWindow {
        public IntPtr Handle;
        public uint Pid;
        public string Path="", Exe="", Title="";
    }
    internal enum LockSource { None, Manual, Auto }
    // Pure decisions, kept apart from Windows calls so the self test can cover every combination.
    internal static class LockPolicy {
        // blocked: display change pending or Windows locked. away: secondary-screen trip or temporary hold.
        public static LockSource Decide(bool blocked,bool away,bool manual,bool auto,bool autoPaused) {
            if(blocked || away) return LockSource.None;
            if(manual) return LockSource.Manual;
            if(auto && !autoPaused) return LockSource.Auto;
            return LockSource.None;
        }
        public static GameRule Match(IEnumerable<GameRule> rules,string exe) {
            if(rules==null || String.IsNullOrEmpty(exe)) return null;
            return rules.FirstOrDefault(r=>r!=null && r.Enabled && String.Equals(r.Exe,exe,StringComparison.OrdinalIgnoreCase));
        }
        public static MonitorInfo MonitorFor(IEnumerable<MonitorInfo> monitors,Rectangle window) {
            MonitorInfo best=null; long bestArea=0;
            foreach(var m in monitors.Where(x=>x.Active && !x.Bounds.IsEmpty)) {
                var overlap=Rectangle.Intersect(m.Bounds,window);
                long area=(long)overlap.Width*overlap.Height;
                if(overlap.Width>0 && overlap.Height>0 && area>bestArea) { bestArea=area; best=m; }
            }
            return best;
        }
        // The preferred screen wins unless the cursor is already there; otherwise the first other active screen.
        public static MonitorInfo TripTarget(IEnumerable<MonitorInfo> monitors,string preferred,MonitorInfo origin) {
            var active=monitors.Where(m=>m.Active && !m.Bounds.IsEmpty).OrderBy(m=>m.Number).ToList();
            var chosen=active.FirstOrDefault(m=>m.Id==preferred);
            if(chosen!=null) return origin!=null && chosen.Id==origin.Id?null:chosen;
            return active.FirstOrDefault(m=>origin==null || m.Id!=origin.Id);
        }
    }
    internal static class WindowTools {
        static readonly HashSet<string> Shell=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "explorer.exe","ApplicationFrameHost.exe","TextInputHost.exe","ShellExperienceHost.exe","StartMenuExperienceHost.exe","SearchHost.exe","SearchApp.exe","LockApp.exe","SystemSettings.exe"
        };
        public static bool IsShell(AppWindow w) { return w==null || Shell.Contains(w.Exe); }
        public static AppWindow Describe(IntPtr window) {
            if(window==IntPtr.Zero) return null;
            uint pid; Native.GetWindowThreadProcessId(window,out pid);
            if(pid==0) return null;
            string path=ProcessPath(pid);
            string exe=path!=null?System.IO.Path.GetFileName(path):ProcessName(pid);
            return new AppWindow { Handle=window, Pid=pid, Path=path??"", Exe=exe??"", Title=Title(window) };
        }
        // PROCESS_QUERY_LIMITED_INFORMATION also works for elevated processes.
        public static string ProcessPath(uint pid) {
            IntPtr process=Native.OpenProcess(0x1000,false,pid);
            if(process==IntPtr.Zero) return null;
            try { var text=new StringBuilder(1024); uint size=(uint)text.Capacity; return Native.QueryFullProcessImageName(process,0,text,ref size)?text.ToString():null; }
            finally { Native.CloseHandle(process); }
        }
        // Protected (anti-cheat) processes refuse a handle. The process list still gives the image name.
        static string ProcessName(uint pid) { try { using(var p=Process.GetProcessById((int)pid)) return p.ProcessName+".exe"; } catch { return null; } }
        public static string Title(IntPtr window) { var text=new StringBuilder(256); Native.GetWindowText(window,text,text.Capacity); return text.ToString().Trim(); }
        public static string ProgramName(string path,string exe) {
            try {
                if(!String.IsNullOrEmpty(path) && File.Exists(path)) {
                    var info=FileVersionInfo.GetVersionInfo(path);
                    if(!String.IsNullOrWhiteSpace(info.FileDescription)) return info.FileDescription.Trim();
                    if(!String.IsNullOrWhiteSpace(info.ProductName)) return info.ProductName.Trim();
                }
            } catch { }
            return String.IsNullOrEmpty(exe)?"알 수 없는 프로그램":System.IO.Path.GetFileNameWithoutExtension(exe);
        }
        // A game's window title is usually its real name; long titles (browsers, editors) fall back to the file description.
        public static string RuleName(AppWindow w) { return !String.IsNullOrWhiteSpace(w.Title) && w.Title.Length<=48?w.Title:ProgramName(w.Path,w.Exe); }
        public static Image IconFor(string path) {
            try { if(!String.IsNullOrEmpty(path) && File.Exists(path)) using(var icon=Icon.ExtractAssociatedIcon(path)) return icon.ToBitmap(); } catch { }
            return SystemIcons.Application.ToBitmap();
        }
        // Visible, unowned, non-tool, non-cloaked top-level windows in z-order, one entry per program.
        public static List<AppWindow> Applications() {
            var result=new List<AppWindow>(); var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            uint own=(uint)Process.GetCurrentProcess().Id;
            Native.EnumWindows(delegate(IntPtr window,IntPtr lp) {
                try {
                    if(!Native.IsWindowVisible(window) || Native.GetWindow(window,4)!=IntPtr.Zero) return true;
                    if((Native.GetWindowLong(window,-20)&0x80)!=0) return true;
                    int cloaked; if(Native.DwmGetWindowAttribute(window,14,out cloaked,4)==0 && cloaked!=0) return true;
                    if(Title(window).Length==0) return true;
                    var w=Describe(window);
                    if(w==null || w.Pid==own || w.Exe.Length==0 || IsShell(w) || !seen.Add(w.Exe)) return true;
                    result.Add(w);
                } catch { }
                return true;
            },IntPtr.Zero);
            return result;
        }
        // The top-level application window under a point, or zero for the desktop and taskbar.
        public static IntPtr TopLevelAt(int x,int y) {
            IntPtr window=Native.WindowFromPoint(new Native.Point { X=x, Y=y });
            if(window==IntPtr.Zero) return IntPtr.Zero;
            window=Native.GetAncestor(window,2);
            if(window==IntPtr.Zero || window==Native.GetShellWindow()) return IntPtr.Zero;
            var name=new StringBuilder(64); Native.GetClassName(window,name,name.Capacity);
            string cls=name.ToString();
            return cls=="Progman" || cls=="WorkerW" || cls=="Shell_TrayWnd" || cls=="Shell_SecondaryTrayWnd"?IntPtr.Zero:window;
        }
        // Windows only lets the foreground thread hand focus over, so attach to it while switching.
        public static bool Activate(IntPtr window) {
            if(window==IntPtr.Zero || !Native.IsWindow(window)) return false;
            if(Native.IsIconic(window)) Native.ShowWindow(window,9);
            if(Native.SetForegroundWindow(window) && Native.GetForegroundWindow()==window) return true;
            uint ignored; uint foregroundThread=Native.GetWindowThreadProcessId(Native.GetForegroundWindow(),out ignored);
            uint me=Native.GetCurrentThreadId();
            bool attached=foregroundThread!=0 && foregroundThread!=me && Native.AttachThreadInput(me,foregroundThread,true);
            try { Native.BringWindowToTop(window); Native.SetForegroundWindow(window); }
            finally { if(attached) Native.AttachThreadInput(me,foregroundThread,false); }
            return Native.GetForegroundWindow()==window;
        }
    }
}
