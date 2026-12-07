using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace MonitorLock {
    // Display preset layout rules and storage (v3).
    internal static partial class SelfTests {
        static void PresetTests(Action<string,Action> test) {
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
                Assert(back.Version==Settings.CurrentVersion && back.Presets.Count==1 && back.Presets[0].Monitors[0].Width==3840 && back.Bindings.Any(b=>b.Action=="preset|p1"));
                File.WriteAllText(Storage.FilePath("test-v2.xml"),"<?xml version=\"1.0\"?><Settings><Version>2</Version><Games /></Settings>");
                var old=Storage.Load<Settings>("test-v2.xml"); Storage.Delete("test-v2.xml"); Assert(old!=null && old.Presets!=null && old.Presets.Count==0);
            });
        }
    }
}
