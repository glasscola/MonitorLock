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
    // Display presets (v3).
    internal sealed partial class MainForm {
        void BuildPresets() {
            if(presetRow==null) return;
            presetRow.SuspendLayout();
            ClearRows(presetRow);
            var label=Theme.Label("즐겨찾기",10,Theme.Muted); label.Margin=new Padding(0,10,12,0); presetRow.Controls.Add(label);
            foreach(var preset in settings.Presets) {
                var p=preset; bool missing=PresetLayout.Missing(p,monitors).Count>0;
                var button=Theme.Button(p.Name+(missing?" · 연결 안 됨":""),false);
                button.AutoEllipsis=true; button.Tag=0;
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
            add.Visible=settings.Presets.Count<MaxPresets;
            tips.SetToolTip(add,"지금 화면 구성이나 원하는 모니터 조합을 즐겨찾기로 저장합니다.");
            presetRow.Controls.Add(add);
            foreach(Control c in presetRow.Controls) Theme.Fit(presetRow,c);
            presetRow.ResumeLayout();
            // Remember each button's natural (auto-sized, DPI-scaled) width before any shrinking.
            foreach(var b in presetRow.Controls.OfType<Button>().Where(x=>x.Tag is int)) b.Tag=b.Width;
            FitPresetButtons();
        }
        const int MaxPresets=6;
        // Names keep their full width while the row has room; only when it would overflow the card do the buttons share the space (with "…").
        void FitPresetButtons() {
            if(presetRow==null || presetRow.Parent==null) return;
            var buttons=presetRow.Controls.OfType<Button>().Where(b=>b.Tag is int).ToList();
            if(buttons.Count==0) return;
            float scale=presetRow.DeviceDpi/96f;
            int fixedWidth=presetRow.Controls.Cast<Control>().Where(c=>!buttons.Contains(c)&&c.Visible).Sum(c=>c.Width+c.Margin.Horizontal);
            int available=presetRow.Parent.ClientSize.Width-presetRow.Left-(int)(16*scale)-fixedWidth-buttons.Sum(b=>b.Margin.Horizontal);
            int share=Math.Max((int)(80*scale),available/buttons.Count);
            presetRow.SuspendLayout();
            foreach(var b in buttons) {
                int natural=(int)b.Tag;
                if(natural>share) { b.AutoSize=false; b.Width=share; } else if(!b.AutoSize) b.AutoSize=true;
            }
            presetRow.ResumeLayout();
        }
        string UniquePresetName() { for(int i=settings.Presets.Count+1;;i++) { string n="구성 "+i; if(!settings.Presets.Any(x=>String.Equals(x.Name,n,StringComparison.CurrentCultureIgnoreCase))) return n; } }
        void EditPreset(DisplayPreset existing) {
            if(existing==null && settings.Presets.Count>=MaxPresets) { Notice("화면 구성은 "+MaxPresets+"개까지 저장할 수 있습니다. 쓰지 않는 구성을 우클릭해 삭제하세요."); return; }
            var connected=monitors.ToList();
            var initial=existing==null?connected.Where(m=>m.Active).Select(m=>m.Id).ToList():existing.Monitors.Select(m=>m.Id).ToList();
            string primary=existing==null?connected.Where(m=>m.Active&&!m.Bounds.IsEmpty&&m.Bounds.X==0&&m.Bounds.Y==0).Select(m=>m.Id).FirstOrDefault():PresetLayout.Primary(existing).Id;
            string title=existing==null?"화면 구성 저장":"'"+existing.Name+"' 편집";
            string suggested=existing!=null?existing.Name:UniquePresetName();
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
    }
}
