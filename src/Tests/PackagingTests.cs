using System;
using System.Drawing;
using System.IO;

namespace MonitorLock {
    // Single-exe distribution (v6): everything the program needs besides UserData travels inside MonitorLock.exe.
    internal static partial class SelfTests {
        static void PackagingTests(Action<string,Action> test) {
            var assembly=typeof(Program).Assembly;
            test("Single exe carries its tray icon as a resource",delegate {
                using(var stream=assembly.GetManifestResourceStream("MonitorLock.ico")) {
                    Assert(stream!=null,"icon resource");
                    using(var icon=new Icon(stream,16,16)) Assert(icon.Width>0 && icon.Height>0,"icon size");
                }
            });
            test("Rows added after layout scale with the screen even without MonitorLock.exe.config",delegate {
                float system; using(var g=Graphics.FromHwnd(IntPtr.Zero)) system=g.DpiX/96f;
                using(var host=new System.Windows.Forms.Panel()) {
                    Assert(Math.Abs(Theme.Scale(host)-system)<0.01f,"scale "+Theme.Scale(host)+" system "+system);
                    var row=new System.Windows.Forms.Panel {Width=100,Height=20}; Theme.Fit(host,row);
                    Assert(Math.Abs(row.Width-100*system)<=1 && Math.Abs(row.Height-20*system)<=1,"row "+row.Size);
                    row.Dispose();
                }
            });
        }
    }
}
