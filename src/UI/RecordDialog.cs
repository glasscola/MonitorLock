using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MonitorLock {
    internal class RecordDialog:Form {
        readonly Hotkeys keys;
        readonly string action;
        readonly List<Binding> bindings;
        readonly Label display,error;
        readonly Button save;
        public int[] Result;
        public RecordDialog(Hotkeys keys,string action,string title,List<Binding> bindings) {
            this.keys=keys; this.action=action; this.bindings=bindings;
            Theme.SetupForm(this); Text="단축키 설정 · "+title; ClientSize=new Size(530,300); FormBorderStyle=FormBorderStyle.FixedDialog; StartPosition=FormStartPosition.CenterParent; MinimizeBox=false; MaximizeBox=false;
            var titleLabel=Theme.Label(title,15,Theme.Text); titleLabel.Location=new Point(24,22); Controls.Add(titleLabel);
            var hint=Theme.Label("키나 마우스 휠·옆 버튼을 동시에 누른 뒤 모두 떼세요.\n최대 3개까지 가능합니다.",10,Theme.Muted); hint.Location=new Point(24,62); hint.MaximumSize=new Size(480,0); Controls.Add(hint);
            display=Theme.Label("키 입력 대기 중…",20,Theme.Accent); display.Location=new Point(24,118); display.MaximumSize=new Size(480,52); Controls.Add(display);
            error=Theme.Label("",9,Color.FromArgb(255,166,145)); error.AutoSize=false; error.Bounds=new Rectangle(24,173,480,62); Controls.Add(error);
            save=Theme.Button("저장",true); save.Location=new Point(275,246); save.Enabled=false; save.Click+=delegate { DialogResult=DialogResult.OK; Close(); }; Controls.Add(save);
            var cancel=Theme.Button("취소",false); cancel.Location=new Point(391,246); cancel.Click+=delegate { DialogResult=DialogResult.Cancel; Close(); }; Controls.Add(cancel);
            Shown+=delegate { keys.Recorded=OnRecorded; keys.StartCapture(); };
            FormClosed+=delegate { keys.StopCapture(); keys.Recorded=null; };
            Theme.Finish(this);
        }
        void OnRecorded(int[] captured) {
            if(IsDisposed) return;
            BeginInvoke((Action)delegate { if(IsDisposed)return; Result=captured; display.Text=Hotkeys.Text(captured); string problem=Hotkeys.Validate(captured,action,bindings); error.Text=problem??(captured.Any(Hotkeys.IsMouse)?"등록한 마우스 버튼은 다른 프로그램에 전달되지 않습니다.\n(예: 브라우저의 뒤로/앞으로)":"일반 문자 키는 게임이나 다른 프로그램의 입력과 겹칠 수 있습니다."); save.Enabled=problem==null; });
        }
    }
}
