using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MonitorLock {
    internal sealed class MainForm:Form {
        Settings settings;
        readonly Hotkeys hotkeys=new Hotkeys();
        readonly Timer enforcement=new Timer(), refresh=new Timer();
        NotifyIcon tray;
        MonitorMap map;
        Label status,detail,notice,selectionInfo;
        Button toggle;
        ComboBox selector;
        TextBox alias;
        FlowLayoutPanel shortcutRows;
        List<MonitorInfo> monitors=new List<MonitorInfo>();
        string lockedId="", temporaryId="";
        bool quitting, rebuilding, displayBusy;
        Form confirmation;
        readonly System.Threading.EventWaitHandle showEvent;
        int ticks;
        public MainForm(System.Threading.EventWaitHandle showEvent) {
            this.showEvent=showEvent;
            settings=Storage.Load<Settings>("settings.xml")??Settings.Defaults();
            if(settings.Bindings==null) settings.Bindings=Settings.Defaults().Bindings;
            if(settings.Aliases==null) settings.Aliases=new List<Alias>();
            // Reject corrupt/overlapping persisted bindings rather than executing ambiguous actions.
            var accepted=new List<Binding>();
            foreach(var b in settings.Bindings) {
                if(b==null || b.Action==null || b.Keys==null || accepted.Any(x=>x.Action==b.Action))continue;
                b.Keys=Hotkeys.Canonical(b.Keys);
                if(Hotkeys.Validate(b.Keys,b.Action,accepted)==null) accepted.Add(b);
            }
            settings.Bindings=accepted;
            foreach(var b in Settings.Defaults().Bindings) if(!settings.Bindings.Any(x=>x.Action==b.Action)) settings.Bindings.Add(new Binding(b.Action));
            Theme.SetupForm(this); Text="MonitorLock · 모니터와 마우스 제어"; ClientSize=new Size(1000,860); MinimumSize=new Size(850,700); StartPosition=FormStartPosition.CenterScreen;
            BuildUI(); BuildTray();
            hotkeys.Bindings=settings.Bindings;
            hotkeys.Fired=delegate(string action,bool pressed) { if(!IsDisposed&&IsHandleCreated) BeginInvoke((Action)delegate { if(!IsDisposed) RunAction(action,pressed); }); };
            Load+=delegate {
                try { hotkeys.Install(); } catch(Exception e) { Error(e); }
                Native.RegisterHotKey(Handle,0x4D4C,3|0x4000,19);
                RefreshMonitors();
                enforcement.Start(); refresh.Start();
                Notice("준비되었습니다. 모니터를 선택하고 마우스를 잠그세요.");
            };
            enforcement.Interval=60; enforcement.Tick+=Enforce;
            refresh.Interval=250; refresh.Tick+=delegate {
                hotkeys.Reconcile();
                if(showEvent.WaitOne(0)) ShowMain();
                if(++ticks%12==0 && !displayBusy) { try { RefreshMonitors(); } catch(Exception e) { Storage.Log(e.Message); } }
            };
            SystemEvents.DisplaySettingsChanged+=OnDisplayChanged;
            SystemEvents.SessionSwitch+=OnSessionSwitch;
            FormClosing+=OnClosing;
            Resize+=delegate { if(WindowState==FormWindowState.Minimized) Hide(); };
        }
        void BuildUI() {
            var header=new Panel {Dock=DockStyle.Top,Height=120,Padding=new Padding(26,20,26,12)};
            var title=Theme.Label("MonitorLock",25,Theme.Text); title.Font=Theme.Font(25,FontStyle.Bold); title.Location=new Point(26,15); header.Controls.Add(title);
            var tagline=Theme.Label("게임에 집중하세요. 마우스는 선택한 화면 안에.",10,Theme.Muted); tagline.Location=new Point(29,78); header.Controls.Add(tagline);
            var version=Theme.Label("WINDOWS 10 / 11   ·   v1.0",9,Theme.Muted); version.Location=new Point(700,35); header.Controls.Add(version);
            header.Resize+=delegate { version.Left=header.ClientSize.Width-version.Width-26; };
            var tabs=new TabControl {Dock=DockStyle.Fill,Padding=new Point(22,10),Font=Theme.Font(10,FontStyle.Bold)};
            var control=new TabPage("컨트롤") {BackColor=Theme.Background,Padding=new Padding(18)};
            var shortcuts=new TabPage("단축키 · 설정") {BackColor=Theme.Background,Padding=new Padding(18)};
            tabs.TabPages.Add(control); tabs.TabPages.Add(shortcuts);
            var bottom=new Panel {Dock=DockStyle.Bottom,Height=51,BackColor=Theme.Background};
            notice=Theme.Label("",9,Theme.Muted); notice.AutoSize=false; notice.Dock=DockStyle.Fill; notice.Padding=new Padding(24,13,15,0); bottom.Controls.Add(notice);
            Controls.Add(tabs); Controls.Add(header); Controls.Add(bottom);
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,AutoScroll=true,BackColor=Theme.Background};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,112)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute,217)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute,59)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute,108)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute,62));
            control.Controls.Add(layout);
            var hero=new Panel {Dock=DockStyle.Fill,BackColor=Theme.Card,Margin=new Padding(0,0,0,12)};
            status=Theme.Label("마우스 자유 이동",19,Theme.Accent); status.Font=Theme.Font(19,FontStyle.Bold); status.Location=new Point(20,13); hero.Controls.Add(status);
            detail=Theme.Label("잠금을 켜도 다른 모니터의 화면은 유지됩니다.",10,Theme.Muted); detail.Location=new Point(22,57); hero.Controls.Add(detail);
            toggle=Theme.Button("마우스 잠금",true); toggle.AutoSize=false; toggle.Size=new Size(190,54); toggle.Anchor=AnchorStyles.Top|AnchorStyles.Right; toggle.Location=new Point(660,22); toggle.Click+=delegate { RunAction("toggle",true); }; hero.Controls.Add(toggle);
            hero.Resize+=delegate { toggle.Left=hero.ClientSize.Width-toggle.Width-20; detail.MaximumSize=new Size(Math.Max(100,hero.Width-260),0); };
            layout.Controls.Add(hero,0,0);
            map=new MonitorMap {Dock=DockStyle.Fill,Margin=new Padding(0,0,0,12)}; map.MonitorName=DisplayName; map.Chosen=delegate(MonitorInfo m) { SelectMonitor(m.Id); }; layout.Controls.Add(map,0,1);
            var selectedRow=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0)};
            var label=Theme.Label("대상 모니터",10,Theme.Text); label.Margin=new Padding(0,8,12,0); selectedRow.Controls.Add(label);
            selector=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=300,Font=Theme.Font(10,FontStyle.Regular),BackColor=Theme.Card,ForeColor=Theme.Text,Margin=new Padding(0,4,12,0)};
            selector.SelectedIndexChanged+=delegate { if(!rebuilding&&selector.SelectedIndex>=0&&selector.SelectedIndex<monitors.Count) SelectMonitor(monitors[selector.SelectedIndex].Id); }; selectedRow.Controls.Add(selector);
            var identify=Theme.Button("번호 식별",false); identify.Click+=delegate { Identify(); }; selectedRow.Controls.Add(identify);
            var reload=Theme.Button("새로고침",false); reload.Click+=delegate { Try(delegate { RefreshMonitors(); Notice("모니터 목록을 새로고침했습니다."); }); }; selectedRow.Controls.Add(reload); layout.Controls.Add(selectedRow,0,2);
            var output=new Panel {Dock=DockStyle.Fill,BackColor=Theme.Card,Margin=new Padding(0,0,0,12)};
            var outputTitle=Theme.Label("화면 출력",11,Theme.Text); outputTitle.Font=Theme.Font(11,FontStyle.Bold); outputTitle.Location=new Point(17,13); output.Controls.Add(outputTitle);
            var outputButtons=new FlowLayoutPanel {Location=new Point(17,43),Height=42,Width=820,WrapContents=false};
            var only=Theme.Button("선택한 모니터에만 표시",false); only.Click+=delegate { RunAction("only",true); }; outputButtons.Controls.Add(only);
            var extend=Theme.Button("모든 모니터 사용 (확장)",false); extend.Click+=delegate { RunAction("extend",true); }; outputButtons.Controls.Add(extend);
            var restore=Theme.Button("이전 화면 구성 복원",false); restore.Click+=delegate { RunAction("restore",true); }; outputButtons.Controls.Add(restore);
            output.Controls.Add(outputButtons); layout.Controls.Add(output,0,3);
            selectionInfo=Theme.Label("",9,Theme.Muted); selectionInfo.Dock=DockStyle.Fill; selectionInfo.AutoSize=false; selectionInfo.Padding=new Padding(3,2,0,0); layout.Controls.Add(selectionInfo,0,4);
            shortcutRows=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,BackColor=Theme.Background}; shortcuts.Controls.Add(shortcutRows);
        }
        void BuildTray() {
            var menu=new ContextMenuStrip();
            menu.Items.Add("MonitorLock 열기",null,delegate { ShowMain(); });
            menu.Items.Add("선택 모니터 잠금 / 해제",null,delegate { RunAction("toggle",true); });
            menu.Items.Add("마우스 잠금 해제",null,delegate { Unlock(true); });
            menu.Items.Add("모든 모니터 사용",null,delegate { RunAction("extend",true); });
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("완전히 종료",null,delegate { quitting=true; Close(); });
            tray=new NotifyIcon {Icon=Program.AppIcon,Text="MonitorLock · 자유 이동",Visible=true,ContextMenuStrip=menu}; tray.DoubleClick+=delegate { ShowMain(); };
        }
        string DisplayName(MonitorInfo m) { var a=settings.Aliases.FirstOrDefault(x=>x.Id==m.Id); return a==null||String.IsNullOrWhiteSpace(a.Name)?m.Name:a.Name; }
        MonitorInfo Selected { get { return monitors.FirstOrDefault(m=>m.Id==settings.Selected); } }
        void SelectMonitor(string id) {
            settings.Selected=id; Save(); rebuilding=true; selector.SelectedIndex=monitors.FindIndex(m=>m.Id==id); rebuilding=false;
            if(alias!=null&&Selected!=null) alias.Text=DisplayName(Selected);
            map.Selected=id; map.Invalidate(); UpdateState();
        }
        void RefreshMonitors() {
            var next=Displays.List();
            bool changed=String.Join(";",next.Select(m=>m.Id+m.Gdi+m.Active+m.Bounds).ToArray())!=String.Join(";",monitors.Select(m=>m.Id+m.Gdi+m.Active+m.Bounds).ToArray());
            monitors=next;
            if(!monitors.Any(m=>m.Id==settings.Selected)) { settings.Selected=monitors.Where(m=>m.Active).Select(m=>m.Id).FirstOrDefault()??""; Save(); }
            if(lockedId.Length>0 && !monitors.Any(m=>m.Id==lockedId&&m.Active&&!m.Bounds.IsEmpty)) { Unlock(false); Notice("잠근 모니터의 연결 또는 표시가 해제되어 잠금을 풀었습니다."); }
            var labels=monitors.Select(m=>m.Number+"번 · "+DisplayName(m)+(m.Active?"":" (표시 해제)")).ToArray();
            if(changed || !selector.Items.Cast<string>().SequenceEqual(labels)) {
                rebuilding=true; selector.Items.Clear(); selector.Items.AddRange(labels); selector.SelectedIndex=monitors.FindIndex(m=>m.Id==settings.Selected); rebuilding=false;
            }
            map.Monitors=monitors; map.Selected=settings.Selected; map.Locked=lockedId; map.Invalidate();
            if(changed || shortcutRows.Controls.Count==0) BuildSettings(); UpdateState();
        }
        string ActionName(string action) {
            switch(action) { case "toggle":return "선택 모니터 잠금 / 해제"; case "unlock":return "잠금 해제 전용"; case "current":return "현재 마우스가 있는 모니터 잠금"; case "extend":return "모든 모니터 사용 (확장)"; case "only":return "선택한 모니터에만 표시"; case "restore":return "이전 화면 구성 복원"; case "temporary":return "누르는 동안 잠시 이동 허용"; }
            foreach(var m in monitors) { if(action=="only|"+m.Id) return m.Number+"번에만 표시"; if(action=="lock|"+m.Id)return m.Number+"번 모니터 잠금"; }
            return "연결되지 않은 모니터의 설정";
        }
        void BuildSettings() {
            shortcutRows.SuspendLayout();
            foreach(Control c in shortcutRows.Controls.Cast<Control>().ToArray()) c.Dispose(); shortcutRows.Controls.Clear();
            var title=Theme.Label("누르고, 등록하고, 바로 사용하세요.",16,Theme.Text); title.Margin=new Padding(2,4,0,7); shortcutRows.Controls.Add(title);
            var intro=Theme.Label("전역 단축키는 다른 창에서도 작동합니다. 일반 키 조합은 게임별 확인이 필요합니다.",9,Theme.Muted); intro.Margin=new Padding(2,0,0,13); shortcutRows.Controls.Add(intro);
            var actions=new List<string>{"toggle","unlock","current","temporary","only","extend","restore"};
            foreach(var m in monitors) { actions.Add("only|"+m.Id); actions.Add("lock|"+m.Id); }
            foreach(string actionValue in actions) {
                string action=actionValue;
                var b=settings.Bindings.FirstOrDefault(x=>x.Action==action); if(b==null) { b=new Binding(action); settings.Bindings.Add(b); }
                var row=new FlowLayoutPanel {Width=850,Height=48,WrapContents=false,BackColor=Theme.Card,Margin=new Padding(0,0,0,6),Padding=new Padding(12,5,5,3)};
                var name=Theme.Label(ActionName(action),10,Theme.Text); name.AutoSize=false; name.Width=320; name.Height=32; name.TextAlign=ContentAlignment.MiddleLeft; row.Controls.Add(name);
                var keyText=Theme.Label(Hotkeys.Text(b.Keys),10,Theme.Accent); keyText.AutoSize=false; keyText.Width=216; keyText.Height=32; keyText.TextAlign=ContentAlignment.MiddleLeft; row.Controls.Add(keyText);
                var edit=Theme.Button("변경",false); edit.MinimumSize=new Size(78,32); edit.Height=32;
                edit.Click+=delegate { if(temporaryId.Length>0) { Notice("임시 이동 키를 먼저 놓으세요."); return; } using(var dialog=new RecordDialog(hotkeys,action,ActionName(action),settings.Bindings)) if(dialog.ShowDialog(this)==DialogResult.OK) { var binding=settings.Bindings.First(x=>x.Action==action); binding.Keys=dialog.Result; Save(); BuildSettings(); UpdateState(); Notice("단축키를 저장했습니다."); } }; row.Controls.Add(edit);
                var clear=Theme.Button("해제",false); clear.MinimumSize=new Size(64,32); clear.Height=32; clear.Click+=delegate { settings.Bindings.First(x=>x.Action==action).Keys=new int[0]; Save(); BuildSettings(); UpdateState(); }; row.Controls.Add(clear); shortcutRows.Controls.Add(row);
            }
            var emergency=Theme.Label("긴급 해제: Ctrl + Alt + Pause  ·  변경 불가",10,Theme.Accent); emergency.Margin=new Padding(4,14,0,12); shortcutRows.Controls.Add(emergency);
            var aliasRow=new FlowLayoutPanel {Width=850,Height=48,WrapContents=false};
            var aliasLabel=Theme.Label("선택 모니터 별명",10,Theme.Text); aliasLabel.Margin=new Padding(2,8,12,0); aliasRow.Controls.Add(aliasLabel);
            alias=new TextBox {Width=300,BackColor=Theme.Card,ForeColor=Theme.Text,BorderStyle=BorderStyle.FixedSingle,Font=Theme.Font(11,FontStyle.Regular),MaxLength=32,Text=Selected==null?"":DisplayName(Selected),Margin=new Padding(0,6,12,0)}; aliasRow.Controls.Add(alias);
            var aliasSave=Theme.Button("별명 저장",false); aliasSave.Click+=delegate { if(Selected==null)return; var a=settings.Aliases.FirstOrDefault(x=>x.Id==Selected.Id); if(a==null) { a=new Alias {Id=Selected.Id}; settings.Aliases.Add(a); } a.Name=alias.Text.Trim(); Save(); RefreshMonitors(); Notice("모니터 별명을 저장했습니다."); }; aliasRow.Controls.Add(aliasSave); shortcutRows.Controls.Add(aliasRow);
            var close=new CheckBox {Text="닫기(X)를 누르면 트레이에서 계속 실행",Checked=settings.CloseToTray,AutoSize=true,ForeColor=Theme.Text,Margin=new Padding(4,12,0,8)};
            close.CheckedChanged+=delegate { settings.CloseToTray=close.Checked; Save(); }; shortcutRows.Controls.Add(close);
            var notifications=new CheckBox {Text="잠금 변경 시 알림 표시",Checked=settings.Toasts,AutoSize=true,ForeColor=Theme.Text,Margin=new Padding(4,2,0,15)};
            notifications.CheckedChanged+=delegate { settings.Toasts=notifications.Checked; Save(); }; shortcutRows.Controls.Add(notifications);
            shortcutRows.ResumeLayout();
        }
        void RunAction(string action,bool pressed) {
            if(displayBusy && action!="emergency" && action!="unlock") { Notice("화면 설정 확인을 먼저 완료하세요."); return; }
            Try(delegate {
                if(action=="emergency" || action=="unlock") { temporaryId=""; Unlock(true); if(confirmation!=null) { confirmation.DialogResult=DialogResult.Cancel; confirmation.Close(); } return; }
                if(action=="temporary") {
                    if(pressed) { if(lockedId.Length>0) { temporaryId=lockedId; Unlock(false); Notice("임시 이동 허용 중 · 키를 놓으면 다시 잠깁니다."); } }
                    else if(temporaryId.Length>0) { string id=temporaryId; temporaryId=""; Lock(id); }
                    return;
                }
                if(!pressed)return;
                if(action=="toggle") { if(lockedId.Length>0 || temporaryId.Length>0) { temporaryId=""; Unlock(true); } else if(Selected!=null) Lock(Selected.Id); }
                else if(action=="current") { Native.Point p; Native.GetCursorPos(out p); var m=monitors.FirstOrDefault(x=>x.Active&&x.Bounds.Contains(p.X,p.Y)); if(m!=null) { SelectMonitor(m.Id); Lock(m.Id); } }
                else if(action=="only") { if(Selected!=null) ChangeDisplay(delegate { Displays.Only(Selected); }); }
                else if(action=="extend") ChangeDisplay(Displays.Extend);
                else if(action=="restore") { var snapshot=Storage.Load<DisplaySnapshot>("previous-display.xml"); if(snapshot==null) Notice("저장된 이전 화면 구성이 없습니다."); else ChangeDisplay(delegate { Displays.Restore(snapshot); }); }
                else if(action.StartsWith("lock|")) Lock(action.Substring(5));
                else if(action.StartsWith("only|")) { string id=action.Substring(5); var m=monitors.FirstOrDefault(x=>x.Id==id); if(m==null) throw new InvalidOperationException("지정한 모니터가 연결되어 있지 않습니다."); ChangeDisplay(delegate { Displays.Only(m); }); }
            });
        }
        void Lock(string id) {
            var m=monitors.FirstOrDefault(x=>x.Id==id&&x.Active&&!x.Bounds.IsEmpty);
            if(m==null) throw new InvalidOperationException("화면이 표시 중인 모니터를 선택하세요.");
            Storage.Save("cursor-owner.xml",new Alias {Id=id});
            var rect=new Native.Rect(m.Bounds);
            if(!Native.ClipCursor(ref rect)) { Storage.Delete("cursor-owner.xml"); throw new Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error(),"마우스 잠금을 적용하지 못했습니다."); }
            lockedId=id; UpdateState(); Toast(m.Number+"번 모니터에 마우스를 잠갔습니다.");
        }
        void Unlock(bool notify) {
            if(lockedId.Length>0 || File.Exists(Storage.FilePath("cursor-owner.xml"))) Native.ReleaseCursor(IntPtr.Zero);
            lockedId=""; Storage.Delete("cursor-owner.xml"); UpdateState(); if(notify) Toast("마우스 잠금을 해제했습니다.");
        }
        void Enforce(object sender,EventArgs e) {
            if(lockedId.Length==0 || displayBusy) return;
            var m=monitors.FirstOrDefault(x=>x.Id==lockedId&&x.Active&&!x.Bounds.IsEmpty);
            if(m==null) { Unlock(false); return; }
            var rect=new Native.Rect(m.Bounds);
            if(!Native.ClipCursor(ref rect)) { Unlock(false); Notice("현재 데스크톱에 잠금을 적용할 수 없어 해제했습니다."); }
        }
        void ChangeDisplay(Action change) {
            if(displayBusy)return;
            var before=Displays.Capture();
            Storage.Save("pending-display.xml",before);
            displayBusy=true; temporaryId=""; Unlock(false);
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
        void Identify() {
            foreach(var m in monitors.Where(x=>x.Active&&!x.Bounds.IsEmpty)) {
                var f=new Form {FormBorderStyle=FormBorderStyle.None,BackColor=Theme.Background,ForeColor=Theme.Accent,Size=new Size(210,155),StartPosition=FormStartPosition.Manual,Location=new Point(m.Bounds.X+40,m.Bounds.Y+40),TopMost=true,ShowInTaskbar=false};
                var l=new Label {Dock=DockStyle.Fill,Text=m.Number.ToString(),TextAlign=ContentAlignment.MiddleCenter,Font=Theme.Font(64,FontStyle.Bold)}; f.Controls.Add(l);
                var timer=new Timer {Interval=1800}; timer.Tick+=delegate { timer.Stop(); f.Close(); timer.Dispose(); }; f.Show(); timer.Start();
            }
        }
        void UpdateState() {
            if(status==null)return;
            var locked=monitors.FirstOrDefault(x=>x.Id==lockedId);
            bool isLocked=lockedId.Length>0;
            status.Text=isLocked?(locked==null?"마우스 잠금 중":locked.Number+"번 모니터에 잠금 중"):temporaryId.Length>0?"잠시 이동 허용 중":"마우스 자유 이동";
            toggle.Text=isLocked?"잠금 해제":"마우스 잠금";
            string unlock=Hotkeys.Text(settings.Bindings.First(x=>x.Action=="unlock").Keys);
            detail.Text=isLocked?"창을 전환해도 유지됩니다. 해제: "+unlock:"다른 모니터의 화면을 유지하면서 마우스만 잠급니다.";
            map.Locked=lockedId; map.Invalidate();
            if(tray!=null) { tray.Text=isLocked?"MonitorLock · 잠금 중":"MonitorLock · 자유 이동"; }
            var selected=Selected;
            selectionInfo.Text=(selected==null?"모니터를 선택하세요.":"선택: "+selected.Number+"번 · "+DisplayName(selected)+(selected.Active?" · "+selected.Bounds.Width+" × "+selected.Bounds.Height:" · 화면 출력 해제 상태"))+"\n긴급 해제: Ctrl + Alt + Pause   |   화면 전환은 15초 안에 확인하지 않으면 복구됩니다.";
        }
        void Save() { try { Storage.Save("settings.xml",settings); } catch(Exception e) { Storage.Log(e.ToString()); Notice("설정을 저장하지 못했습니다. 폴더 쓰기 권한을 확인하세요."); } }
        void Notice(string text) { if(notice!=null)notice.Text=text; }
        void Toast(string text) { Notice(text); if(settings.Toasts&&tray!=null) { tray.BalloonTipTitle="MonitorLock"; tray.BalloonTipText=text; tray.ShowBalloonTip(1600); } }
        void Try(Action action) { try { action(); } catch(Exception e) { Error(e); } }
        void Error(Exception e) { Storage.Log(e.ToString()); Notice(e.Message); MessageBox.Show(this,e.Message,"MonitorLock",MessageBoxButtons.OK,MessageBoxIcon.Information); }
        public void ShowMain() {
            var target=monitors.FirstOrDefault(m=>m.Id==lockedId&&m.Active);
            if(target!=null) { var screen=Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==target.Gdi); if(screen!=null) Location=new Point(screen.WorkingArea.X+Math.Max(0,(screen.WorkingArea.Width-Width)/2),screen.WorkingArea.Y+Math.Max(0,(screen.WorkingArea.Height-Height)/2)); }
            Show(); WindowState=FormWindowState.Normal; Activate();
        }
        void OnDisplayChanged(object sender,EventArgs e) { if(!IsDisposed&&IsHandleCreated) BeginInvoke((Action)delegate { if(!IsDisposed&&!displayBusy) Try(RefreshMonitors); }); }
        void OnSessionSwitch(object sender,SessionSwitchEventArgs e) { if((e.Reason==SessionSwitchReason.SessionLock||e.Reason==SessionSwitchReason.SessionUnlock) && IsHandleCreated) BeginInvoke((Action)delegate { hotkeys.Reset(); if(e.Reason==SessionSwitchReason.SessionLock) { temporaryId=""; Unlock(false); Notice("Windows 잠금으로 마우스 잠금을 해제했습니다."); } }); }
        protected override void WndProc(ref Message m) { if(m.Msg==0x312 && m.WParam.ToInt32()==0x4D4C) RunAction("emergency",true); base.WndProc(ref m); }
        void OnClosing(object sender,FormClosingEventArgs e) {
            if(!quitting&&e.CloseReason==CloseReason.UserClosing&&settings.CloseToTray) { e.Cancel=true; Hide(); Toast("트레이에서 실행 중입니다. 완전히 종료하려면 트레이 메뉴를 이용하세요."); return; }
            enforcement.Stop(); refresh.Stop(); temporaryId=""; Unlock(false);
            var pending=Storage.Load<DisplaySnapshot>("pending-display.xml");
            if(pending!=null) { try { Displays.Restore(pending); Storage.Delete("pending-display.xml"); } catch(Exception error) { Storage.Log(error.ToString()); } }
            Save(); Native.UnregisterHotKey(Handle,0x4D4C); hotkeys.Dispose(); tray.Visible=false; tray.Dispose();
            SystemEvents.DisplaySettingsChanged-=OnDisplayChanged; SystemEvents.SessionSwitch-=OnSessionSwitch;
        }
    }
}
