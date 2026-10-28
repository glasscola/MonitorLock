using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace MonitorLock {
    internal static class SelfTests {
        public static int Run(string reportPath) {
            var results=new List<string>(); int failed=0;
            Action<string,Action> test=delegate(string name,Action body) { try { body(); results.Add("PASS "+name); } catch(Exception e) { failed++; results.Add("FAIL "+name+": "+e.Message); } };
            test("Native display structures match Windows ABI",delegate { Assert(Marshal.SizeOf(typeof(Native.Path))==72); Assert(Marshal.SizeOf(typeof(Native.Mode))==64); Assert(Marshal.SizeOf(typeof(Native.SourceName))==84); Assert(Marshal.SizeOf(typeof(Native.TargetName))==420); });
            test("General two-key chord and autorepeat",delegate {
                int fired=0; var h=new Hotkeys(); h.Bindings.Add(new Binding("test",120,65)); h.Fired=delegate { fired++; };
                h.Feed(120,true); h.Feed(65,true); h.Feed(65,true); Assert(fired==1); h.Feed(65,false); h.Feed(65,true); Assert(fired==2); h.Dispose();
            });
            test("Three arbitrary keys work in reverse order",delegate {
                int fired=0; var h=new Hotkeys(); h.Bindings.Add(new Binding("test",120,65,83)); h.Fired=delegate { fired++; };
                h.Feed(83,true); h.Feed(65,true); Assert(fired==0); h.Feed(120,true); Assert(fired==1);
            });
            test("Single key fires once until release",delegate { int count=0;var h=new Hotkeys();h.Bindings.Add(new Binding("test",119));h.Fired=delegate{count++;};h.Feed(119,true);h.Feed(119,true);Assert(count==1);h.Feed(119,false);h.Feed(119,true);Assert(count==2); });
            test("Async reconciliation does not retrigger a suppressed held key",delegate {int count=0;var h=new Hotkeys();h.Bindings.Add(new Binding("test",119));h.Fired=delegate{count++;};h.Feed(119,true);h.Reconcile();h.Feed(119,true);Assert(count==1);h.Feed(119,false);h.Feed(119,true);Assert(count==2);});
            test("Left and right modifiers normalize correctly",delegate { int count=0;var h=new Hotkeys();h.Bindings.Add(new Binding("test",17,18,76));h.Fired=delegate{count++;};h.Feed(163,true);h.Feed(164,true);h.Feed(76,true);Assert(count==1); });
            test("Temporary hold has separate start and release",delegate {
                var calls=new List<bool>();var h=new Hotkeys();h.Bindings.Add(new Binding("temporary",120,65));h.Fired=delegate(string a,bool p){calls.Add(p);};h.Feed(120,true);h.Feed(65,true);h.Feed(120,false);h.Feed(65,false);Assert(calls.SequenceEqual(new[]{true,false}));
            });
            test("Extra held keys do not accidentally activate",delegate {int count=0;var h=new Hotkeys();h.Bindings.Add(new Binding("test",120,65));h.Fired=delegate{count++;};h.Feed(87,true);h.Feed(120,true);h.Feed(65,true);Assert(count==0);});
            test("Prefix and duplicate conflicts rejected",delegate {var bindings=new[]{new Binding("one",120)};Assert(Hotkeys.Validate(new[]{120,65},"two",bindings)!=null);Assert(Hotkeys.Validate(new[]{120},"two",bindings)!=null);Assert(Hotkeys.Validate(new[]{121,65},"two",bindings)==null);});
            test("Reserved and oversized shortcuts rejected",delegate { Assert(Hotkeys.Validate(new[]{17,18,19},"x",new Binding[0])!=null);Assert(Hotkeys.Validate(new[]{91,65},"x",new Binding[0])!=null);Assert(Hotkeys.Validate(new[]{17,18,46},"x",new Binding[0])!=null);Assert(Hotkeys.Validate(new[]{1,2,3,4},"x",new Binding[0])!=null); });
            test("Recording suspends actions and captures arbitrary chords",delegate {int count=0;int[] recorded=null;var h=new Hotkeys();h.Bindings.Add(new Binding("test",120));h.Fired=delegate{count++;};h.Recorded=delegate(int[] k){recorded=k;};h.StartCapture();h.Feed(120,true);h.Feed(65,true);h.Feed(65,false);h.Feed(120,false);Assert(count==0);Assert(recorded.Contains(120)&&recorded.Contains(65));h.StopCapture();h.Feed(120,true);Assert(count==1);});
            test("Recording retains held keys across async reconciliation",delegate {int[] recorded=null;var h=new Hotkeys();h.Recorded=delegate(int[] k){recorded=k;};h.StartCapture();h.Feed(120,true);h.Feed(65,true);h.Reconcile();h.Feed(83,true);Assert(recorded.Length==3&&recorded.Contains(120)&&recorded.Contains(65)&&recorded.Contains(83));});
            test("Emergency key works during recording",delegate {int count=0;var h=new Hotkeys();h.Fired=delegate(string a,bool p){if(a=="emergency")count++;};h.StartCapture();h.Feed(162,true);h.Feed(164,true);h.Feed(19,true);Assert(count==1);});
            test("Settings save and reload retains physical display identity",delegate {var s=Settings.Defaults();s.Selected="test-monitor-identity";s.Bindings.Add(new Binding("custom",120,65,83));Storage.Save("test-settings.xml",s);var restored=Storage.Load<Settings>("test-settings.xml");Assert(restored.Selected==s.Selected);Assert(restored.Bindings.Last().Keys.SequenceEqual(new[]{120,65,83}));Storage.Delete("test-settings.xml");});
            test("Active display capture can be serialized without applying changes",delegate {var snapshot=Displays.Capture();Assert(snapshot.PathCount>0);Storage.Save("test-snapshot.xml",snapshot);var restored=Storage.Load<DisplaySnapshot>("test-snapshot.xml");Assert(restored.Paths.SequenceEqual(snapshot.Paths));Assert(restored.Modes.SequenceEqual(snapshot.Modes));Storage.Delete("test-snapshot.xml");});
            test("Connected display enumeration returns unique identities",delegate {var monitors=Displays.List();Assert(monitors.Count>0);Assert(monitors.Select(m=>m.Id).Distinct().Count()==monitors.Count);Assert(monitors.Where(m=>m.Active).Any(m=>m.Bounds.Width>0));});
            results.Add("RESULT: "+(results.Count-failed)+" passed, "+failed+" failed");
            File.WriteAllLines(String.IsNullOrEmpty(reportPath)?Storage.FilePath("self-test.txt"):reportPath,results.ToArray()); return failed==0?0:1;
        }
        static void Assert(bool condition) { if(!condition) throw new Exception("Assertion failed"); }
        public static int SafetyProbe() {
            var start=new ProcessStartInfo(Application.ExecutablePath,"--watch "+Process.GetCurrentProcess().Id+" --data-dir "+Program.Quote(Storage.DirectoryPath)) {UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
            Process.Start(start);
            var original=Displays.Capture();
            Storage.Save("pending-display.xml",original);
            var target=Displays.List().First(m=>m.Active);
            Displays.Only(target);
            Storage.Save("cursor-owner.xml",new Alias {Id=target.Id});
            var r=new Native.Rect(Screen.PrimaryScreen.Bounds);
            if(!Native.ClipCursor(ref r)) throw new Exception("Probe clip failed");
            File.WriteAllText(Storage.FilePath("probe-ready.txt"),"ready");
            Thread.Sleep(30000); return 2;
        }
        public static int SystemTest() {
            var results=new List<string>(); var original=Displays.Capture(); Native.Point cursor; Native.GetCursorPos(out cursor);
            try {
                var list=Displays.List();
                var active=list.First(m=>m.Active);
                var rect=new Native.Rect(active.Bounds);
                Assert(Native.ClipCursor(ref rect));
                Native.Rect actual; Assert(Native.GetClipCursor(out actual));
                Assert(actual.Left==rect.Left&&actual.Right==rect.Right&&actual.Top==rect.Top&&actual.Bottom==rect.Bottom);
                Native.SetCursorPos(active.Bounds.Right+500,active.Bounds.Bottom+500);
                Native.Point constrained; Native.GetCursorPos(out constrained); Assert(active.Bounds.Contains(constrained.X,constrained.Y));
                Native.ReleaseCursor(IntPtr.Zero); results.Add("PASS Native cursor confinement and attempted boundary crossing");
                foreach(var monitor in list) {
                    Displays.Only(monitor); Thread.Sleep(350);
                    var enabled=Displays.List().Where(m=>m.Active).ToList();
                    Assert(enabled.Count==1&&enabled[0].Id==monitor.Id);
                    // Activate another currently disabled screen directly, without restoring first.
                    var other=list.FirstOrDefault(m=>m.Id!=monitor.Id);
                    if(other!=null) { Displays.Only(other); Thread.Sleep(350); enabled=Displays.List().Where(m=>m.Active).ToList(); Assert(enabled.Count==1&&enabled[0].Id==other.Id); }
                    Displays.Restore(original); Thread.Sleep(350);
                    Assert(Displays.List().Count(m=>m.Active)==original.PathCount);
                    results.Add("PASS Single display output, inactive target activation and exact rollback: "+monitor.Number);
                }
                Displays.Extend(); Thread.Sleep(350); Assert(Displays.List().All(m=>m.Active)); Displays.Restore(original);
                results.Add("PASS Extend mode and original configuration restoration");
                Storage.Delete("probe-ready.txt");
                using(var probe=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--safety-probe --data-dir "+Program.Quote(Storage.DirectoryPath)) {UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden})) {
                    bool killed=false;
                    try {
                        var deadline=DateTime.UtcNow.AddSeconds(12);
                        while(!File.Exists(Storage.FilePath("probe-ready.txt"))&&DateTime.UtcNow<deadline&&!probe.HasExited) Thread.Sleep(50);
                        if(!File.Exists(Storage.FilePath("probe-ready.txt"))) throw new Exception("Crash probe did not become ready");
                        probe.Kill(); killed=true; probe.WaitForExit();
                        deadline=DateTime.UtcNow.AddSeconds(10);
                        while((File.Exists(Storage.FilePath("pending-display.xml"))||File.Exists(Storage.FilePath("cursor-owner.xml")))&&DateTime.UtcNow<deadline) Thread.Sleep(100);
                        if(File.Exists(Storage.FilePath("pending-display.xml"))||File.Exists(Storage.FilePath("cursor-owner.xml"))) throw new Exception("Watchdog did not clear its recovery markers");
                        if(Displays.List().Count(m=>m.Active)!=original.PathCount) throw new Exception("Watchdog did not restore the original monitor count");
                        Native.GetClipCursor(out actual); var desktop=SystemInformation.VirtualScreen;
                        if(actual.Left!=desktop.Left||actual.Top!=desktop.Top||actual.Right!=desktop.Right||actual.Bottom!=desktop.Bottom) throw new Exception("Watchdog cursor rectangle: "+actual.Left+","+actual.Top+","+actual.Right+","+actual.Bottom+" versus desktop "+desktop);
                        results.Add("PASS Independent watchdog restores display and releases cursor after forced termination");
                    } finally { if(!killed&&!probe.HasExited) { probe.Kill(); probe.WaitForExit(); Thread.Sleep(500); } }
                }
                results.Add("RESULT: all system checks passed");
                return 0;
            } catch(Exception e) { results.Add("FAIL "+e); return 1; }
            finally {
                Native.ReleaseCursor(IntPtr.Zero);
                try { Displays.Restore(original); } catch(Exception e) { results.Add("RESTORE FAILED "+e); }
                Native.SetCursorPos(cursor.X,cursor.Y);
                Storage.Delete("probe-ready.txt");
                File.WriteAllLines(Storage.FilePath("system-test.txt"),results.ToArray());
            }
        }
    }
}
