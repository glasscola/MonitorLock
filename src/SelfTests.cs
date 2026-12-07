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
            // ---- v2 ----
            test("Mouse hook structure matches Windows ABI",delegate { Assert(Marshal.SizeOf(typeof(Native.MouseData))==(IntPtr.Size==8?32:24)); Assert(Marshal.SizeOf(typeof(Native.Msg))==(IntPtr.Size==8?48:32)); });
            test("Mouse side button binding fires once and is not passed on",delegate {
                int fired=0; var h=new Hotkeys(); h.Bindings.Add(new Binding("trip",6)); h.Fired=delegate(string a,bool p) { if(a=="trip"&&p) fired++; };
                Assert(h.Feed(6,true)); Assert(h.Feed(6,false)); Assert(fired==1); Assert(!h.Feed(5,true)); Assert(!h.Feed(5,false));
                Assert(Hotkeys.Text(new[]{6})=="마우스 앞으로 버튼"); Assert(Hotkeys.Text(new[]{17,4})=="Ctrl + 마우스 휠 버튼");
            });
            test("Hook bindings are an isolated copy of the settings",delegate {
                int fired=0; var settingsList=new List<Binding>{new Binding("test",120)}; var h=new Hotkeys(); h.SetBindings(settingsList); h.Fired=delegate { fired++; };
                settingsList[0].Keys=new[]{121}; h.Feed(120,true); Assert(fired==1);
            });
            test("Input thread installs the mouse hook only while a mouse button is bound",delegate {
                var h=new Hotkeys();
                try {
                    h.Install(); Assert(!h.MouseHookActive);
                    h.SetBindings(new[]{new Binding("trip",5)}); Assert(WaitFor(delegate { return h.MouseHookActive; }));
                    h.SetBindings(new[]{new Binding("trip",120)}); Assert(WaitFor(delegate { return !h.MouseHookActive; }));
                    h.StartCapture(); Assert(WaitFor(delegate { return h.MouseHookActive; }));
                    h.StopCapture(); Assert(WaitFor(delegate { return !h.MouseHookActive; }));
                } finally { h.Dispose(); }
            });
            test("Lock priority: away beats manual, manual beats auto, pause only stops auto",delegate {
                Assert(LockPolicy.Decide(false,false,true,true,false)==LockSource.Manual);
                Assert(LockPolicy.Decide(false,false,false,true,false)==LockSource.Auto);
                Assert(LockPolicy.Decide(false,false,false,true,true)==LockSource.None);
                Assert(LockPolicy.Decide(false,false,true,true,true)==LockSource.Manual);
                Assert(LockPolicy.Decide(false,true,true,true,false)==LockSource.None);
                Assert(LockPolicy.Decide(true,false,true,false,false)==LockSource.None);
                Assert(LockPolicy.Decide(false,false,false,false,false)==LockSource.None);
            });
            test("Game rules match executable name, ignoring case and disabled rules",delegate {
                var rules=new List<GameRule>{new GameRule{Exe="eldenring.exe",Name="ELDEN RING"},new GameRule{Exe="game.exe",Enabled=false}};
                Assert(LockPolicy.Match(rules,"EldenRing.EXE")==rules[0]); Assert(LockPolicy.Match(rules,"game.exe")==null); Assert(LockPolicy.Match(rules,"")==null); Assert(LockPolicy.Match(rules,"chrome.exe")==null);
            });
            test("Auto lock picks the monitor holding most of the game window",delegate {
                var a=Fake("a",1,0,0,1920,1080); var b=Fake("b",2,1920,0,2560,1440); var off=Fake("c",3,0,0,0,0); off.Active=false;
                var list=new List<MonitorInfo>{a,b,off};
                Assert(LockPolicy.MonitorFor(list,new System.Drawing.Rectangle(1800,100,800,600))==b);
                Assert(LockPolicy.MonitorFor(list,new System.Drawing.Rectangle(-8,-8,1936,1096))==a);
                Assert(LockPolicy.MonitorFor(list,new System.Drawing.Rectangle(9000,9000,10,10))==null);
            });
            test("Trip target: chosen screen, otherwise another screen, never the current one",delegate {
                var a=Fake("a",1,0,0,1920,1080); var b=Fake("b",2,1920,0,1920,1080); var c=Fake("c",3,-1920,0,1920,1080);
                var list=new List<MonitorInfo>{c,b,a};
                Assert(LockPolicy.TripTarget(list,"",a)==b); Assert(LockPolicy.TripTarget(list,"c",a)==c); Assert(LockPolicy.TripTarget(list,"a",a)==null);
                Assert(LockPolicy.TripTarget(list,"missing",b)==a); Assert(LockPolicy.TripTarget(new List<MonitorInfo>{a},"",a)==null);
            });
            test("Version 1 settings load with current defaults",delegate {
                File.WriteAllText(Storage.FilePath("test-v1.xml"),"<?xml version=\"1.0\"?><Settings xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"><Selected>m1</Selected><CloseToTray>false</CloseToTray><Toasts>true</Toasts><Bindings><Binding><Action>toggle</Action><Keys><int>17</int><int>18</int><int>76</int></Keys></Binding></Bindings><Aliases /></Settings>");
                var loaded=Storage.Load<Settings>("test-v1.xml"); Storage.Delete("test-v1.xml");
                Assert(loaded!=null && loaded.Selected=="m1" && !loaded.CloseToTray && loaded.Games!=null && loaded.Games.Count==0 && loaded.TripFocus && loaded.TripTarget=="");
                var s=Settings.Defaults(); s.Games.Add(new GameRule{Exe="x.exe",Name="X",Monitor="m2",Enabled=false}); Storage.Save("test-v2.xml",s);
                var back=Storage.Load<Settings>("test-v2.xml"); Storage.Delete("test-v2.xml");
                Assert(back.Version==Settings.CurrentVersion && back.Games.Count==1 && back.Games[0].Monitor=="m2" && !back.Games[0].Enabled && back.Bindings.Any(b=>b.Action=="trip"));
            });
            test("Process identification reads this program's executable",delegate {
                string path=WindowTools.ProcessPath((uint)Process.GetCurrentProcess().Id);
                Assert(path!=null && path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)); Assert(WindowTools.Applications()!=null);
            });
            test("Keyboard hook failure is retried instead of stopping the program",delegate {
                var h=new Hotkeys();
                try {
                    Hotkeys.FailForTest=3; Assert(!h.Install() && !h.Active && h.LastError==5);
                    Hotkeys.FailForTest=1; Assert(h.Install() && h.Active && h.LastError==0);
                    Assert(h.Install());
                    h.SetBindings(new[]{new Binding("trip",5)}); Assert(WaitFor(delegate { return h.MouseHookActive; }));
                } finally { Hotkeys.FailForTest=0; h.Dispose(); }
            });
            // ---- v3 ----
            test("Preset keeps current positions with the primary at the origin",delegate {
                var a=Fake("a",1,0,0,2560,1440); var b=Fake("b",2,2560,180,1920,1080); var c=Fake("c",3,0,0,0,0); c.Active=false; c.Bounds=System.Drawing.Rectangle.Empty;
                var all=new List<MonitorInfo>{a,b,c}; Func<MonitorInfo,string> n=m=>m.Name;
                var work=PresetLayout.Build(all,new[]{"a","b"},"a",n); Assert(work.Count==2 && work.Any(p=>p.Id=="a"&&p.X==0&&p.Y==0) && work.Any(p=>p.Id=="b"&&p.X==2560&&p.Y==180));
                var flipped=PresetLayout.Build(all,new[]{"a","b"},"b",n); Assert(flipped.Any(p=>p.Id=="a"&&p.X==-2560&&p.Y==-180) && flipped.Any(p=>p.Id=="b"&&p.X==0&&p.Y==0));
                var tv=PresetLayout.Build(all,new[]{"a","c"},"a",n); Assert(tv.Any(p=>p.Id=="c"&&p.X==2560&&p.Y==0));
                var only=PresetLayout.Build(all,new[]{"c"},"c",n); Assert(only.Count==1 && only[0].X==0 && only[0].Y==0);
                bool threw=false; try { PresetLayout.Build(all,new string[0],"a",n); } catch(InvalidOperationException) { threw=true; } Assert(threw);
            });
            test("Preset detects missing monitors and an already applied layout",delegate {
                var a=Fake("a",1,0,0,2560,1440); var b=Fake("b",2,2560,180,1920,1080);
                var preset=new DisplayPreset{Id="p",Name="작업용",Monitors=PresetLayout.Build(new[]{a,b},new[]{"a","b"},"a",m=>m.Name)};
                Assert(PresetLayout.Missing(preset,new[]{a,b}).Count==0 && PresetLayout.Missing(preset,new[]{a}).Single().Id=="b");
                Assert(PresetLayout.Matches(preset,new[]{a,b}));
                var moved=Fake("b",2,2560,0,1920,1080); Assert(!PresetLayout.Matches(preset,new[]{a,moved}));
                var off=Fake("b",2,0,0,0,0); off.Active=false; Assert(!PresetLayout.Matches(preset,new[]{a,off}));
                Assert(PresetLayout.Summary(preset,new[]{a,b})=="1번(주) + 2번");
            });
            test("Preset fallback places monitors side by side around the primary",delegate {
                var wanted=new List<Placement>{new Placement{Key="b",X=3000,Y=500},new Placement{Key="a",X=0,Y=0},new Placement{Key="c",X=-1000,Y=0}};
                var sizes=new Dictionary<string,System.Drawing.Size>{{"a",new System.Drawing.Size(1920,1080)},{"c",new System.Drawing.Size(1280,1024)}};
                var r=PresetLayout.Compact(wanted,sizes,"a");
                Assert(r.First(p=>p.Key=="c").X==-1280 && r.First(p=>p.Key=="a").X==0 && r.First(p=>p.Key=="b").X==1920 && r.All(p=>p.Y==0));
            });
            test("Presets survive saving and older settings load without them",delegate {
                var s=Settings.Defaults(); s.Presets.Add(new DisplayPreset{Id="p1",Name="TV용",Monitors=new List<PresetMonitor>{new PresetMonitor{Id="tv",Name="LG TV",X=0,Y=0,Width=3840,Height=2160}}}); s.Bindings.Add(new Binding("preset|p1",120));
                Storage.Save("test-v3.xml",s); var back=Storage.Load<Settings>("test-v3.xml"); Storage.Delete("test-v3.xml");
                Assert(back.Version==3 && back.Presets.Count==1 && back.Presets[0].Monitors[0].Width==3840 && back.Bindings.Any(b=>b.Action=="preset|p1"));
                File.WriteAllText(Storage.FilePath("test-v2.xml"),"<?xml version=\"1.0\"?><Settings><Version>2</Version><Games /></Settings>");
                var old=Storage.Load<Settings>("test-v2.xml"); Storage.Delete("test-v2.xml"); Assert(old!=null && old.Presets!=null && old.Presets.Count==0);
            });
            results.Add("RESULT: "+(results.Count-failed)+" passed, "+failed+" failed");
            File.WriteAllLines(String.IsNullOrEmpty(reportPath)?Storage.FilePath("self-test.txt"):reportPath,results.ToArray()); return failed==0?0:1;
        }
        static void Assert(bool condition) { if(!condition) throw new Exception("Assertion failed"); }
        static bool WaitFor(Func<bool> condition) { var deadline=DateTime.UtcNow.AddSeconds(2); while(!condition()) { if(DateTime.UtcNow>deadline) return false; Thread.Sleep(20); } return true; }
        static MonitorInfo Fake(string id,int number,int x,int y,int w,int h) { return new MonitorInfo {Id=id,Key=id,Name=id,Gdi="",Number=number,Active=true,Bounds=new System.Drawing.Rectangle(x,y,w,h)}; }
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
                // A preset saved from the current layout must bring back the same monitors at the same positions.
                Thread.Sleep(350); var before=Displays.List().Where(m=>m.Active&&!m.Bounds.IsEmpty).ToList();
                var saved=PresetLayout.Build(before,before.Select(m=>m.Id).ToList(),before.First(m=>m.Bounds.X==0&&m.Bounds.Y==0).Id,m=>m.Name);
                Displays.Only(before.Last()); Thread.Sleep(350); Assert(Displays.List().Count(m=>m.Active)==1);
                var now=Displays.List(); Displays.ApplyLayout(saved.Select(p=>new Placement{Key=now.First(m=>m.Id==p.Id).Key,X=p.X,Y=p.Y}).ToList()); Thread.Sleep(350);
                var after=Displays.List().Where(m=>m.Active&&!m.Bounds.IsEmpty).ToList();
                Assert(after.Count==before.Count && before.All(b=>after.Any(x=>x.Id==b.Id&&x.Bounds.Location==b.Bounds.Location)));
                Displays.Restore(original); Thread.Sleep(350);
                results.Add("PASS Display preset re-applies the saved monitors and positions");
                if(before.Count>1) {
                    // Making another monitor primary moves the desktop origin to it while keeping relative positions.
                    var other=before.First(m=>!(m.Bounds.X==0&&m.Bounds.Y==0));
                    var swap=PresetLayout.Build(before,before.Select(m=>m.Id).ToList(),other.Id,m=>m.Name);
                    now=Displays.List(); Displays.ApplyLayout(swap.Select(p=>new Placement{Key=now.First(m=>m.Id==p.Id).Key,X=p.X,Y=p.Y}).ToList()); Thread.Sleep(350);
                    var swapped=Displays.List().Where(m=>m.Active&&!m.Bounds.IsEmpty).ToList();
                    Assert(swapped.Count==before.Count && swapped.First(m=>m.Id==other.Id).Bounds.Location==System.Drawing.Point.Empty);
                    Assert(swap.All(p=>{ var b2=swapped.First(m=>m.Id==p.Id).Bounds; return b2.X==p.X&&b2.Y==p.Y; }));
                    Displays.Restore(original); Thread.Sleep(350);
                    Assert(Displays.List().Where(m=>m.Active&&!m.Bounds.IsEmpty).All(m=>before.Any(x=>x.Id==m.Id&&x.Bounds.Location==m.Bounds.Location)));
                    results.Add("PASS Display preset can make another monitor primary and the original returns");
                }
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
