using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace MonitorLock {
    // Real Windows checks (--system-test, --safety-probe): they move the cursor and switch displays, then restore them.
    internal static partial class SelfTests {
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
        // Moves the real cursor with SendInput, so the movement goes through the same low-level hook as a physical mouse.
        static void MoveTo(int x,int y) {
            var vs=SystemInformation.VirtualScreen;
            var input=new Native.Input {Type=0,Mouse=new Native.MouseInput {Dx=(int)Math.Round((x-vs.Left)*65535.0/(vs.Width-1)),Dy=(int)Math.Round((y-vs.Top)*65535.0/(vs.Height-1)),Flags=0x0001|0x8000|0x4000}};
            Native.SendInput(1,new[]{input},Marshal.SizeOf(typeof(Native.Input))); Thread.Sleep(120);
        }
        static string Describe(Native.Point p,MonitorInfo a,MonitorInfo b,int y) { return "cursor="+p.X+","+p.Y+" y="+y+" a="+a.Bounds+" b="+b.Bounds; }
        static Native.Point Cursor() { Native.Point p; Native.GetCursorPos(out p); return p; }
        // No-entry monitor (v5) on the real desktop: block a screen next to another one and push the cursor into it.
        static void NoEntryCheck(List<MonitorInfo> list,List<string> results) {
            var shown=list.Where(m=>m.Active&&!m.Bounds.IsEmpty).ToList();
            MonitorInfo a=null, b=null;
            foreach(var x in shown) foreach(var y in shown) if(x!=y && x.Bounds.Right==y.Bounds.Left && Math.Min(x.Bounds.Bottom,y.Bounds.Bottom)-Math.Max(x.Bounds.Top,y.Bounds.Top)>200) { a=x; b=y; }
            if(a==null) { results.Add("SKIP No-entry monitor: needs two screens side by side"); return; }
            int top=Math.Max(a.Bounds.Top,b.Bounds.Top), bottom=Math.Min(a.Bounds.Bottom,b.Bounds.Bottom), y0=top+(bottom-top)/2-40;
            var walls=new Hotkeys();
            try {
                Assert(walls.Install(),"input thread");
                walls.SetBarriers(new[]{b.Bounds},shown.Where(m=>m!=b).Select(m=>m.Bounds).ToList()); Assert(WaitFor(delegate { return walls.MouseHookActive; }),"mouse hook");
                // The cursor must never reach the blocked screen. The exact stop and slide positions are retried,
                // because someone moving the real mouse during the check shifts them without breaking the barrier.
                string miss=null;
                for(int attempt=0;attempt<3;attempt++) {
                    miss=null;
                    Native.SetCursorPos(a.Bounds.Right-40,y0);
                    MoveTo(b.Bounds.Left+300,y0); var stopped=Cursor();
                    Assert(!b.Bounds.Contains(stopped.X,stopped.Y),"entered blocked screen "+Describe(stopped,a,b,y0));
                    if(!(a.Bounds.Contains(stopped.X,stopped.Y) && stopped.X>=a.Bounds.Right-2 && Math.Abs(stopped.Y-y0)<=1)) { miss="stop at edge "+Describe(stopped,a,b,y0); continue; }
                    MoveTo(b.Bounds.Left+200,y0+60); var slid=Cursor();
                    Assert(!b.Bounds.Contains(slid.X,slid.Y),"entered blocked screen "+Describe(slid,a,b,y0+60));
                    if(!(a.Bounds.Contains(slid.X,slid.Y) && Math.Abs(slid.Y-(y0+60))<=1)) { miss="slide "+Describe(slid,a,b,y0+60); continue; }
                    MoveTo(a.Bounds.Left+200,y0); var back=Cursor();
                    if(!(a.Bounds.Contains(back.X,back.Y) && Math.Abs(back.X-(a.Bounds.Left+200))<=1)) { miss="move back "+Describe(back,a,b,y0); continue; }
                    break;
                }
                Assert(miss==null,miss);
                walls.SetBarriers(null,null); Assert(WaitFor(delegate { return !walls.MouseHookActive; }),"hook removed");
                Native.SetCursorPos(a.Bounds.Right-40,y0); MoveTo(b.Bounds.Left+300,y0); var free=Cursor();
                for(int attempt=1;attempt<3 && !b.Bounds.Contains(free.X,free.Y);attempt++) { Native.SetCursorPos(a.Bounds.Right-40,y0); MoveTo(b.Bounds.Left+300,y0); free=Cursor(); }
                Assert(b.Bounds.Contains(free.X,free.Y),"enter after clearing "+Describe(free,a,b,y0));
            } finally { walls.Dispose(); }
            results.Add("PASS No-entry monitor stops real mouse input at the edge, slides along it, and frees the screen when cleared");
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
                NoEntryCheck(list,results);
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
