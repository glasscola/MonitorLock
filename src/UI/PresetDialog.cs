using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MonitorLock {
    internal class PresetDialog:Form {
        readonly TextBox name;
        readonly List<CheckBox> checks=new List<CheckBox>();
        readonly List<RadioButton> primaries=new List<RadioButton>();
        readonly List<MonitorInfo> monitors;
        readonly Button save;
        public string ResultName, ResultPrimary;
        public List<string> ResultChecked;
        public PresetDialog(List<MonitorInfo> monitors,Func<MonitorInfo,string> display,string title,string initialName,ICollection<string> initialChecked,string initialPrimary) {
            this.monitors=monitors;
            Theme.SetupForm(this); Text="화면 구성 즐겨찾기"; ClientSize=new Size(580,290+monitors.Count*44); FormBorderStyle=FormBorderStyle.FixedDialog; StartPosition=FormStartPosition.CenterParent; MinimizeBox=false; MaximizeBox=false;
            var titleLabel=Theme.Label(title,15,Theme.Text); titleLabel.Location=new Point(24,20); Controls.Add(titleLabel);
            var hint=Theme.Label("켤 모니터와 주 모니터를 고르세요. 지금 켜져 있는 모니터는 현재 위치 그대로, 꺼져 있는 모니터는 오른쪽에 붙여 저장합니다.",9.5f,Theme.Muted); hint.Location=new Point(24,58); hint.MaximumSize=new Size(530,0); Controls.Add(hint);
            var nameLabel=Theme.Label("이름",10,Theme.Text); nameLabel.Location=new Point(24,118); Controls.Add(nameLabel);
            name=new TextBox {Location=new Point(84,113),Width=260,BackColor=Theme.Card,ForeColor=Theme.Text,BorderStyle=BorderStyle.FixedSingle,Font=Theme.Font(11,FontStyle.Regular),MaxLength=24,Text=initialName}; Controls.Add(name);
            var example=Theme.Label("예: 작업용, 게임용, TV용",9,Theme.Muted); example.Location=new Point(356,118); Controls.Add(example);
            int y=168;
            foreach(var m in monitors) {
                var check=new CheckBox {Text=m.Number+"번 · "+display(m)+(m.Active&&!m.Bounds.IsEmpty?"  ("+m.Bounds.Width+" × "+m.Bounds.Height+")":"  (지금 꺼짐)"),Location=new Point(24,y),AutoSize=true,ForeColor=Theme.Text,Checked=initialChecked.Contains(m.Id)};
                var primary=new RadioButton {Text="주 모니터",Location=new Point(440,y),AutoSize=true,ForeColor=Theme.Text,Checked=m.Id==initialPrimary};
                check.CheckedChanged+=delegate { Sync(); }; primary.CheckedChanged+=delegate { Sync(); };
                checks.Add(check); primaries.Add(primary); Controls.Add(check); Controls.Add(primary); y+=44;
            }
            name.TextChanged+=delegate { Sync(); };
            save=Theme.Button("저장",true); save.Location=new Point(326,y+36); save.Click+=delegate { Accept(); }; Controls.Add(save);
            var cancel=Theme.Button("취소",false); cancel.Location=new Point(442,y+36); cancel.Click+=delegate { DialogResult=DialogResult.Cancel; Close(); }; Controls.Add(cancel);
            AcceptButton=save; CancelButton=cancel;
            Sync();
            Theme.Finish(this);
        }
        // The primary must be one of the checked monitors; saving needs a name and at least one monitor.
        void Sync() {
            for(int i=0;i<checks.Count;i++) { primaries[i].Enabled=checks[i].Checked; if(!checks[i].Checked && primaries[i].Checked) primaries[i].Checked=false; }
            if(!primaries.Any(r=>r.Checked)) { int first=checks.FindIndex(c=>c.Checked); if(first>=0) primaries[first].Checked=true; }
            save.Enabled=name.Text.Trim().Length>0 && checks.Any(c=>c.Checked);
        }
        void Accept() {
            ResultName=name.Text.Trim();
            ResultChecked=monitors.Where((m,i)=>checks[i].Checked).Select(m=>m.Id).ToList();
            int p=primaries.FindIndex(r=>r.Checked); ResultPrimary=p>=0?monitors[p].Id:ResultChecked.FirstOrDefault();
            DialogResult=DialogResult.OK; Close();
        }
    }
}
