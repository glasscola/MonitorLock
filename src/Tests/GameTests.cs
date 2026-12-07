using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace MonitorLock {
    // Mouse buttons, input thread, lock policy, game rules, trip and hook retry (v2, v4).
    internal static partial class SelfTests {
        static void GameTests(Action<string,Action> test) {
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
        }
    }
}
