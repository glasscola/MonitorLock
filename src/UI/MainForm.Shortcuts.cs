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
    // Shortcut and settings tab.
    internal sealed partial class MainForm {
        string ActionName(string action) {
            switch(action) { case "toggle":return "선택 모니터 잠금 / 해제"; case "unlock":return "잠금 해제 전용"; case "current":return "현재 마우스가 있는 모니터 잠금"; case "extend":return "모든 모니터 사용 (확장)"; case "only":return "선택한 모니터에만 표시"; case "restore":return "이전 화면 구성 복원"; case "temporary":return "누르는 동안 잠시 이동 허용"; case "trip":return "보조 화면 다녀오기 / 돌아오기"; case "block":return "진입 금지 켜기 / 끄기"; }
            if(action.StartsWith("preset|")) { var preset=settings.Presets.FirstOrDefault(x=>"preset|"+x.Id==action); if(preset!=null) return "'"+preset.Name+"' 구성 적용"; }
            foreach(var m in monitors) { if(action=="only|"+m.Id) return m.Number+"번에만 표시"; if(action=="lock|"+m.Id)return m.Number+"번 모니터 잠금"; if(action=="block|"+m.Id)return m.Number+"번 진입 금지 설정 / 해제"; }
            return "연결되지 않은 모니터의 설정";
        }
        void BuildSettings() {
            shortcutRows.SuspendLayout();
            ClearRows(shortcutRows);
            var title=Theme.Label("누르고, 등록하고, 바로 사용하세요.",16,Theme.Text); title.Margin=new Padding(2,4,0,7); shortcutRows.Controls.Add(title);
            var intro=Theme.Label("전역 단축키는 다른 창에서도 작동합니다. 키보드 키와 마우스 휠·옆 버튼을 쓸 수 있으며, 게임별 확인이 필요합니다.",9,Theme.Muted); intro.Margin=new Padding(2,0,0,6); shortcutRows.Controls.Add(intro);
            var perMonitor=new List<string>();
            foreach(var m in monitors) { perMonitor.Add("only|"+m.Id); perMonitor.Add("lock|"+m.Id); perMonitor.Add("block|"+m.Id); }
            var sections=new[] {
                new KeyValuePair<string,List<string>>("마우스 잠금",new List<string>{"toggle","unlock","current","temporary"}),
                new KeyValuePair<string,List<string>>("보조 화면",new List<string>{"trip"}),
                new KeyValuePair<string,List<string>>("진입 금지",new List<string>{"block"}),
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
    }
}
