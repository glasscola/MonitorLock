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
    // Cursor policy: foreground tracking, lock decision, clip application and display changes.
    internal sealed partial class MainForm {
        void Enforce(object sender,EventArgs e) { TrackForeground(); ApplyPolicy(); }
        void TrackForeground() {
            IntPtr window=Native.GetForegroundWindow();
            if(window!=foregroundHandle) {
                foregroundHandle=window;
                var w=WindowTools.Describe(window);
                bool external=w!=null && w.Pid!=ownPid;
                foreground=external?w:null;
                foregroundRule=external?LockPolicy.Match(settings.Games,w.Exe):null;
                if(external && !WindowTools.IsShell(w) && (lastExternal==null || lastExternal.Pid!=w.Pid || lastExternal.Exe!=w.Exe)) {
                    lastExternal=w; lastExternalName=WindowTools.RuleName(w); UpdateRecent();
                }
                if(trip!=null) {
                    if(window!=trip.Window) trip.LeftOrigin=true;
                    // Returning to the game by Alt+Tab or a click also finishes the trip, so the lock never stays off by accident.
                    else if(trip.LeftOrigin) { trip=null; Notice("게임 창으로 돌아와 다녀오기를 마쳤습니다."); }
                }
            }
            autoMonitorId="";
            if(foregroundRule!=null && foreground!=null) {
                var fixedMonitor=Usable(foregroundRule.Monitor);
                if(fixedMonitor!=null) autoMonitorId=fixedMonitor.Id;
                else {
                    Native.Rect r;
                    if(!Native.IsIconic(foregroundHandle) && Native.GetWindowRect(foregroundHandle,out r)) {
                        var m=LockPolicy.MonitorFor(monitors,Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom));
                        if(m!=null) autoMonitorId=m.Id;
                    }
                }
            }
        }
        void ApplyPolicy() {
            var source=LockPolicy.Decide(displayBusy||sessionLocked,trip!=null||temporaryHeld,manualId.Length>0,autoMonitorId.Length>0,AutoPaused);
            var target=source==LockSource.Manual?Usable(manualId):source==LockSource.Auto?Usable(autoMonitorId):null;
            if(source==LockSource.Manual && target==null) { manualId=""; source=LockSource.None; Notice("잠근 모니터를 사용할 수 없어 잠금을 해제했습니다."); }
            if(target!=null) {
                if(appliedId.Length==0) { try { Storage.Save("cursor-owner.xml",new Alias {Id=target.Id}); } catch(Exception e) { Storage.Log("Cursor marker: "+e.Message); } }
                var rect=new Native.Rect(target.Bounds);
                if(Native.ClipCursor(ref rect)) { appliedId=target.Id; appliedSource=source; }
                else {
                    Release();
                    // Manual locks report the failure. Auto locks retry quietly (for example behind a UAC prompt).
                    if(source==LockSource.Manual) { manualId=""; Notice("현재 데스크톱에 잠금을 적용할 수 없어 해제했습니다."); }
                }
            } else if(appliedId.Length>0) Release();
            UpdateBarriers();
            UpdateState();
        }
        // Only release a clip MonitorLock applied, so a game's own cursor clipping is left alone.
        void Release() { Native.ReleaseCursor(IntPtr.Zero); appliedId=""; appliedSource=LockSource.None; Storage.Delete("cursor-owner.xml"); }
        void ChangeDisplay(Action change) {
            if(displayBusy)return;
            var before=Displays.Capture();
            Storage.Save("pending-display.xml",before);
            displayBusy=true; temporaryHeld=false; trip=null; manualId=""; ApplyPolicy();
            try {
                change();
                Native.ReleaseCursor(IntPtr.Zero);
                // Keep the confirmation and controls on a screen that remains enabled.
                var active=Displays.List().FirstOrDefault(m=>m.Active&&!m.Bounds.IsEmpty);
                if(active!=null) Location=new Point(active.Bounds.Left+Math.Max(0,(active.Bounds.Width-Width)/2),active.Bounds.Top+Math.Max(0,(active.Bounds.Height-Height)/2));
                using(var confirm=new ConfirmDisplay()) {
                    if(active!=null) { confirm.StartPosition=FormStartPosition.Manual; confirm.Location=new Point(active.Bounds.X+Math.Max(0,(active.Bounds.Width-confirm.Width)/2),active.Bounds.Y+Math.Max(0,(active.Bounds.Height-confirm.Height)/2)); }
                    confirmation=confirm;
                    if(confirm.ShowDialog()==DialogResult.OK) { Storage.Save("previous-display.xml",before); Storage.Delete("pending-display.xml"); Notice("화면 설정을 적용했습니다."); }
                    else { Displays.Restore(before); Native.ReleaseCursor(IntPtr.Zero); Storage.Delete("pending-display.xml"); Notice("이전 화면 구성으로 되돌렸습니다."); }
                }
            } catch {
                try { Displays.Restore(before); Native.ReleaseCursor(IntPtr.Zero); Storage.Delete("pending-display.xml"); } catch(Exception rollback) { Storage.Log("Rollback: "+rollback); Notice("복원 실패: Windows 디스플레이 설정에서 화면을 복구하세요."); }
                throw;
            } finally { confirmation=null; displayBusy=false; RefreshMonitors(); }
        }
    }
}
