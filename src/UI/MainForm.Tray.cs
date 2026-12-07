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
    // Tray icon and its menu.
    internal sealed partial class MainForm {
        void BuildTray() {
            var menu=new ContextMenuStrip();
            menu.Items.Add("MonitorLock 열기",null,delegate { ShowMain(); });
            menu.Items.Add("선택 모니터 잠금 / 해제",null,delegate { RunAction("toggle",true); });
            menu.Items.Add("마우스 잠금 해제",null,delegate { RunAction("unlock",true); });
            menu.Items.Add("모든 모니터 사용",null,delegate { RunAction("extend",true); });
            trayPresets=new ToolStripMenuItem("화면 구성"); menu.Items.Add(trayPresets);
            trayBlock=new ToolStripMenuItem("진입 금지 잠시 끄기",null,delegate { RunAction("block",true); }); menu.Items.Add(trayBlock);
            menu.Items.Add(new ToolStripSeparator());
            trayAddGame=new ToolStripMenuItem("방금 사용한 게임을 자동 잠금에 추가",null,delegate { AddRecentGame(); }); menu.Items.Add(trayAddGame);
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("완전히 종료",null,delegate { quitting=true; Close(); });
            menu.Opening+=delegate {
                trayBlock.Visible=settings.Blocked.Count>0; trayBlock.Text=blockPaused?"진입 금지 다시 켜기 ("+BlockedNames+")":"진입 금지 잠시 끄기 ("+BlockedNames+")";
                trayPresets.DropDownItems.Clear();
                foreach(var preset in settings.Presets) { string id=preset.Id; trayPresets.DropDownItems.Add(preset.Name+"  ·  "+PresetLayout.Summary(preset,monitors),null,delegate { RunAction("preset|"+id,true); }); }
                if(settings.Presets.Count==0) trayPresets.DropDownItems.Add(new ToolStripMenuItem("저장한 구성이 없습니다") {Enabled=false});
                if(lastExternal==null) { trayAddGame.Text="방금 사용한 게임을 자동 잠금에 추가"; trayAddGame.Enabled=false; }
                else if(IsRegistered(lastExternal.Exe)) { trayAddGame.Text="자동 잠금 등록됨: "+lastExternalName; trayAddGame.Enabled=false; }
                else { trayAddGame.Text="자동 잠금에 추가: "+lastExternalName; trayAddGame.Enabled=true; }
            };
            tray=new NotifyIcon {Icon=Program.AppIcon,Text="MonitorLock · 자유 이동",Visible=true,ContextMenuStrip=menu}; tray.DoubleClick+=delegate { ShowMain(); };
        }
    }
}
