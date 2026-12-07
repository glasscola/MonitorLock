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
    internal sealed class MainForm:Form {
        sealed class Trip { public Native.Point Origin; public IntPtr Window; public string TargetId=""; public bool LeftOrigin; }
        Settings settings;
        readonly Hotkeys hotkeys=new Hotkeys();
        readonly Timer enforcement=new Timer(), refresh=new Timer();
        readonly uint ownPid=(uint)Process.GetCurrentProcess().Id;
        NotifyIcon tray;
        ToolStripMenuItem trayAddGame;
        MonitorMap map;
        Label status,detail,notice,selectionInfo,tripKey,recentApp;
        Button toggle,recentAdd;
        ComboBox selector,tripTarget;
        CheckBox tripFocus;
        TextBox alias;
        FlowLayoutPanel shortcutRows,gameRows,presetRow;
        ToolStripMenuItem trayPresets;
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
            settings.Presets.RemoveAll(p=>p==null || String.IsNullOrEmpty(p.Id) || p.Monitors==null || p.Monitors.Count==0);
            // Reject corrupt/overlapping persisted bindings rather than executing ambiguous actions.
            var accepted=new List<Binding>();
            foreach(var b in settings.Bindings) {
                if(b==null || b.Action==null || b.Keys==null || accepted.Any(x=>x.Action==b.Action))continue;
                b.Keys=Hotkeys.Canonical(b.Keys);
                if(Hotkeys.Validate(b.Keys,b.Action,accepted)==null) accepted.Add(b);
            }
            settings.Bindings=accepted;
            foreach(var b in Settings.Defaults().Bindings) if(!settings.Bindings.Any(x=>x.Action==b.Action)) settings.Bindings.Add(new Binding(b.Action));
            Theme.SetupForm(this); Text="MonitorLock v4 · 모니터와 마우스 제어"; ClientSize=new Size(1000,850); MinimumSize=new Size(850,700); StartPosition=FormStartPosition.CenterScreen;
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
        void BuildUI() {
            var header=new Panel {Dock=DockStyle.Top,Height=120,Padding=new Padding(26,20,26,12)};
            var title=Theme.Label("MonitorLock",25,Theme.Text); title.Font=Theme.Font(25,FontStyle.Bold); title.Location=new Point(26,15); header.Controls.Add(title);
            var tagline=Theme.Label("게임에 집중하세요. 마우스는 선택한 화면 안에.",10,Theme.Muted); tagline.Location=new Point(29,78); header.Controls.Add(tagline);
            var version=Theme.Label("WINDOWS 10 / 11   ·   v4",9,Theme.Muted); version.Location=new Point(700,35); header.Controls.Add(version);
            header.Resize+=delegate { version.Left=header.ClientSize.Width-version.Width-26; };
            var tabs=new TabControl {Dock=DockStyle.Fill,Padding=new Point(22,10),Font=Theme.Font(10,FontStyle.Bold)};
            var control=new TabPage("컨트롤") {BackColor=Theme.Background,Padding=new Padding(18)};
            var games=new TabPage("게임 자동 잠금") {BackColor=Theme.Background,Padding=new Padding(18)};
            var shortcuts=new TabPage("단축키 · 설정") {BackColor=Theme.Background,Padding=new Padding(18)};
            tabs.TabPages.Add(control); tabs.TabPages.Add(games); tabs.TabPages.Add(shortcuts);
            var bottom=new Panel {Dock=DockStyle.Bottom,Height=51,BackColor=Theme.Background};
            notice=Theme.Label("",9,Theme.Muted); notice.AutoSize=false; notice.Dock=DockStyle.Fill; notice.Padding=new Padding(24,13,15,0); bottom.Controls.Add(notice);
            Controls.Add(tabs); Controls.Add(header); Controls.Add(bottom);
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,AutoScroll=true,BackColor=Theme.Background};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach(int h in new[]{100,150,52,146,98,46}) layout.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
            control.Controls.Add(layout);
            var hero=new Panel {Dock=DockStyle.Fill,BackColor=Theme.Card,Margin=new Padding(0,0,0,10)};
            status=Theme.Label("마우스 자유 이동",19,Theme.Accent); status.Font=Theme.Font(19,FontStyle.Bold); status.Location=new Point(20,11); hero.Controls.Add(status);
            detail=Theme.Label("잠금을 켜도 다른 모니터의 화면은 유지됩니다.",10,Theme.Muted); detail.Location=new Point(22,54); hero.Controls.Add(detail);
            toggle=Theme.Button("마우스 잠금",true); toggle.AutoSize=false; toggle.Size=new Size(190,54); toggle.Anchor=AnchorStyles.Top|AnchorStyles.Right; toggle.Location=new Point(660,20); toggle.Click+=delegate { RunAction("toggle",true); }; hero.Controls.Add(toggle);
            hero.Resize+=delegate { toggle.Left=hero.ClientSize.Width-toggle.Width-20; detail.MaximumSize=new Size(Math.Max(100,hero.Width-260),0); };
            layout.Controls.Add(hero,0,0);
            map=new MonitorMap {Dock=DockStyle.Fill,Margin=new Padding(0,0,0,10)}; map.MonitorName=DisplayName; map.Chosen=delegate(MonitorInfo m) { SelectMonitor(m.Id); }; layout.Controls.Add(map,0,1);
            var selectedRow=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0)};
            var label=Theme.Label("대상 모니터",10,Theme.Text); label.Margin=new Padding(0,8,12,0); selectedRow.Controls.Add(label);
            selector=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=300,Font=Theme.Font(10,FontStyle.Regular),BackColor=Theme.Card,ForeColor=Theme.Text,Margin=new Padding(0,4,12,0)};
            selector.SelectedIndexChanged+=delegate { if(!rebuilding&&selector.SelectedIndex>=0&&selector.SelectedIndex<monitors.Count) SelectMonitor(monitors[selector.SelectedIndex].Id); }; selectedRow.Controls.Add(selector);
            var identify=Theme.Button("번호 식별",false); identify.Click+=delegate { Identify(); }; selectedRow.Controls.Add(identify);
            var reload=Theme.Button("새로고침",false); reload.Click+=delegate { Try(delegate { RefreshMonitors(); Notice("모니터 목록을 새로고침했습니다."); }); }; selectedRow.Controls.Add(reload); layout.Controls.Add(selectedRow,0,2);
            var output=new Panel {Dock=DockStyle.Fill,BackColor=Theme.Card,Margin=new Padding(0,0,0,10)};
            var outputTitle=Theme.Label("화면 출력",11,Theme.Text); outputTitle.Font=Theme.Font(11,FontStyle.Bold); outputTitle.Location=new Point(17,11); output.Controls.Add(outputTitle);
            var outputButtons=new FlowLayoutPanel {Location=new Point(17,41),Height=42,Width=820,WrapContents=false};
            var only=Theme.Button("선택한 모니터에만 표시",false); only.Click+=delegate { RunAction("only",true); }; outputButtons.Controls.Add(only);
            var extend=Theme.Button("모든 모니터 사용 (확장)",false); extend.Click+=delegate { RunAction("extend",true); }; outputButtons.Controls.Add(extend);
            var restore=Theme.Button("이전 화면 구성 복원",false); restore.Click+=delegate { RunAction("restore",true); }; outputButtons.Controls.Add(restore);
            output.Controls.Add(outputButtons);
            presetRow=new FlowLayoutPanel {Location=new Point(17,90),Height=44,Width=1100,WrapContents=false};
            output.Controls.Add(presetRow); layout.Controls.Add(output,0,3);
            layout.Controls.Add(BuildTripCard(),0,4);
            selectionInfo=Theme.Label("",9,Theme.Muted); selectionInfo.Dock=DockStyle.Fill; selectionInfo.AutoSize=false; selectionInfo.Padding=new Padding(3,2,0,0); layout.Controls.Add(selectionInfo,0,5);
            gameRows=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,BackColor=Theme.Background}; games.Controls.Add(gameRows);
            shortcutRows=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,BackColor=Theme.Background}; shortcuts.Controls.Add(shortcutRows);
        }
        Control BuildTripCard() {
            var card=new Panel {Dock=DockStyle.Fill,BackColor=Theme.Card,Margin=new Padding(0,0,0,10)};
            var title=Theme.Label("보조 화면 다녀오기",11,Theme.Text); title.Font=Theme.Font(11,FontStyle.Bold); title.Location=new Point(17,11); card.Controls.Add(title);
            var hint=Theme.Label("한 번 누르면 보조 화면으로, 다시 누르면 게임의 원래 위치로 돌아가 잠금을 복원합니다.",9,Theme.Muted); hint.Location=new Point(178,14); card.Controls.Add(hint);
            var row=new FlowLayoutPanel {Location=new Point(17,41),Height=42,Width=900,WrapContents=false};
            var targetLabel=Theme.Label("갈 화면",10,Theme.Text); targetLabel.Margin=new Padding(0,9,8,0); row.Controls.Add(targetLabel);
            tripTarget=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=230,Font=Theme.Font(10,FontStyle.Regular),BackColor=Theme.Card,ForeColor=Theme.Text,Margin=new Padding(0,5,16,0)};
            tripTarget.SelectedIndexChanged+=delegate {
                if(rebuilding||tripTarget.SelectedIndex<0) return;
                settings.TripTarget=tripTarget.SelectedIndex==0||tripTarget.SelectedIndex>monitors.Count?"":monitors[tripTarget.SelectedIndex-1].Id; Save();
            };
            row.Controls.Add(tripTarget);
            var keyLabel=Theme.Label("키",10,Theme.Text); keyLabel.Margin=new Padding(0,9,8,0); row.Controls.Add(keyLabel);
            tripKey=Theme.Label("미지정",10,Theme.Accent); tripKey.AutoSize=false; tripKey.Size=new Size(190,32); tripKey.TextAlign=ContentAlignment.MiddleLeft; tripKey.Margin=new Padding(0,4,6,0); row.Controls.Add(tripKey);
            var change=Theme.Button("변경",false); change.MinimumSize=new Size(78,32); change.Height=32; change.Margin=new Padding(0,4,16,0); change.Click+=delegate { EditBinding("trip"); }; row.Controls.Add(change);
            tripFocus=new CheckBox {Text="창 포커스도 함께 전환",Checked=settings.TripFocus,AutoSize=true,ForeColor=Theme.Text,Margin=new Padding(0,10,0,0)};
            tripFocus.CheckedChanged+=delegate { settings.TripFocus=tripFocus.Checked; Save(); }; row.Controls.Add(tripFocus);
            tips.SetToolTip(tripFocus,"도착한 화면의 창(예: 디스코드)을 바로 활성화하고, 돌아올 때 게임 창을 다시 활성화합니다.");
            card.Controls.Add(row);
            return card;
        }
        void BuildTray() {
            var menu=new ContextMenuStrip();
            menu.Items.Add("MonitorLock 열기",null,delegate { ShowMain(); });
            menu.Items.Add("선택 모니터 잠금 / 해제",null,delegate { RunAction("toggle",true); });
            menu.Items.Add("마우스 잠금 해제",null,delegate { RunAction("unlock",true); });
            menu.Items.Add("모든 모니터 사용",null,delegate { RunAction("extend",true); });
            trayPresets=new ToolStripMenuItem("화면 구성"); menu.Items.Add(trayPresets);
            menu.Items.Add(new ToolStripSeparator());
            trayAddGame=new ToolStripMenuItem("방금 사용한 게임을 자동 잠금에 추가",null,delegate { AddRecentGame(); }); menu.Items.Add(trayAddGame);
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("완전히 종료",null,delegate { quitting=true; Close(); });
            menu.Opening+=delegate {
                trayPresets.DropDownItems.Clear();
                foreach(var preset in settings.Presets) { string id=preset.Id; trayPresets.DropDownItems.Add(preset.Name+"  ·  "+PresetLayout.Summary(preset,monitors),null,delegate { RunAction("preset|"+id,true); }); }
                if(settings.Presets.Count==0) trayPresets.DropDownItems.Add(new ToolStripMenuItem("저장한 구성이 없습니다") {Enabled=false});
                if(lastExternal==null) { trayAddGame.Text="방금 사용한 게임을 자동 잠금에 추가"; trayAddGame.Enabled=false; }
                else if(IsRegistered(lastExternal.Exe)) { trayAddGame.Text="자동 잠금 등록됨: "+lastExternalName; trayAddGame.Enabled=false; }
                else { trayAddGame.Text="자동 잠금에 추가: "+lastExternalName; trayAddGame.Enabled=true; }
            };
            tray=new NotifyIcon {Icon=Program.AppIcon,Text="MonitorLock · 자유 이동",Visible=true,ContextMenuStrip=menu}; tray.DoubleClick+=delegate { ShowMain(); };
        }
        string DisplayName(MonitorInfo m) { var a=settings.Aliases.FirstOrDefault(x=>x.Id==m.Id); return a==null||String.IsNullOrWhiteSpace(a.Name)?m.Name:a.Name; }
        string MonitorLabel(MonitorInfo m) { return m.Number+"번 · "+DisplayName(m)+(m.Active?"":" (표시 해제)"); }
        MonitorInfo Selected { get { return monitors.FirstOrDefault(m=>m.Id==settings.Selected); } }
        MonitorInfo Usable(string id) { return monitors.FirstOrDefault(x=>x.Id==id&&x.Active&&!x.Bounds.IsEmpty); }
        string GameName { get { return foregroundRule==null?"게임":foregroundRule.Name; } }
        bool AutoPaused { get { return foregroundRule!=null && foreground!=null && pausedPid!=0 && foreground.Pid==pausedPid; } }
        bool IsRegistered(string exe) { return settings.Games.Any(g=>String.Equals(g.Exe,exe,StringComparison.OrdinalIgnoreCase)); }
        Binding BindingFor(string action) { var b=settings.Bindings.FirstOrDefault(x=>x.Action==action); if(b==null) { b=new Binding(action); settings.Bindings.Add(b); } return b; }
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
            if(manualId.Length>0 && Usable(manualId)==null) { manualId=""; ApplyPolicy(); Notice("잠근 모니터의 연결 또는 표시가 해제되어 잠금을 풀었습니다."); }
            if(trip!=null && Usable(trip.TargetId)==null) trip=null;
            var labels=monitors.Select(MonitorLabel).ToArray();
            if(changed || !selector.Items.Cast<string>().SequenceEqual(labels)) {
                rebuilding=true;
                selector.Items.Clear(); selector.Items.AddRange(labels); selector.SelectedIndex=monitors.FindIndex(m=>m.Id==settings.Selected);
                tripTarget.Items.Clear(); tripTarget.Items.Add("자동 · 커서가 없는 다른 화면"); tripTarget.Items.AddRange(labels);
                int tripIndex=monitors.FindIndex(m=>m.Id==settings.TripTarget); tripTarget.SelectedIndex=tripIndex<0?0:tripIndex+1;
                rebuilding=false;
                if(gameRows.Controls.Count>0) BuildGames();
                BuildPresets();
            }
            map.Monitors=monitors; map.Selected=settings.Selected; map.Invalidate();
            if(changed || shortcutRows.Controls.Count==0) BuildSettings(); UpdateState();
        }
        string ActionName(string action) {
            switch(action) { case "toggle":return "선택 모니터 잠금 / 해제"; case "unlock":return "잠금 해제 전용"; case "current":return "현재 마우스가 있는 모니터 잠금"; case "extend":return "모든 모니터 사용 (확장)"; case "only":return "선택한 모니터에만 표시"; case "restore":return "이전 화면 구성 복원"; case "temporary":return "누르는 동안 잠시 이동 허용"; case "trip":return "보조 화면 다녀오기 / 돌아오기"; }
            if(action.StartsWith("preset|")) { var preset=settings.Presets.FirstOrDefault(x=>"preset|"+x.Id==action); if(preset!=null) return "'"+preset.Name+"' 구성 적용"; }
            foreach(var m in monitors) { if(action=="only|"+m.Id) return m.Number+"번에만 표시"; if(action=="lock|"+m.Id)return m.Number+"번 모니터 잠금"; }
            return "연결되지 않은 모니터의 설정";
        }
        void BuildSettings() {
            shortcutRows.SuspendLayout();
            foreach(Control c in shortcutRows.Controls.Cast<Control>().ToArray()) c.Dispose(); shortcutRows.Controls.Clear();
            var title=Theme.Label("누르고, 등록하고, 바로 사용하세요.",16,Theme.Text); title.Margin=new Padding(2,4,0,7); shortcutRows.Controls.Add(title);
            var intro=Theme.Label("전역 단축키는 다른 창에서도 작동합니다. 키보드 키와 마우스 휠·옆 버튼을 쓸 수 있으며, 게임별 확인이 필요합니다.",9,Theme.Muted); intro.Margin=new Padding(2,0,0,6); shortcutRows.Controls.Add(intro);
            var perMonitor=new List<string>();
            foreach(var m in monitors) { perMonitor.Add("only|"+m.Id); perMonitor.Add("lock|"+m.Id); }
            var sections=new[] {
                new KeyValuePair<string,List<string>>("마우스 잠금",new List<string>{"toggle","unlock","current","temporary"}),
                new KeyValuePair<string,List<string>>("보조 화면",new List<string>{"trip"}),
                new KeyValuePair<string,List<string>>("화면 출력",new List<string>{"only","extend","restore"}),
                new KeyValuePair<string,List<string>>("화면 구성 즐겨찾기",settings.Presets.Select(x=>"preset|"+x.Id).ToList()),
                new KeyValuePair<string,List<string>>("모니터별",perMonitor)
            };
            foreach(var section in sections) {
                if(section.Value.Count==0) continue;
                var heading=Theme.Label(section.Key,11,Theme.Accent); heading.Font=Theme.Font(11,FontStyle.Bold); heading.Margin=new Padding(2,12,0,6); shortcutRows.Controls.Add(heading);
                foreach(string actionValue in section.Value) {
                    string action=actionValue;
                    var b=BindingFor(action);
                    var row=new FlowLayoutPanel {Width=850,Height=48,WrapContents=false,BackColor=Theme.Card,Margin=new Padding(0,0,0,6),Padding=new Padding(12,5,5,3)};
                    var name=Theme.Label(ActionName(action),10,Theme.Text); name.AutoSize=false; name.Width=320; name.Height=32; name.TextAlign=ContentAlignment.MiddleLeft; row.Controls.Add(name);
                    var keyText=Theme.Label(Hotkeys.Text(b.Keys),10,Theme.Accent); keyText.AutoSize=false; keyText.Width=216; keyText.Height=32; keyText.TextAlign=ContentAlignment.MiddleLeft; keyText.AutoEllipsis=true; row.Controls.Add(keyText);
                    var edit=Theme.Button("변경",false); edit.MinimumSize=new Size(78,32); edit.Height=32; edit.Click+=delegate { EditBinding(action); }; row.Controls.Add(edit);
                    var clear=Theme.Button("해제",false); clear.MinimumSize=new Size(64,32); clear.Height=32; clear.Click+=delegate { BindingFor(action).Keys=new int[0]; BindingsChanged(); }; row.Controls.Add(clear); shortcutRows.Controls.Add(row);
                }
            }
            hotkeys.SetBindings(settings.Bindings);
            var emergency=Theme.Label("긴급 해제: Ctrl + Alt + Pause  ·  변경 불가",10,Theme.Accent); emergency.Margin=new Padding(4,14,0,12); shortcutRows.Controls.Add(emergency);
            var aliasRow=new FlowLayoutPanel {Width=850,Height=48,WrapContents=false};
            var aliasLabel=Theme.Label("선택 모니터 별명",10,Theme.Text); aliasLabel.Margin=new Padding(2,8,12,0); aliasRow.Controls.Add(aliasLabel);
            alias=new TextBox {Width=300,BackColor=Theme.Card,ForeColor=Theme.Text,BorderStyle=BorderStyle.FixedSingle,Font=Theme.Font(11,FontStyle.Regular),MaxLength=32,Text=Selected==null?"":DisplayName(Selected),Margin=new Padding(0,6,12,0)}; aliasRow.Controls.Add(alias);
            var aliasSave=Theme.Button("별명 저장",false); aliasSave.Click+=delegate { if(Selected==null)return; var a=settings.Aliases.FirstOrDefault(x=>x.Id==Selected.Id); if(a==null) { a=new Alias {Id=Selected.Id}; settings.Aliases.Add(a); } a.Name=alias.Text.Trim(); Save(); RefreshMonitors(); Notice("모니터 별명을 저장했습니다."); }; aliasRow.Controls.Add(aliasSave); shortcutRows.Controls.Add(aliasRow);
            var close=new CheckBox {Text="닫기(X)를 누르면 트레이에서 계속 실행",Checked=settings.CloseToTray,AutoSize=true,ForeColor=Theme.Text,Margin=new Padding(4,12,0,8)};
            close.CheckedChanged+=delegate { settings.CloseToTray=close.Checked; Save(); }; shortcutRows.Controls.Add(close);
            var notifications=new CheckBox {Text="잠금 변경 시 알림 표시",Checked=settings.Toasts,AutoSize=true,ForeColor=Theme.Text,Margin=new Padding(4,2,0,15)};
            notifications.CheckedChanged+=delegate { settings.Toasts=notifications.Checked; Save(); }; shortcutRows.Controls.Add(notifications);
            foreach(Control c in shortcutRows.Controls) Theme.Fit(shortcutRows,c);
            shortcutRows.ResumeLayout();
        }
        void EditBinding(string action) {
            if(temporaryHeld) { Notice("임시 이동 키를 먼저 놓으세요."); return; }
            using(var dialog=new RecordDialog(hotkeys,action,ActionName(action),settings.Bindings))
                if(dialog.ShowDialog(this)==DialogResult.OK) { BindingFor(action).Keys=dialog.Result; BindingsChanged(); Notice("단축키를 저장했습니다."); }
        }
        void BindingsChanged() { Save(); hotkeys.SetBindings(settings.Bindings); BuildSettings(); BuildPresets(); UpdateState(); }
        // ---- Game auto-lock tab ----
        void BuildGames() {
            gameRows.SuspendLayout();
            foreach(Control c in gameRows.Controls.Cast<Control>().ToArray()) c.Dispose(); gameRows.Controls.Clear();
            var title=Theme.Label("게임에 들어가면 잠그고, 나가면 풀어요.",16,Theme.Text); title.Margin=new Padding(2,4,0,7); gameRows.Controls.Add(title);
            var intro=Theme.Label("등록한 게임 창이 앞에 있을 때만 그 화면에 잠급니다. 직접 켠 수동 잠금은 지금처럼 Alt+Tab 후에도 유지됩니다.",9,Theme.Muted); intro.Margin=new Padding(2,0,0,12); intro.MaximumSize=new Size(850,0); gameRows.Controls.Add(intro);
            var buttons=new FlowLayoutPanel {Width=850,Height=44,WrapContents=false,Margin=new Padding(0,0,0,8)};
            var pick=Theme.Button("+ 실행 중인 프로그램에서 추가",true); pick.Click+=delegate { PickGame(); }; buttons.Controls.Add(pick);
            var browse=Theme.Button("exe 파일 직접 찾기",false); browse.Click+=delegate { BrowseGame(); }; buttons.Controls.Add(browse);
            gameRows.Controls.Add(buttons);
            var recent=new FlowLayoutPanel {Width=850,Height=46,WrapContents=false,BackColor=Theme.Card,Margin=new Padding(0,0,0,14),Padding=new Padding(12,6,6,4)};
            recentApp=Theme.Label("",9.5f,Theme.Muted); recentApp.AutoSize=false; recentApp.Size=new Size(640,32); recentApp.TextAlign=ContentAlignment.MiddleLeft; recentApp.AutoEllipsis=true; recent.Controls.Add(recentApp);
            recentAdd=Theme.Button("이 프로그램 추가",false); recentAdd.MinimumSize=new Size(150,32); recentAdd.Height=32; recentAdd.Click+=delegate { AddRecentGame(); }; recent.Controls.Add(recentAdd);
            gameRows.Controls.Add(recent);
            var heading=Theme.Label("등록한 게임 "+settings.Games.Count+"개",11,Theme.Accent); heading.Font=Theme.Font(11,FontStyle.Bold); heading.Margin=new Padding(2,0,0,6); gameRows.Controls.Add(heading);
            if(settings.Games.Count==0) {
                var empty=Theme.Label("아직 등록한 게임이 없습니다. 게임을 실행한 뒤 '실행 중인 프로그램에서 추가'를 누르세요.",10,Theme.Muted); empty.Margin=new Padding(2,6,0,12); gameRows.Controls.Add(empty);
            }
            foreach(var rule in settings.Games.ToList()) gameRows.Controls.Add(GameRow(rule));
            var note=Theme.Label("자동 잠금 중 '잠금 해제 전용' 키를 누르면 그 게임을 실행하는 동안 일시 중지되고, '잠금 / 해제' 키로 다시 켭니다.\n관리자 권한으로 실행한 게임에서는 단축키가 동작하지 않을 수 있습니다. 이때는 MonitorLock도 관리자 권한으로 실행하세요.",9,Theme.Muted);
            note.Margin=new Padding(2,10,0,12); note.MaximumSize=new Size(850,0); gameRows.Controls.Add(note);
            foreach(Control c in gameRows.Controls) Theme.Fit(gameRows,c);
            gameRows.ResumeLayout();
            UpdateRecent();
        }
        Control GameRow(GameRule rule) {
            var row=new FlowLayoutPanel {Width=850,Height=58,WrapContents=false,BackColor=Theme.Card,Margin=new Padding(0,0,0,6),Padding=new Padding(10,7,6,5)};
            var icon=new PictureBox {Size=new Size(32,32),SizeMode=PictureBoxSizeMode.Zoom,Image=GameIcon(rule),Margin=new Padding(0,5,10,0)}; row.Controls.Add(icon);
            var names=new Panel {Size=new Size(215,44),Margin=new Padding(0)};
            var name=Theme.Label(rule.Name,10,Theme.Text); name.Font=Theme.Font(10,FontStyle.Bold); name.AutoSize=false; name.Bounds=new Rectangle(0,2,215,22); name.AutoEllipsis=true; names.Controls.Add(name);
            var exe=Theme.Label(rule.Exe,8.5f,Theme.Muted); exe.AutoSize=false; exe.Bounds=new Rectangle(0,24,215,18); exe.AutoEllipsis=true; names.Controls.Add(exe);
            tips.SetToolTip(exe,String.IsNullOrEmpty(rule.Path)?rule.Exe:rule.Path);
            row.Controls.Add(names);
            var where=Theme.Label("잠글 화면",9,Theme.Muted); where.Margin=new Padding(4,13,6,0); row.Controls.Add(where);
            var combo=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=205,Font=Theme.Font(9.5f,FontStyle.Regular),BackColor=Theme.Card,ForeColor=Theme.Text,Margin=new Padding(0,9,10,0)};
            var ids=new List<string>{""}; combo.Items.Add("게임 창이 있는 모니터");
            foreach(var m in monitors) { ids.Add(m.Id); combo.Items.Add(MonitorLabel(m)); }
            if(rule.Monitor.Length>0 && !ids.Contains(rule.Monitor)) { ids.Add(rule.Monitor); combo.Items.Add("연결되지 않은 모니터"); }
            combo.SelectedIndex=Math.Max(0,ids.IndexOf(rule.Monitor));
            combo.SelectedIndexChanged+=delegate { if(combo.SelectedIndex>=0) { rule.Monitor=ids[combo.SelectedIndex]; Save(); ForceForeground(); } };
            row.Controls.Add(combo);
            var enabled=Theme.Button(rule.Enabled?"자동 잠금 켜짐":"자동 잠금 꺼짐",rule.Enabled); enabled.MinimumSize=new Size(120,32); enabled.Height=32; enabled.Margin=new Padding(0,7,6,0);
            enabled.Click+=delegate { rule.Enabled=!rule.Enabled; Save(); ForceForeground(); BuildGames(); Notice(rule.Name+" 자동 잠금을 "+(rule.Enabled?"켰습니다.":"껐습니다.")); };
            row.Controls.Add(enabled);
            var remove=Theme.Button("삭제",false); remove.MinimumSize=new Size(64,32); remove.Height=32; remove.Margin=new Padding(0,7,0,0);
            remove.Click+=delegate { settings.Games.Remove(rule); Save(); ForceForeground(); BuildGames(); Notice(rule.Name+"을(를) 자동 잠금 목록에서 삭제했습니다."); };
            row.Controls.Add(remove);
            return row;
        }
        Image GameIcon(GameRule rule) {
            string key=rule.Path.Length>0?rule.Path:rule.Exe; Image image;
            if(!icons.TryGetValue(key,out image)) { image=WindowTools.IconFor(rule.Path); icons[key]=image; }
            return image;
        }
        void UpdateRecent() {
            if(recentApp==null || recentApp.IsDisposed) return;
            if(lastExternal==null) { SetText(recentApp,"최근 사용한 프로그램이 없습니다. 게임을 실행한 뒤 이 화면으로 돌아오세요."); recentAdd.Visible=false; return; }
            SetText(recentApp,"최근 사용한 프로그램:  "+lastExternalName+"  ("+lastExternal.Exe+")");
            bool registered=IsRegistered(lastExternal.Exe);
            recentAdd.Visible=true; recentAdd.Enabled=!registered; SetText(recentAdd,registered?"등록됨":"이 프로그램 추가");
        }
        void PickGame() {
            using(var picker=new AppPicker(settings.Games.Select(g=>g.Exe)))
                if(picker.ShowDialog(this)==DialogResult.OK && picker.Result!=null) AddGame(picker.Result.Exe,picker.Result.Path,WindowTools.RuleName(picker.Result));
        }
        void BrowseGame() {
            using(var dialog=new OpenFileDialog {Title="게임 실행 파일 선택",Filter="실행 파일 (*.exe)|*.exe",CheckFileExists=true})
                if(dialog.ShowDialog(this)==DialogResult.OK) AddGame(Path.GetFileName(dialog.FileName),dialog.FileName,WindowTools.ProgramName(dialog.FileName,Path.GetFileName(dialog.FileName)));
        }
        void AddRecentGame() { if(lastExternal!=null) AddGame(lastExternal.Exe,lastExternal.Path,lastExternalName); }
        void AddGame(string exe,string path,string name) {
            if(String.IsNullOrEmpty(exe)) return;
            if(String.Equals(exe,Path.GetFileName(Application.ExecutablePath),StringComparison.OrdinalIgnoreCase)) { Notice("MonitorLock 자체는 등록할 수 없습니다."); return; }
            if(IsRegistered(exe)) { Notice(name+"은(는) 이미 등록되어 있습니다."); return; }
            settings.Games.Add(new GameRule {Exe=exe,Path=path??"",Name=String.IsNullOrWhiteSpace(name)?Path.GetFileNameWithoutExtension(exe):name.Trim()});
            Save(); ForceForeground(); BuildGames();
            Notice(name+" 자동 잠금을 켰습니다. 게임 창으로 돌아가면 잠깁니다.");
        }
        void ForceForeground() { foregroundHandle=new IntPtr(-1); }
        // ---- Display presets ----
        void BuildPresets() {
            if(presetRow==null) return;
            presetRow.SuspendLayout();
            foreach(Control c in presetRow.Controls.Cast<Control>().ToArray()) c.Dispose(); presetRow.Controls.Clear();
            var label=Theme.Label("즐겨찾기",10,Theme.Muted); label.Margin=new Padding(0,10,12,0); presetRow.Controls.Add(label);
            foreach(var preset in settings.Presets) {
                var p=preset; bool missing=PresetLayout.Missing(p,monitors).Count>0;
                var button=Theme.Button(p.Name+(missing?" · 연결 안 됨":""),false);
                if(missing) button.ForeColor=Theme.Muted;
                string keys=Hotkeys.Text(BindingFor("preset|"+p.Id).Keys);
                tips.SetToolTip(button,PresetLayout.Summary(p,monitors)+(keys=="미지정"?"":"\n단축키: "+keys)+"\n우클릭: 편집 · 단축키 · 삭제");
                button.Click+=delegate { RunAction("preset|"+p.Id,true); };
                var menu=new ContextMenuStrip();
                menu.Items.Add("편집 (지금 화면 위치로 다시 저장)",null,delegate { EditPreset(p); });
                menu.Items.Add("단축키 지정",null,delegate { EditBinding("preset|"+p.Id); });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("삭제",null,delegate { DeletePreset(p); });
                button.ContextMenuStrip=menu;
                presetRow.Controls.Add(button);
            }
            var add=Theme.Button("+ 구성 저장",false); add.ForeColor=Theme.Accent; add.Click+=delegate { EditPreset(null); };
            tips.SetToolTip(add,"지금 화면 구성이나 원하는 모니터 조합을 즐겨찾기로 저장합니다.");
            presetRow.Controls.Add(add);
            foreach(Control c in presetRow.Controls) Theme.Fit(presetRow,c);
            presetRow.ResumeLayout();
        }
        void EditPreset(DisplayPreset existing) {
            var connected=monitors.ToList();
            var initial=existing==null?connected.Where(m=>m.Active).Select(m=>m.Id).ToList():existing.Monitors.Select(m=>m.Id).ToList();
            string primary=existing==null?connected.Where(m=>m.Active&&!m.Bounds.IsEmpty&&m.Bounds.X==0&&m.Bounds.Y==0).Select(m=>m.Id).FirstOrDefault():PresetLayout.Primary(existing).Id;
            string title=existing==null?"화면 구성 저장":"'"+existing.Name+"' 편집";
            string suggested=existing!=null?existing.Name:"구성 "+(settings.Presets.Count+1);
            using(var dialog=new PresetDialog(connected,DisplayName,title,suggested,initial,primary)) {
                if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                if(settings.Presets.Any(x=>x!=existing && String.Equals(x.Name,dialog.ResultName,StringComparison.CurrentCultureIgnoreCase))) { Notice("같은 이름의 구성이 이미 있습니다."); return; }
                var layout=PresetLayout.Build(connected,dialog.ResultChecked,dialog.ResultPrimary,DisplayName);
                var preset=existing??new DisplayPreset {Id=Guid.NewGuid().ToString("N").Substring(0,8)};
                preset.Name=dialog.ResultName; preset.Monitors=layout;
                if(existing==null) settings.Presets.Add(preset);
                Save(); BuildPresets(); BuildSettings();
                Notice("'"+preset.Name+"' 구성을 저장했습니다: "+PresetLayout.Summary(preset,monitors)+". 버튼을 누르면 적용합니다.");
            }
        }
        void DeletePreset(DisplayPreset preset) {
            if(MessageBox.Show(this,"'"+preset.Name+"' 구성을 삭제할까요?","MonitorLock",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
            settings.Presets.Remove(preset); settings.Bindings.RemoveAll(b=>b.Action=="preset|"+preset.Id);
            Save(); hotkeys.SetBindings(settings.Bindings); BuildPresets(); BuildSettings();
            Notice("'"+preset.Name+"' 구성을 삭제했습니다.");
        }
        void ApplyPreset(string id) {
            var preset=settings.Presets.FirstOrDefault(x=>x.Id==id);
            if(preset==null) return;
            var missing=PresetLayout.Missing(preset,monitors);
            if(missing.Count>0) throw new InvalidOperationException("'"+preset.Name+"' 구성의 "+String.Join(", ",missing.Select(m=>m.Name).ToArray())+" 모니터가 연결되어 있지 않습니다.");
            if(PresetLayout.Matches(preset,monitors)) { Notice("이미 '"+preset.Name+"' 구성입니다."); return; }
            var layout=preset.Monitors.Select(pm=>new Placement {Key=monitors.First(m=>m.Id==pm.Id).Key,X=pm.X,Y=pm.Y}).ToList();
            ChangeDisplay(delegate { Displays.ApplyLayout(layout); });
        }
        // ---- Actions ----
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
                    if(action=="emergency") temporaryHeld=false;
                    // A registered game in front would re-lock at once, so the request pauses it until the toggle key.
                    if(foregroundRule!=null && foreground!=null) pausedPid=foreground.Pid;
                    ApplyPolicy();
                    if(confirmation!=null) { confirmation.DialogResult=DialogResult.Cancel; confirmation.Close(); }
                    Toast(action=="emergency"?"긴급 해제: 마우스 잠금을 모두 풀었습니다.":"마우스 잠금을 해제했습니다.");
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
        // ---- Cursor policy ----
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
        void Identify() {
            foreach(var m in monitors.Where(x=>x.Active&&!x.Bounds.IsEmpty)) {
                var f=new Form {FormBorderStyle=FormBorderStyle.None,BackColor=Theme.Background,ForeColor=Theme.Accent,Size=new Size(210,155),StartPosition=FormStartPosition.Manual,Location=new Point(m.Bounds.X+40,m.Bounds.Y+40),TopMost=true,ShowInTaskbar=false};
                var l=new Label {Dock=DockStyle.Fill,Text=m.Number.ToString(),TextAlign=ContentAlignment.MiddleCenter,Font=Theme.Font(64,FontStyle.Bold)}; f.Controls.Add(l);
                var timer=new Timer {Interval=1800}; timer.Tick+=delegate { timer.Stop(); f.Close(); timer.Dispose(); }; f.Show(); timer.Start();
            }
        }
        static void SetText(Control c,string text) { if(c.Text!=text) c.Text=text; }
        // Runs every policy tick. Text is only assigned when it changes, so nothing repaints needlessly.
        void UpdateState() {
            if(status==null)return;
            var applied=monitors.FirstOrDefault(x=>x.Id==appliedId);
            string number=applied==null?"":applied.Number+"번";
            string unlock=Hotkeys.Text(BindingFor("unlock").Keys), tripText=Hotkeys.Text(BindingFor("trip").Keys);
            string state, info, short_;
            if(appliedSource==LockSource.Manual) { state=number+" 모니터에 수동 잠금 중"; info="창을 전환해도 유지됩니다. 해제: "+unlock; short_="수동 잠금 중"; }
            else if(appliedSource==LockSource.Auto) { state=GameName+" · 자동 잠금 중 ("+number+")"; info="다른 창으로 나가면 풀리고, 게임으로 돌아오면 다시 잠깁니다."; short_=GameName+" 자동 잠금"; }
            else if(trip!=null) { state="보조 화면 이용 중"; info=tripText+"를 다시 누르면 원래 위치로 돌아가 잠금을 복원합니다."; short_="보조 화면 이용 중"; }
            else if(temporaryHeld && (manualId.Length>0||autoMonitorId.Length>0)) { state="잠시 이동 허용 중"; info="키를 놓으면 다시 잠깁니다."; short_="잠시 이동 허용"; }
            else if(AutoPaused) { state=GameName+" · 자동 잠금 일시 중지"; info="잠금 / 해제 키("+Hotkeys.Text(BindingFor("toggle").Keys)+")를 누르면 다시 켜집니다."; short_="자동 잠금 일시 중지"; }
            else {
                state="마우스 자유 이동"; short_="자유 이동";
                int games=settings.Games.Count(g=>g.Enabled);
                info=games>0?"자동 잠금 게임 "+games+"개 · 등록한 게임 창으로 돌아가면 자동으로 잠깁니다.":"다른 모니터의 화면을 유지하면서 마우스만 잠급니다.";
            }
            SetText(status,state); SetText(detail,info);
            SetText(toggle,manualId.Length>0?"잠금 해제":"마우스 잠금");
            if(map.Locked!=appliedId) { map.Locked=appliedId; map.Invalidate(); }
            if(tray!=null) { string tip="MonitorLock · "+short_; if(tip.Length>63) tip=tip.Substring(0,63); if(tray.Text!=tip) tray.Text=tip; }
            SetText(tripKey,tripText);
            var selected=Selected;
            SetText(selectionInfo,(selected==null?"모니터를 선택하세요.":"선택: "+selected.Number+"번 · "+DisplayName(selected)+(selected.Active?" · "+selected.Bounds.Width+" × "+selected.Bounds.Height:" · 화면 출력 해제 상태"))+"\n긴급 해제: Ctrl + Alt + Pause   |   화면 전환은 15초 안에 확인하지 않으면 복구됩니다.");
        }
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
