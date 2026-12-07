using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MonitorLock {
    // Actions run by buttons, tray items and hotkeys, including the secondary-screen trip.
    internal sealed partial class MainForm {
        void RunAction(string action,bool pressed) {
            if(action=="temporary") {
                temporaryHeld=pressed && !displayBusy;
                if(temporaryHeld && appliedId.Length>0) Notice("임시 이동 허용 중 · 키를 놓으면 다시 잠깁니다.");
                ApplyPolicy(); return;
            }
            if(displayBusy && action!="emergency" && action!="unlock") { Notice("화면 설정 확인을 먼저 완료하세요."); return; }
            Try(delegate {
                if(action=="emergency" || action=="unlock") {
                    manualId=""; trip=null;
                    if(action=="emergency") { temporaryHeld=false; if(settings.Blocked.Count>0) blockPaused=true; }
                    // A registered game in front would re-lock at once, so the request pauses it until the toggle key.
                    if(foregroundRule!=null && foreground!=null) pausedPid=foreground.Pid;
                    ApplyPolicy();
                    if(confirmation!=null) { confirmation.DialogResult=DialogResult.Cancel; confirmation.Close(); }
                    Toast(action=="emergency"?"긴급 해제: 마우스 잠금을 모두 풀었습니다."+(blockPaused&&settings.Blocked.Count>0?" 진입 금지도 잠시 껐습니다.":""):"마우스 잠금을 해제했습니다.");
                    return;
                }
                if(!pressed)return;
                if(action=="toggle") {
                    if(manualId.Length>0) { manualId=""; ApplyPolicy(); Toast("마우스 잠금을 해제했습니다."); }
                    else if(appliedSource==LockSource.Auto) { pausedPid=foreground.Pid; ApplyPolicy(); Toast(GameName+" 자동 잠금을 일시 중지했습니다."); }
                    else if(AutoPaused) { pausedPid=0; ApplyPolicy(); Toast(GameName+" 자동 잠금을 다시 켰습니다."); }
                    else if(Selected!=null) Lock(Selected.Id);
                }
                else if(action=="trip") { string problem=ToggleTrip(); if(problem!=null) Toast(problem); }
                else if(action=="current") { Native.Point p; Native.GetCursorPos(out p); var m=monitors.FirstOrDefault(x=>x.Active&&x.Bounds.Contains(p.X,p.Y)); if(m!=null) { SelectMonitor(m.Id); Lock(m.Id); } }
                else if(action=="only") { if(Selected!=null) ChangeDisplay(delegate { Displays.Only(Selected); }); }
                else if(action=="extend") ChangeDisplay(Displays.Extend);
                else if(action=="restore") { var snapshot=Storage.Load<DisplaySnapshot>("previous-display.xml"); if(snapshot==null) Notice("저장된 이전 화면 구성이 없습니다."); else ChangeDisplay(delegate { Displays.Restore(snapshot); }); }
                else if(action=="block") ToggleBlockPause();
                else if(action.StartsWith("block|")) ToggleBlock(action.Substring(6));
                else if(action.StartsWith("lock|")) Lock(action.Substring(5));
                else if(action.StartsWith("preset|")) ApplyPreset(action.Substring(7));
                else if(action.StartsWith("only|")) { string id=action.Substring(5); var m=monitors.FirstOrDefault(x=>x.Id==id); if(m==null) throw new InvalidOperationException("지정한 모니터가 연결되어 있지 않습니다."); ChangeDisplay(delegate { Displays.Only(m); }); }
            });
        }
        void Lock(string id) {
            var m=Usable(id);
            if(m==null) throw new InvalidOperationException("화면이 표시 중인 모니터를 선택하세요.");
            manualId=id; trip=null; ApplyPolicy();
            if(manualId!=id) throw new InvalidOperationException("마우스 잠금을 적용하지 못했습니다.");
            Toast(m.Number+"번 모니터에 마우스를 잠갔습니다.");
        }
        // Returns a problem to show as a notification: a dialog box would steal focus from the game.
        string ToggleTrip() {
            if(trip!=null) { ReturnTrip(); return null; }
            Native.Point cursor; Native.GetCursorPos(out cursor);
            var origin=monitors.FirstOrDefault(x=>x.Active&&x.Bounds.Contains(cursor.X,cursor.Y));
            var target=LockPolicy.TripTarget(monitors,settings.TripTarget,origin);
            if(target==null) {
                var preferred=Usable(settings.TripTarget);
                return preferred!=null&&origin!=null&&preferred.Id==origin.Id?"커서가 이미 "+preferred.Number+"번 화면에 있습니다.":"다녀올 보조 화면이 없습니다. 화면이 표시 중인 모니터가 2대 이상 필요합니다.";
            }
            trip=new Trip {Origin=cursor,Window=Native.GetForegroundWindow(),TargetId=target.Id};
            ApplyPolicy();
            Native.Point spot;
            if(!tripSpots.TryGetValue(target.Id,out spot) || !target.Bounds.Contains(spot.X,spot.Y)) spot=new Native.Point {X=target.Bounds.Left+target.Bounds.Width/2,Y=target.Bounds.Top+target.Bounds.Height/2};
            Native.SetCursorPos(spot.X,spot.Y);
            // Without a focus change, many games keep focus and pull the cursor back to the centre of their window.
            if(settings.TripFocus) { IntPtr there=WindowTools.TopLevelAt(spot.X,spot.Y); if(there!=IntPtr.Zero && there!=trip.Window) WindowTools.Activate(there); }
            Notice(target.Number+"번 화면으로 이동했습니다 · "+Hotkeys.Text(BindingFor("trip").Keys)+"를 다시 누르면 돌아갑니다.");
            return null;
        }
        void ReturnTrip() {
            var t=trip; trip=null;
            Native.Point now; Native.GetCursorPos(out now);
            var target=monitors.FirstOrDefault(m=>m.Id==t.TargetId);
            if(target!=null && target.Bounds.Contains(now.X,now.Y)) tripSpots[t.TargetId]=now;
            if(settings.TripFocus && t.Window!=IntPtr.Zero && Native.IsWindow(t.Window) && !WindowTools.Activate(t.Window)) Storage.Log("Trip return: could not activate the original window.");
            Native.SetCursorPos(t.Origin.X,t.Origin.Y);
            ForceForeground(); Enforce(null,EventArgs.Empty);
            Notice("원래 화면으로 돌아왔습니다.");
        }
    }
}
