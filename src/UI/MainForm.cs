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
    // Core of the main window: state, startup, shared helpers and shutdown. Feature areas live in MainForm.*.cs.
    internal sealed partial class MainForm:Form {
        sealed class Trip { public Native.Point Origin; public IntPtr Window; public string TargetId=""; public bool LeftOrigin; }
        Settings settings;
        readonly Hotkeys hotkeys=new Hotkeys();
        readonly Timer enforcement=new Timer(), refresh=new Timer();
        readonly uint ownPid=(uint)Process.GetCurrentProcess().Id;
        NotifyIcon tray;
        ToolStripMenuItem trayAddGame;
        MonitorMap map;
        Label status,detail,notice,selectionInfo,tripKey,recentApp;
        Button toggle,recentAdd,blockButton;
        ComboBox selector,tripTarget;
        CheckBox tripFocus;
        TextBox alias;
        FlowLayoutPanel shortcutRows,gameRows,presetRow;
        ToolStripMenuItem trayPresets,trayBlock;
        List<MonitorInfo> monitors=new List<MonitorInfo>();
        // Who wants the cursor locked. LockPolicy turns these into the single applied state.
        string manualId="", appliedId="", autoMonitorId="";
        LockSource appliedSource=LockSource.None;
        bool quitting, rebuilding, displayBusy, temporaryHeld, sessionLocked;
        Trip trip;
        IntPtr foregroundHandle=new IntPtr(-1);
        AppWindow foreground, lastExternal;
        string lastExternalName="";
        GameRule foregroundRule;
        uint pausedPid;
        readonly Dictionary<string,Native.Point> tripSpots=new Dictionary<string,Native.Point>();
        readonly Dictionary<string,Image> icons=new Dictionary<string,Image>(StringComparer.OrdinalIgnoreCase);
        readonly ToolTip tips=new ToolTip();
        Form confirmation;
        readonly System.Threading.EventWaitHandle showEvent;
        int ticks;
        public MainForm(System.Threading.EventWaitHandle showEvent) {
            this.showEvent=showEvent;
            settings=Storage.Load<Settings>("settings.xml")??Settings.Defaults();
            settings.Version=Settings.CurrentVersion;
            if(settings.Bindings==null) settings.Bindings=Settings.Defaults().Bindings;
            if(settings.Aliases==null) settings.Aliases=new List<Alias>();
            if(settings.Games==null) settings.Games=new List<GameRule>();
            settings.Games.RemoveAll(g=>g==null || String.IsNullOrEmpty(g.Exe));
            foreach(var g in settings.Games) { if(g.Monitor==null) g.Monitor=""; if(g.Path==null) g.Path=""; if(String.IsNullOrEmpty(g.Name)) g.Name=Path.GetFileNameWithoutExtension(g.Exe); }
            if(settings.TripTarget==null) settings.TripTarget="";
            if(settings.Presets==null) settings.Presets=new List<DisplayPreset>();
            if(settings.Blocked==null) settings.Blocked=new List<string>();
            settings.Blocked=settings.Blocked.Where(x=>!String.IsNullOrEmpty(x)).Distinct().ToList();
            settings.Presets.RemoveAll(p=>p==null || String.IsNullOrEmpty(p.Id) || p.Monitors==null || p.Monitors.Count==0);
            if(settings.Presets.Count>MaxPresets) settings.Presets.RemoveRange(MaxPresets,settings.Presets.Count-MaxPresets);
            // Reject corrupt/overlapping persisted bindings rather than executing ambiguous actions.
            var accepted=new List<Binding>();
            foreach(var b in settings.Bindings) {
                if(b==null || b.Action==null || b.Keys==null || accepted.Any(x=>x.Action==b.Action))continue;
                b.Keys=Hotkeys.Canonical(b.Keys);
                if(Hotkeys.Validate(b.Keys,b.Action,accepted)==null) accepted.Add(b);
            }
            settings.Bindings=accepted;
            foreach(var b in Settings.Defaults().Bindings) if(!settings.Bindings.Any(x=>x.Action==b.Action)) settings.Bindings.Add(new Binding(b.Action));
            Theme.SetupForm(this); Text="MonitorLock v5 · 모니터와 마우스 제어"; ClientSize=new Size(1000,850); MinimumSize=new Size(850,700); StartPosition=FormStartPosition.CenterScreen;
            BuildUI(); BuildTray();
            hotkeys.SetBindings(settings.Bindings);
            hotkeys.Fired=delegate(string action,bool pressed) { if(!IsDisposed&&IsHandleCreated) BeginInvoke((Action)delegate { if(!IsDisposed) RunAction(action,pressed); }); };
            Load+=delegate {
                StartHotkeys(true);
                Native.RegisterHotKey(Handle,0x4D4C,3|0x4000,19);
                RefreshMonitors(); BuildGames();
                enforcement.Start(); refresh.Start();
                Notice("준비되었습니다. 모니터를 선택하고 마우스를 잠그거나, 게임 자동 잠금을 등록하세요.");
            };
            enforcement.Interval=60; enforcement.Tick+=Enforce;
            refresh.Interval=250; refresh.Tick+=delegate {
                hotkeys.Reconcile();
                if(!hotkeys.Active && ticks%12==0) StartHotkeys(false);
                if(showEvent.WaitOne(0)) ShowMain();
                if(++ticks%12==0 && !displayBusy) { try { RefreshMonitors(); } catch(Exception e) { Storage.Log(e.Message); } }
            };
            SystemEvents.DisplaySettingsChanged+=OnDisplayChanged;
            SystemEvents.SessionSwitch+=OnSessionSwitch;
            FormClosing+=OnClosing;
            Resize+=delegate { if(WindowState==FormWindowState.Minimized) Hide(); };
            Theme.Finish(this);
        }
        string DisplayName(MonitorInfo m) { var a=settings.Aliases.FirstOrDefault(x=>x.Id==m.Id); return a==null||String.IsNullOrWhiteSpace(a.Name)?m.Name:a.Name; }
        string MonitorLabel(MonitorInfo m) { return m.Number+"번 · "+DisplayName(m)+(m.Active?"":" (표시 해제)"); }
        MonitorInfo Selected { get { return monitors.FirstOrDefault(m=>m.Id==settings.Selected); } }
        MonitorInfo Usable(string id) { return monitors.FirstOrDefault(x=>x.Id==id&&x.Active&&!x.Bounds.IsEmpty); }
        string GameName { get { return foregroundRule==null?"게임":foregroundRule.Name; } }
        bool AutoPaused { get { return foregroundRule!=null && foreground!=null && pausedPid!=0 && foreground.Pid==pausedPid; } }
        bool IsRegistered(string exe) { return settings.Games.Any(g=>String.Equals(g.Exe,exe,StringComparison.OrdinalIgnoreCase)); }
        Binding BindingFor(string action) { var b=settings.Bindings.FirstOrDefault(x=>x.Action==action); if(b==null) { b=new Binding(action); settings.Bindings.Add(b); } return b; }
        // Rows are rebuilt often (after every shortcut, game or preset change). The shared ToolTip keeps a reference to every
        // control it was given, and a button's ContextMenuStrip is not disposed with it, so both are released here first.
        void ClearRows(Control host) {
            foreach(Control c in host.Controls.Cast<Control>().ToArray()) { Forget(c); c.Dispose(); }
            host.Controls.Clear();
        }
        void Forget(Control c) {
            tips.SetToolTip(c,null);
            // The menu may be the one whose item is running right now (편집 / 삭제 rebuild the row), so it is disposed after the click finishes.
            if(c.ContextMenuStrip!=null) { var menu=c.ContextMenuStrip; c.ContextMenuStrip=null; if(IsHandleCreated) BeginInvoke((Action)menu.Dispose); else menu.Dispose(); }
            var picture=c as PictureBox; if(picture!=null) picture.Image=null; // icons are cached and shared
            foreach(Control child in c.Controls) Forget(child);
        }
        static void SetText(Control c,string text) { if(c.Text!=text) c.Text=text; }
        void Save() { try { Storage.Save("settings.xml",settings); } catch(Exception e) { Storage.Log(e.ToString()); Notice("설정을 저장하지 못했습니다. 폴더 쓰기 권한을 확인하세요."); } }
        void Notice(string text) { if(notice!=null)notice.Text=text; }
        void Toast(string text) { Notice(text); if(settings.Toasts&&tray!=null) { tray.BalloonTipTitle="MonitorLock"; tray.BalloonTipText=text; tray.ShowBalloonTip(1600); } }
        void Try(Action action) { try { action(); } catch(Exception e) { Error(e); } }
        // Without the keyboard hook the buttons, tray, auto lock and the fixed emergency key still work, so this is a notice, not a dialog.
        bool hotkeysWarned;
        void StartHotkeys(bool first) {
            if(hotkeys.Install(first?3:1)) {
                if(hotkeysWarned) { Notice("전역 단축키 감지를 다시 시작했습니다."); Storage.Log("Keyboard hook installed after retry."); }
                hotkeysWarned=false; return;
            }
            if(hotkeysWarned) return;
            hotkeysWarned=true; Storage.Log("Keyboard hook failed: Win32 error "+hotkeys.LastError);
            Notice("전역 단축키 감지를 시작하지 못했습니다(오류 "+hotkeys.LastError+"). 자동으로 다시 시도합니다. 버튼, 트레이, 긴급 해제 키는 그대로 동작합니다.");
            if(settings.Toasts && tray!=null) tray.ShowBalloonTip(4000,"MonitorLock","단축키 감지를 시작하지 못해 다시 시도하는 중입니다.",ToolTipIcon.Warning);
        }
        void Error(Exception e) { Storage.Log(e.ToString()); Notice(e.Message); MessageBox.Show(this,e.Message,"MonitorLock",MessageBoxButtons.OK,MessageBoxIcon.Information); }
        public void ShowMain() {
            var target=Usable(appliedId);
            if(target!=null) { var screen=Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==target.Gdi); if(screen!=null) Location=new Point(screen.WorkingArea.X+Math.Max(0,(screen.WorkingArea.Width-Width)/2),screen.WorkingArea.Y+Math.Max(0,(screen.WorkingArea.Height-Height)/2)); }
            Show(); WindowState=FormWindowState.Normal; Activate();
        }
        void OnDisplayChanged(object sender,EventArgs e) { if(!IsDisposed&&IsHandleCreated) BeginInvoke((Action)delegate { if(!IsDisposed&&!displayBusy) Try(RefreshMonitors); }); }
        void OnSessionSwitch(object sender,SessionSwitchEventArgs e) {
            if((e.Reason!=SessionSwitchReason.SessionLock&&e.Reason!=SessionSwitchReason.SessionUnlock) || !IsHandleCreated) return;
            BeginInvoke((Action)delegate {
                hotkeys.Reset();
                if(e.Reason==SessionSwitchReason.SessionLock) { sessionLocked=true; temporaryHeld=false; trip=null; manualId=""; ApplyPolicy(); Notice("Windows 잠금으로 마우스 잠금을 해제했습니다."); }
                else { sessionLocked=false; ForceForeground(); }
            });
        }
        protected override void WndProc(ref Message m) { if(m.Msg==0x312 && m.WParam.ToInt32()==0x4D4C) RunAction("emergency",true); base.WndProc(ref m); }
        void OnClosing(object sender,FormClosingEventArgs e) {
            if(!quitting&&e.CloseReason==CloseReason.UserClosing&&settings.CloseToTray) { e.Cancel=true; Hide(); Toast("트레이에서 실행 중입니다. 완전히 종료하려면 트레이 메뉴를 이용하세요."); return; }
            enforcement.Stop(); refresh.Stop(); temporaryHeld=false; trip=null; manualId="";
            if(appliedId.Length>0 || File.Exists(Storage.FilePath("cursor-owner.xml"))) Release();
            var pending=Storage.Load<DisplaySnapshot>("pending-display.xml");
            if(pending!=null) { try { Displays.Restore(pending); Storage.Delete("pending-display.xml"); } catch(Exception error) { Storage.Log(error.ToString()); } }
            Save(); Native.UnregisterHotKey(Handle,0x4D4C); hotkeys.Dispose(); tray.Visible=false; tray.Dispose();
            SystemEvents.DisplaySettingsChanged-=OnDisplayChanged; SystemEvents.SessionSwitch-=OnSessionSwitch;
        }
    }
}
