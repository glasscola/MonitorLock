using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace MonitorLock {
    // No-entry monitor rules (v5), checked on straight and L-shaped three-monitor layouts without real hardware.
    internal static partial class SelfTests {
        static Rectangle R(int x,int y,int w,int h) { return new Rectangle(x,y,w,h); }
        static void BarrierTests(Action<string,Action> test) {
            // Straight: 1 | 2 | 3, all 1920x1080.
            var s1=R(0,0,1920,1080); var s2=R(1920,0,1920,1080); var s3=R(3840,0,1920,1080);
            // L shape: 1 | 2 on top, 3 under 2.
            var l1=R(0,0,1920,1080); var l2=R(1920,0,1920,1080); var l3=R(1920,1080,1920,1080);
            test("No-entry: straight layout stops the cursor at the edge of a blocked middle screen",delegate {
                var blocked=new[]{s2}; var allowed=new[]{s1,s3};
                Assert(Barrier.Resolve(new Point(1900,500),new Point(1950,500),blocked,allowed)==new Point(1919,500));
                Assert(Barrier.Resolve(new Point(3860,500),new Point(3800,520),blocked,allowed)==new Point(3840,520));
                Assert(Barrier.Resolve(new Point(100,100),new Point(150,120),blocked,allowed)==new Point(150,120));
            });
            test("No-entry: diagonal moves slide along the blocked edge",delegate {
                var blocked=new[]{s2}; var allowed=new[]{s1,s3};
                var p=Barrier.Resolve(new Point(1915,500),new Point(1960,560),blocked,allowed);
                Assert(p==new Point(1919,560));
                Assert(Barrier.Resolve(new Point(1919,1075),new Point(1940,1100),blocked,allowed)==new Point(1919,1079));
            });
            test("No-entry: straight layout reports the screen cut off behind a blocked middle",delegate {
                var allowed=new List<Rectangle>{s1,s3};
                Assert(Barrier.Unreachable(allowed,new Point(10,10)).SequenceEqual(new[]{1}));
                Assert(Barrier.Unreachable(allowed,new Point(4000,10)).SequenceEqual(new[]{0}));
                Assert(Barrier.Unreachable(new List<Rectangle>{s1,s2},new Point(10,10)).Count==0);
            });
            test("No-entry: L layout blocks the corner screen and keeps the others connected",delegate {
                var blocked=new[]{l3}; var allowed=new[]{l1,l2};
                Assert(Barrier.Resolve(new Point(2500,1070),new Point(2500,1100),blocked,allowed)==new Point(2500,1079));
                Assert(Barrier.Resolve(new Point(2500,1075),new Point(2530,1095),blocked,allowed)==new Point(2530,1079));
                Assert(Barrier.Resolve(new Point(1925,1075),new Point(1900,1095),blocked,allowed)==new Point(1900,1075));
                Assert(Barrier.Unreachable(allowed,new Point(10,10)).Count==0);
            });
            test("No-entry: L layout with the top-right screen blocked separates screens that only share a corner",delegate {
                var blocked=new[]{l2}; var allowed=new List<Rectangle>{l1,l3};
                Assert(Barrier.Resolve(new Point(1910,500),new Point(1930,500),blocked,allowed)==new Point(1919,500));
                Assert(Barrier.Unreachable(allowed,new Point(10,10)).SequenceEqual(new[]{1}));
            });
            test("No-entry: a cursor already inside a blocked screen is moved to the nearest allowed screen",delegate {
                var blocked=new[]{s2}; var allowed=new[]{s1,s3};
                Assert(Barrier.Resolve(new Point(2000,500),new Point(2005,500),blocked,allowed)==new Point(1919,500));
                Assert(Barrier.Resolve(new Point(3700,500),new Point(3705,500),blocked,allowed)==new Point(3840,500));
                Assert(Barrier.Nearest(new Point(2600,300),new[]{s1,s3})==new Point(1919,300));
            });
            test("No-entry: moves off the desktop edge slide and nothing changes without blocked screens",delegate {
                var blocked=new[]{s2}; var allowed=new[]{s1,s3};
                Assert(Barrier.Resolve(new Point(500,2),new Point(520,-6),blocked,allowed)==new Point(520,0));
                Assert(Barrier.Resolve(new Point(1900,500),new Point(1950,500),new Rectangle[0],allowed)==new Point(1950,500));
                Assert(Barrier.Resolve(new Point(1900,500),new Point(1950,500),blocked,new Rectangle[0])==new Point(1950,500));
                Assert(Barrier.Resolve(new Point(-5000,-5000),new Point(1950,500),blocked,allowed)==new Point(1950,500));
            });
            test("No-entry: the input thread hooks the mouse only while a screen is blocked",delegate {
                var h=new Hotkeys();
                try {
                    Assert(h.Install()); Assert(!h.MouseHookActive);
                    h.SetBarriers(new[]{s2},new[]{s1}); Assert(h.BarriersActive && WaitFor(delegate { return h.MouseHookActive; }));
                    h.SetBarriers(new[]{s2},new Rectangle[0]); Assert(!h.BarriersActive && WaitFor(delegate { return !h.MouseHookActive; }));
                    h.SetBarriers(new[]{s2},new[]{s1}); Assert(WaitFor(delegate { return h.MouseHookActive; }));
                    h.SetBarriers(null,null); Assert(WaitFor(delegate { return !h.MouseHookActive; }));
                } finally { h.Dispose(); }
            });
            test("No-entry monitors survive saving and v4 settings load without them",delegate {
                var s=Settings.Defaults(); s.Blocked.Add("monitor-2");
                Storage.Save("test-v5.xml",s); var back=Storage.Load<Settings>("test-v5.xml"); Storage.Delete("test-v5.xml");
                Assert(back.Version==Settings.CurrentVersion && back.Blocked.SequenceEqual(new[]{"monitor-2"}) && back.Bindings.Any(b=>b.Action=="block"));
                File.WriteAllText(Storage.FilePath("test-v4.xml"),"<?xml version=\"1.0\"?><Settings><Version>3</Version><Presets /></Settings>");
                var old=Storage.Load<Settings>("test-v4.xml"); Storage.Delete("test-v4.xml"); Assert(old!=null && old.Blocked!=null && old.Blocked.Count==0);
            });
            test("SendInput structure matches Windows ABI",delegate { Assert(System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.Input))==(IntPtr.Size==8?40:28)); });
        }
    }
}
