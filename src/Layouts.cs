using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MonitorLock {
    // A monitor and the desktop position it should get when a layout is applied.
    internal sealed class Placement { public string Key=""; public int X, Y; }
    // Pure layout rules for display presets, kept apart from Windows calls so the self test covers them.
    internal static class PresetLayout {
        public const int UnknownWidth=1920;
        // Active monitors keep their current position. Monitors that are off now are placed to the right.
        // Everything is shifted so the primary monitor sits at the desktop origin (0,0).
        public static List<PresetMonitor> Build(IEnumerable<MonitorInfo> monitors,ICollection<string> chosen,string primaryId,Func<MonitorInfo,string> name) {
            var picked=monitors.Where(m=>chosen.Contains(m.Id)).OrderBy(m=>m.Number).ToList();
            if(picked.Count==0) throw new InvalidOperationException("켤 모니터를 하나 이상 고르세요.");
            var result=new List<PresetMonitor>();
            var placed=picked.Where(m=>m.Active && !m.Bounds.IsEmpty).ToList();
            foreach(var m in placed) result.Add(new PresetMonitor {Id=m.Id,Name=name(m),X=m.Bounds.X,Y=m.Bounds.Y,Width=m.Bounds.Width,Height=m.Bounds.Height});
            int right=placed.Count==0?0:placed.Max(m=>m.Bounds.Right), top=placed.Count==0?0:placed.Min(m=>m.Bounds.Y);
            foreach(var m in picked.Except(placed)) { result.Add(new PresetMonitor {Id=m.Id,Name=name(m),X=right,Y=top}); right+=UnknownWidth; }
            var primary=result.FirstOrDefault(p=>p.Id==primaryId)??result[0];
            int dx=primary.X, dy=primary.Y;
            foreach(var p in result) { p.X-=dx; p.Y-=dy; }
            return result;
        }
        public static PresetMonitor Primary(DisplayPreset preset) { return preset.Monitors.FirstOrDefault(m=>m.X==0 && m.Y==0)??preset.Monitors.FirstOrDefault(); }
        // The monitors of a preset that are not connected right now, or an empty list.
        public static List<PresetMonitor> Missing(DisplayPreset preset,IEnumerable<MonitorInfo> monitors) {
            var connected=new HashSet<string>(monitors.Select(m=>m.Id));
            return preset.Monitors.Where(p=>!connected.Contains(p.Id)).ToList();
        }
        // True when exactly the preset's monitors are on, at the preset's positions relative to its primary.
        public static bool Matches(DisplayPreset preset,IEnumerable<MonitorInfo> monitors) {
            var active=monitors.Where(m=>m.Active && !m.Bounds.IsEmpty).ToList();
            if(active.Count!=preset.Monitors.Count || preset.Monitors.Any(p=>!active.Any(m=>m.Id==p.Id))) return false;
            var primary=Primary(preset); var origin=active.First(m=>m.Id==primary.Id).Bounds.Location;
            return preset.Monitors.All(p=>{ var b=active.First(m=>m.Id==p.Id).Bounds; return b.X-origin.X==p.X && b.Y-origin.Y==p.Y; });
        }
        // Fallback when Windows rejects the saved positions (for example after a resolution change):
        // side by side in the saved left-to-right order, tops aligned, primary at the origin.
        public static List<Placement> Compact(IList<Placement> wanted,IDictionary<string,Size> sizes,string primaryKey) {
            var ordered=wanted.OrderBy(p=>p.X).ThenBy(p=>p.Y).ToList();
            var result=new List<Placement>(); int x=0;
            foreach(var p in ordered) { result.Add(new Placement {Key=p.Key,X=x,Y=0}); Size s; x+=sizes.TryGetValue(p.Key,out s)&&s.Width>0?s.Width:UnknownWidth; }
            var primary=result.FirstOrDefault(p=>p.Key==primaryKey)??result[0]; int dx=primary.X;
            foreach(var p in result) p.X-=dx;
            return result;
        }
        public static string Summary(DisplayPreset preset,IEnumerable<MonitorInfo> monitors) {
            var list=monitors.ToList(); var primary=Primary(preset);
            var parts=preset.Monitors.OrderBy(p=>p.X).ThenBy(p=>p.Y).Select(p=>{ var m=list.FirstOrDefault(x=>x.Id==p.Id); return (m==null?p.Name+"(연결 안 됨)":m.Number+"번")+(p==primary&&preset.Monitors.Count>1?"(주)":""); });
            return String.Join(" + ",parts.ToArray());
        }
    }
}
