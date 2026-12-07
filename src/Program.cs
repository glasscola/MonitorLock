using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MonitorLock {
    internal static class Program {
        public static Icon AppIcon=SystemIcons.Application;
        [STAThread] static int Main(string[] args) {
            string data=Argument(args,"--data-dir");
            Storage.DirectoryPath=String.IsNullOrEmpty(data)?Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"UserData"):Path.GetFullPath(data);
            if(args.Length>0&&args[0]=="--watch") return Watch(args);
            try {
                Directory.CreateDirectory(Storage.DirectoryPath);
                if(args.Contains("--system-test")||args.Contains("--safety-probe")||args.Contains("--self-test")||args.Contains("--diagnose")) {
                    try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch(EntryPointNotFoundException) { Native.SetProcessDpiAwareness(2); }
                }
                if(args.Contains("--self-test")) return SelfTests.Run(Argument(args,"--report"));
                if(args.Contains("--system-test")) return SelfTests.SystemTest();
                if(args.Contains("--safety-probe")) return SelfTests.SafetyProbe();
                if(args.Contains("--diagnose")) return Diagnose();
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                bool first;
                using(var mutex=new Mutex(true,"Local\\MonitorLock.Desktop.v1",out first))
                using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\MonitorLock.Show.v1")) {
                    if(!first) { show.Set(); return 0; }
                    Recover();
                    var pendingGuard=new ProcessStartInfo(Application.ExecutablePath,"--watch "+Process.GetCurrentProcess().Id+" --data-dir "+Quote(Storage.DirectoryPath)) {UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
                    Process.Start(pendingGuard);
                    AppIcon=LoadIcon();
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException+=delegate(object sender,ThreadExceptionEventArgs e) { Storage.Log(e.Exception.ToString()); Native.ReleaseCursor(IntPtr.Zero); Storage.Delete("cursor-owner.xml"); Application.Exit(); };
                    AppDomain.CurrentDomain.UnhandledException+=delegate(object sender,UnhandledExceptionEventArgs e) { Native.ReleaseCursor(IntPtr.Zero); Storage.Log(Convert.ToString(e.ExceptionObject)); };
                    Application.Run(new MainForm(show));
                    mutex.ReleaseMutex();
                }
                return 0;
            } catch(Exception e) { Native.ReleaseCursor(IntPtr.Zero); Storage.Log(e.ToString()); if(!args.Contains("--self-test")&&!args.Contains("--diagnose")&&!args.Contains("--system-test")&&!args.Contains("--safety-probe")) MessageBox.Show(e.Message,"MonitorLock 시작 오류",MessageBoxButtons.OK,MessageBoxIcon.Error); return 1; }
        }
        // v6 ships as a single exe. The icon is a resource inside it; a MonitorLock.ico next to it is only a fallback.
        static Icon LoadIcon() {
            try {
                using(var stream=typeof(Program).Assembly.GetManifestResourceStream("MonitorLock.ico")) if(stream!=null) return new Icon(stream);
                string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MonitorLock.ico");
                if(File.Exists(path)) return new Icon(path);
            } catch(Exception e) { Storage.Log("아이콘을 불러오지 못했습니다: "+e.Message); }
            return SystemIcons.Application;
        }
        static int Watch(string[] args) {
            try {
                int pid=Int32.Parse(args[1]);
                using(var parent=Process.GetProcessById(pid)) parent.WaitForExit();
            } catch { }
            Recover(); return 0;
        }
        static void Recover() {
            bool ownedCursor=File.Exists(Storage.FilePath("cursor-owner.xml"));
            if(ownedCursor) Native.ReleaseCursor(IntPtr.Zero);
            var pending=Storage.Load<DisplaySnapshot>("pending-display.xml");
            if(pending!=null) {
                try { Displays.Restore(pending); Storage.Delete("pending-display.xml"); Storage.Log("미확인 화면 구성을 자동 복원했습니다."); }
                catch(Exception e) { Storage.Log("자동 화면 복원 실패: "+e); }
            }
            // The desktop may have expanded during rollback. Release again against the restored desktop.
            if(ownedCursor||pending!=null) Native.ReleaseCursor(IntPtr.Zero);
            if(ownedCursor) Storage.Delete("cursor-owner.xml");
        }
        static int Diagnose() {
            var monitors=Displays.List();
            string report="OS: "+Environment.OSVersion+Environment.NewLine+"64-bit process: "+Environment.Is64BitProcess+Environment.NewLine;
            report+="Struct sizes: Path="+System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.Path))+", Mode="+System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.Mode))+Environment.NewLine;
            report+=String.Join(Environment.NewLine,monitors.Select(m=>m.Number+" | "+m.Name+" | "+m.Gdi+" | active="+m.Active+" | "+m.Bounds).ToArray());
            File.WriteAllText(Storage.FilePath("diagnostics.txt"),report); return 0;
        }
        static string Argument(string[] args,string name) { int i=Array.IndexOf(args,name); return i>=0&&i+1<args.Length?args[i+1]:null; }
        internal static string Quote(string value) { return "\""+value.TrimEnd('\\')+"\""; }
    }
}
