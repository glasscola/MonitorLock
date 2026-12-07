using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MonitorLock {
    // No-entry monitors (v5): the cursor cannot move onto a blocked screen, but locks and the trip key still work.
    internal sealed partial class MainForm {
        // Emergency release and the on/off key pause blocking until it is switched on again (or the program restarts).
        bool blockPaused;
        bool IsBlocked(string id) { return settings.Blocked.Contains(id); }
        List<MonitorInfo> BlockedMonitors { get { return monitors.Where(m=>m.Active&&!m.Bounds.IsEmpty&&IsBlocked(m.Id)).ToList(); } }
        string BlockedNames { get { return String.Join(", ",BlockedMonitors.Select(m=>m.Number+"번").ToArray()); } }
        // True while the hook actually keeps the cursor out. A lock already confines the cursor, so blocking rests meanwhile.
        bool BarriersOn { get { return !blockPaused && appliedId.Length==0 && !displayBusy && !sessionLocked && BlockedMonitors.Count>0 && monitors.Any(m=>m.Active&&!m.Bounds.IsEmpty&&!IsBlocked(m.Id)); } }
        // Called after every policy decision. The hook only receives a new set when something changed.
        void UpdateBarriers() {
            if(!BarriersOn) { hotkeys.SetBarriers(null,null); return; }
            string exempt=trip!=null?trip.TargetId:"";
            var screens=monitors.Where(m=>m.Active&&!m.Bounds.IsEmpty).ToList();
            var blocked=screens.Where(m=>IsBlocked(m.Id)&&m.Id!=exempt).Select(m=>m.Bounds).ToList();
            var allowed=screens.Where(m=>!IsBlocked(m.Id)||m.Id==exempt).Select(m=>m.Bounds).ToList();
            hotkeys.SetBarriers(blocked,allowed);
            if(blocked.Count==0) return;
            // Safety net for moves the hook never sees (another program moved the cursor, or the screen was just blocked).
            Native.Point p; if(!Native.GetCursorPos(out p)) return;
            var here=new Point(p.X,p.Y);
            if(!blocked.Any(b=>b.Contains(here))) return;
            Native.Rect clip; if(Native.GetClipCursor(out clip)) { var c=Rectangle.FromLTRB(clip.Left,clip.Top,clip.Right,clip.Bottom); if(!allowed.Any(a=>a.IntersectsWith(c))) return; }
            var out_=Barrier.Nearest(here,allowed); Native.SetCursorPos(out_.X,out_.Y);
        }
        void ToggleBlock(string id) {
            var m=monitors.FirstOrDefault(x=>x.Id==id);
            if(m==null) throw new InvalidOperationException("지정한 모니터가 연결되어 있지 않습니다.");
            if(IsBlocked(id)) {
                settings.Blocked.Remove(id); Save(); BlockChanged();
                Toast(m.Number+"번 모니터 진입 금지를 해제했습니다."); return;
            }
            var screens=monitors.Where(x=>x.Active&&!x.Bounds.IsEmpty).ToList();
            if(m.Active && screens.All(x=>x.Id==id||IsBlocked(x.Id))) throw new InvalidOperationException("마우스가 갈 수 있는 화면이 하나는 남아 있어야 합니다.");
            settings.Blocked.Add(id); Save(); blockPaused=false; BlockChanged();
            string message=m.Number+"번 모니터를 진입 금지로 설정했습니다. 다른 화면에서 마우스가 넘어가지 않습니다.";
            string cut=CutOff();
            if(cut.Length>0) message+=" "+cut;
            if(!m.Active) message=m.Number+"번 모니터를 진입 금지로 설정했습니다. 화면이 다시 표시되면 적용됩니다.";
            Toast(message);
        }
        // Explains which screens the mouse can no longer reach, for example the right screen of three when the middle one is blocked.
        string CutOff() {
            var allowed=monitors.Where(x=>x.Active&&!x.Bounds.IsEmpty&&!IsBlocked(x.Id)).ToList();
            Native.Point p; Native.GetCursorPos(out p);
            var from=new Point(p.X,p.Y);
            if(!allowed.Any(a=>a.Bounds.Contains(from))) { var primary=allowed.FirstOrDefault(a=>a.Bounds.X==0&&a.Bounds.Y==0)??allowed.FirstOrDefault(); if(primary!=null) from=primary.Bounds.Location; }
            var lost=Barrier.Unreachable(allowed.Select(a=>a.Bounds).ToList(),from).Select(i=>allowed[i].Number+"번").ToArray();
            if(lost.Length==0) return "";
            return String.Join(", ",lost)+" 화면은 진입 금지 화면에 막혀 마우스로 갈 수 없습니다. 다녀오기 키로는 갈 수 있습니다.";
        }
        void ToggleBlockPause() {
            if(settings.Blocked.Count==0) { Notice("진입 금지로 설정한 모니터가 없습니다. 대상 모니터를 고르고 '진입 금지'를 누르세요."); return; }
            blockPaused=!blockPaused; BlockChanged();
            Toast(blockPaused?"진입 금지를 잠시 껐습니다. 다시 누르면 켜집니다.":"진입 금지를 다시 켰습니다: "+BlockedNames);
        }
        void BlockChanged() { UpdateBarriers(); UpdateState(); BuildSettings(); }
    }
}
