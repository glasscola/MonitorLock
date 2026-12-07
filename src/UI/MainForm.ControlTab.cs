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
    // Control tab: layout, monitor list, identification and the status texts.
    internal sealed partial class MainForm {
        void BuildUI() {
            var header=new Panel {Dock=DockStyle.Top,Height=120,Padding=new Padding(26,20,26,12)};
            var title=Theme.Label("MonitorLock",25,Theme.Text); title.Font=Theme.Font(25,FontStyle.Bold); title.Location=new Point(26,15); header.Controls.Add(title);
            var tagline=Theme.Label("게임에 집중하세요. 마우스는 선택한 화면 안에.",10,Theme.Muted); tagline.Location=new Point(29,78); header.Controls.Add(tagline);
            var version=Theme.Label("WINDOWS 10 / 11   ·   v6",9,Theme.Muted); version.Location=new Point(700,35); header.Controls.Add(version);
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
            var reload=Theme.Button("새로고침",false); reload.Click+=delegate { Try(delegate { RefreshMonitors(); Notice("모니터 목록을 새로고침했습니다."); }); }; selectedRow.Controls.Add(reload);
            blockButton=Theme.Button("진입 금지",false); blockButton.Click+=delegate { if(Selected==null) { Notice("모니터를 먼저 선택하세요."); return; } Try(delegate { ToggleBlock(Selected.Id); }); }; selectedRow.Controls.Add(blockButton);
            tips.SetToolTip(blockButton,"선택한 모니터에 마우스가 들어가지 못하게 합니다. 잠금과 다녀오기 키는 그대로 동작합니다.");
            layout.Controls.Add(selectedRow,0,2);
            var output=new Panel {Dock=DockStyle.Fill,BackColor=Theme.Card,Margin=new Padding(0,0,0,10)};
            var outputTitle=Theme.Label("화면 출력",11,Theme.Text); outputTitle.Font=Theme.Font(11,FontStyle.Bold); outputTitle.Location=new Point(17,11); output.Controls.Add(outputTitle);
            var outputButtons=new FlowLayoutPanel {Location=new Point(17,41),Height=42,Width=820,WrapContents=false};
            var only=Theme.Button("선택한 모니터에만 표시",false); only.Click+=delegate { RunAction("only",true); }; outputButtons.Controls.Add(only);
            var extend=Theme.Button("모든 모니터 사용 (확장)",false); extend.Click+=delegate { RunAction("extend",true); }; outputButtons.Controls.Add(extend);
            var restore=Theme.Button("이전 화면 구성 복원",false); restore.Click+=delegate { RunAction("restore",true); }; outputButtons.Controls.Add(restore);
            output.Controls.Add(outputButtons);
            presetRow=new FlowLayoutPanel {Location=new Point(17,90),Height=44,Width=1100,WrapContents=false};
            output.Resize+=delegate { FitPresetButtons(); };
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
        void Identify() {
            foreach(var m in monitors.Where(x=>x.Active&&!x.Bounds.IsEmpty)) {
                var f=new Form {FormBorderStyle=FormBorderStyle.None,BackColor=Theme.Background,ForeColor=Theme.Accent,Size=new Size(210,155),StartPosition=FormStartPosition.Manual,Location=new Point(m.Bounds.X+40,m.Bounds.Y+40),TopMost=true,ShowInTaskbar=false};
                var l=new Label {Dock=DockStyle.Fill,Text=m.Number.ToString(),TextAlign=ContentAlignment.MiddleCenter,Font=Theme.Font(64,FontStyle.Bold)}; f.Controls.Add(l);
                var timer=new Timer {Interval=1800}; timer.Tick+=delegate { timer.Stop(); f.Close(); timer.Dispose(); }; f.Show(); timer.Start();
            }
        }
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
                if(BarriersOn) { state="마우스 자유 이동 · "+BlockedNames+" 진입 금지"; short_="자유 이동 · 진입 금지 "+BlockedNames; }
                else if(blockPaused && BlockedMonitors.Count>0) { info="진입 금지가 잠시 꺼져 있습니다. 진입 금지 켜기 / 끄기 키나 트레이 메뉴로 다시 켭니다."; }
            }
            SetText(status,state); SetText(detail,info);
            SetText(toggle,manualId.Length>0?"잠금 해제":"마우스 잠금");
            if(map.Locked!=appliedId) { map.Locked=appliedId; map.Invalidate(); }
            string blockNote=blockPaused?"꺼짐":"대기";
            string blockedKey=String.Join(";",settings.Blocked.ToArray())+(BarriersOn?"":"|"+blockNote);
            if(map.BlockedKey!=blockedKey) { map.Blocked=new HashSet<string>(settings.Blocked); map.BlockPaused=!BarriersOn; map.BlockNote=blockNote; map.BlockedKey=blockedKey; map.Invalidate(); }
            SetText(blockButton,Selected!=null&&IsBlocked(Selected.Id)?"진입 금지 해제":"진입 금지");
            if(tray!=null) { string tip="MonitorLock · "+short_; if(tip.Length>63) tip=tip.Substring(0,63); if(tray.Text!=tip) tray.Text=tip; }
            SetText(tripKey,tripText);
            var selected=Selected;
            SetText(selectionInfo,(selected==null?"모니터를 선택하세요.":"선택: "+selected.Number+"번 · "+DisplayName(selected)+(selected.Active?" · "+selected.Bounds.Width+" × "+selected.Bounds.Height:" · 화면 출력 해제 상태"))+"\n긴급 해제: Ctrl + Alt + Pause   |   화면 전환은 15초 안에 확인하지 않으면 복구됩니다.");
        }
    }
}
