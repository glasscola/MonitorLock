using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MonitorLock {
    // Serializable opaque native buffers preserve all timing/rotation data for rollback.
    public class DisplaySnapshot { public byte[] Paths; public byte[] Modes; public int PathCount, ModeCount; }
    internal class MonitorInfo {
        public string Id, Name, Gdi, Key;
        public int Number;
        public bool Active;
        public Rectangle Bounds;
        public Native.Path Path;
        public string Label { get { return Number+"번 · "+Name; } }
    }
    internal static class Displays {
        public static void Query(uint flags, out Native.Path[] paths, out Native.Mode[] modes) {
            for(int attempt=0;attempt<5;attempt++) {
                uint pc,mc; Check(Native.GetDisplayConfigBufferSizes(flags,out pc,out mc));
                paths=new Native.Path[pc]; modes=new Native.Mode[mc];
                int result=Native.QueryDisplayConfig(flags,ref pc,paths,ref mc,modes,IntPtr.Zero);
                if(result==122) continue;
                Check(result); Array.Resize(ref paths,(int)pc); Array.Resize(ref modes,(int)mc); return;
            }
            throw new InvalidOperationException("모니터 연결이 변경 중입니다. 잠시 후 다시 시도하세요.");
        }
        public static string TargetKey(Native.Path p) { return p.Target.Adapter+":"+p.Target.Id; }
        public static List<MonitorInfo> List() {
            Native.Path[] paths; Native.Mode[] modes; Query(1,out paths,out modes);
            var list=new List<MonitorInfo>();
            foreach(var p in paths) {
                if(p.Target.Available==0 || list.Any(m=>m.Key==TargetKey(p))) continue;
                var tn=new Native.TargetName(); tn.Header.Type=2; tn.Header.Size=(uint)Marshal.SizeOf(tn); tn.Header.Adapter=p.Target.Adapter; tn.Header.Id=p.Target.Id;
                Native.GetTargetName(ref tn);
                var sn=new Native.SourceName(); sn.Header.Type=1; sn.Header.Size=(uint)Marshal.SizeOf(sn); sn.Header.Adapter=p.Source.Adapter; sn.Header.Id=p.Source.Id;
                Native.GetSourceName(ref sn);
                string gdi=sn.Gdi??"";
                bool active=(p.Flags&1)!=0;
                Rectangle bounds=Rectangle.Empty;
                if(active && p.Source.ModeIndex<modes.Length) {
                    var mode=modes[p.Source.ModeIndex];
                    if(mode.Type==1) bounds=new Rectangle(mode.X,mode.Y,(int)mode.Width,(int)mode.Height);
                }
                int number; if(!Int32.TryParse(new string(gdi.Where(Char.IsDigit).ToArray()),out number)) number=list.Count+1;
                list.Add(new MonitorInfo { Id=String.IsNullOrEmpty(tn.DevicePath)?TargetKey(p):tn.DevicePath, Key=TargetKey(p), Name=String.IsNullOrEmpty(tn.Friendly)?"디스플레이":tn.Friendly, Gdi=gdi, Number=number, Active=active, Bounds=bounds, Path=p });
            }
            // GDI source numbers can be shared by inactive paths. Keep labels unambiguous.
            list=list.OrderBy(m=>m.Number).ThenBy(m=>m.Id).ToList();
            var used=new HashSet<int>();
            foreach(var m in list) { int n=m.Number; while(used.Contains(n)) n++; m.Number=n; used.Add(n); }
            return list;
        }
        public static DisplaySnapshot Capture() {
            Native.Path[] paths; Native.Mode[] modes; Query(2,out paths,out modes);
            return new DisplaySnapshot { Paths=Pack(paths), Modes=Pack(modes), PathCount=paths.Length, ModeCount=modes.Length };
        }
        public static void Restore(DisplaySnapshot s) {
            if(s==null || s.PathCount<1 || s.PathCount>128 || s.ModeCount>1024) throw new InvalidOperationException("복원할 화면 구성이 없습니다.");
            var paths=Unpack<Native.Path>(s.Paths,s.PathCount); var modes=Unpack<Native.Mode>(s.Modes,s.ModeCount);
            int result=Native.SetDisplayConfig((uint)paths.Length,paths,(uint)modes.Length,modes,0x20|0x80);
            if(result!=0) result=Native.SetDisplayConfig((uint)paths.Length,paths,(uint)modes.Length,modes,0x20|0x80|0x400);
            Check(result);
        }
        public static void Only(MonitorInfo monitor) {
            Native.Path[] paths; Native.Mode[] modes; Query(1,out paths,out modes);
            var matches=paths.Where(candidate=>TargetKey(candidate)==monitor.Key && candidate.Target.Available!=0).ToArray();
            if(matches.Length==0) throw new InvalidOperationException("선택한 모니터가 연결되어 있지 않습니다.");
            var p=matches[0];
            // Retain exact mode for an active display. Windows selects a compatible mode for inactive displays.
            if((p.Flags&1)!=0 && p.Source.ModeIndex<modes.Length) {
                var m=modes[p.Source.ModeIndex]; m.X=0; m.Y=0; modes[p.Source.ModeIndex]=m;
            } else {
                p.Source.ModeIndex=UInt32.MaxValue; p.Target.ModeIndex=UInt32.MaxValue;
                p.Target.Refresh=new Native.Rational(); p.Target.Scanline=0;
            }
            p.Flags=1;
            Check(Native.SetDisplayConfig(1,new[]{p},(uint)modes.Length,modes,0x20|0x80|0x400));
        }
        // Turns on exactly the given monitors, then moves them to the given positions.
        // Activation and positioning are separate calls: Windows picks modes for newly enabled monitors first.
        public static void ApplyLayout(IList<Placement> layout) {
            if(layout==null || layout.Count==0) throw new InvalidOperationException("적용할 모니터가 없습니다.");
            Native.Path[] paths; Native.Mode[] modes; Query(1,out paths,out modes);
            Func<Native.Path,string> source=p=>p.Source.Adapter+":"+p.Source.Id;
            var chosen=new List<Native.Path>(); var used=new HashSet<string>(); var kept=new List<KeyValuePair<uint,Placement>>();
            // Monitors that are already on keep their source and exact mode, so they are claimed first.
            foreach(var place in layout.OrderByDescending(pl=>paths.Any(p=>TargetKey(p)==pl.Key && (p.Flags&1)!=0))) {
                var candidates=paths.Where(p=>TargetKey(p)==place.Key && p.Target.Available!=0).ToList();
                if(candidates.Count==0) throw new InvalidOperationException("즐겨찾기에 있는 모니터가 연결되어 있지 않습니다.");
                var current=candidates.Where(p=>(p.Flags&1)!=0 && !used.Contains(source(p))).ToList();
                Native.Path pick;
                if(current.Count>0) { pick=current[0]; if(pick.Source.ModeIndex<modes.Length) kept.Add(new KeyValuePair<uint,Placement>(pick.Source.ModeIndex,place)); }
                else {
                    var free=candidates.Where(p=>!used.Contains(source(p))).ToList();
                    if(free.Count==0) throw new InvalidOperationException("그래픽 카드의 출력 수가 부족해 이 구성을 켤 수 없습니다.");
                    pick=free[0];
                    pick.Source.ModeIndex=UInt32.MaxValue; pick.Target.ModeIndex=UInt32.MaxValue;
                    pick.Target.Refresh=new Native.Rational(); pick.Target.Scanline=0;
                }
                pick.Flags=1; used.Add(source(pick)); chosen.Add(pick);
            }
            // Monitors that stay on move to their target positions now, shifted so one of them is the primary at (0,0).
            if(kept.Count>0) {
                var anchor=kept.Any(k=>k.Value.X==0 && k.Value.Y==0)?new Point(0,0):new Point(kept[0].Value.X,kept[0].Value.Y);
                foreach(var k in kept) { var m=modes[k.Key]; m.X=k.Value.X-anchor.X; m.Y=k.Value.Y-anchor.Y; modes[k.Key]=m; }
            }
            Check(Native.SetDisplayConfig((uint)chosen.Count,chosen.ToArray(),(uint)modes.Length,modes,0x20|0x80|0x400));
            if(Position(layout)) return;
            // Saved positions no longer fit (for example the resolution changed): place side by side instead.
            Query(2,out paths,out modes);
            var sizes=new Dictionary<string,Size>();
            foreach(var p in paths) if(p.Source.ModeIndex<modes.Length && modes[p.Source.ModeIndex].Type==1) sizes[TargetKey(p)]=new Size((int)modes[p.Source.ModeIndex].Width,(int)modes[p.Source.ModeIndex].Height);
            var primary=layout.FirstOrDefault(pl=>pl.X==0 && pl.Y==0)??layout[0];
            if(!Position(PresetLayout.Compact(layout,sizes,primary.Key))) Storage.Log("Preset: Windows kept its own arrangement.");
        }
        static bool Position(IList<Placement> layout) {
            Native.Path[] paths; Native.Mode[] modes; Query(2,out paths,out modes);
            bool changed=false;
            foreach(var p in paths) {
                var place=layout.FirstOrDefault(pl=>pl.Key==TargetKey(p));
                if(place==null || p.Source.ModeIndex>=modes.Length || modes[p.Source.ModeIndex].Type!=1) continue;
                var m=modes[p.Source.ModeIndex];
                if(m.X!=place.X || m.Y!=place.Y) { m.X=place.X; m.Y=place.Y; modes[p.Source.ModeIndex]=m; changed=true; }
            }
            if(!changed) return true;
            int result=Native.SetDisplayConfig((uint)paths.Length,paths,(uint)modes.Length,modes,0x20|0x80|0x400);
            if(result!=0) Storage.Log("Preset positions rejected: "+result);
            return result==0;
        }
        public static void Extend() { Check(Native.SetDisplayConfig(0,null,0,null,0x4|0x80)); }
        public static void Check(int code) { if(code!=0) throw new Win32Exception(code,"화면 설정을 변경하지 못했습니다. Windows 오류 "+code+". "+new Win32Exception(code).Message); }
        static byte[] Pack<T>(T[] values) where T:struct {
            int size=Marshal.SizeOf(typeof(T)); byte[] bytes=new byte[size*values.Length]; IntPtr ptr=Marshal.AllocHGlobal(size);
            try { for(int i=0;i<values.Length;i++) { Marshal.StructureToPtr(values[i],ptr,false); Marshal.Copy(ptr,bytes,i*size,size); } } finally { Marshal.FreeHGlobal(ptr); }
            return bytes;
        }
        static T[] Unpack<T>(byte[] bytes,int count) where T:struct {
            int size=Marshal.SizeOf(typeof(T)); if(bytes==null || bytes.Length!=count*size) throw new InvalidOperationException("화면 복원 데이터가 손상되었습니다.");
            var result=new T[count]; IntPtr ptr=Marshal.AllocHGlobal(size);
            try { for(int i=0;i<count;i++) { Marshal.Copy(bytes,i*size,ptr,size); result[i]=(T)Marshal.PtrToStructure(ptr,typeof(T)); } } finally { Marshal.FreeHGlobal(ptr); }
            return result;
        }
    }
}
