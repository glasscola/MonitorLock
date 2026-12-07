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
    // Game auto-lock tab.
    internal sealed partial class MainForm {
        void BuildGames() {
            gameRows.SuspendLayout();
            ClearRows(gameRows);
            var title=Theme.Label("게임에 들어가면 잠그고, 나가면 풀어요.",16,Theme.Text); title.Margin=new Padding(2,4,0,7); gameRows.Controls.Add(title);
            var intro=Theme.Label("등록한 게임 창이 앞에 있을 때만 그 화면에 잠급니다. 직접 켠 수동 잠금은 지금처럼 Alt+Tab 후에도 유지됩니다.",9,Theme.Muted); intro.Margin=new Padding(2,0,0,12); intro.MaximumSize=new Size(850,0); gameRows.Controls.Add(intro);
            var buttons=new FlowLayoutPanel {Width=850,Height=44,WrapContents=false,Margin=new Padding(0,0,0,8)};
            var pick=Theme.Button("+ 실행 중인 프로그램에서 추가",true); pick.Click+=delegate { PickGame(); }; buttons.Controls.Add(pick);
            var browse=Theme.Button("exe 파일 직접 찾기",false); browse.Click+=delegate { BrowseGame(); }; buttons.Controls.Add(browse);
            gameRows.Controls.Add(buttons);
            var recent=new FlowLayoutPanel {Width=850,Height=46,WrapContents=false,BackColor=Theme.Card,Margin=new Padding(0,0,0,14),Padding=new Padding(12,6,6,4)};
            recentApp=Theme.Label("",9.5f,Theme.Muted); recentApp.AutoSize=false; recentApp.Size=new Size(640,32); recentApp.TextAlign=ContentAlignment.MiddleLeft; recentApp.AutoEllipsis=true; recent.Controls.Add(recentApp);
            recentAdd=Theme.Button("이 프로그램 추가",false); recentAdd.MinimumSize=new Size(150,32); recentAdd.Height=32; recentAdd.Click+=delegate { if(Equals(recentAdd.Tag,true)) Notice("이미 자동 잠금에 등록된 프로그램입니다."); else AddRecentGame(); }; recent.Controls.Add(recentAdd);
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
            var enabled=Theme.Button(rule.Enabled?"자동 잠금 켜짐":"자동 잠금 꺼짐",rule.Enabled); enabled.MinimumSize=new Size(150,32); enabled.Height=32; enabled.Margin=new Padding(0,7,6,0);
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
            recentAdd.Visible=true; recentAdd.Tag=registered; recentAdd.ForeColor=registered?Theme.Accent:Theme.Text; recentAdd.Cursor=registered?Cursors.Default:Cursors.Hand; SetText(recentAdd,registered?"✓ 등록됨":"이 프로그램 추가");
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
    }
}
