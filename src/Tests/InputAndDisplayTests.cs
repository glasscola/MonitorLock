using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace MonitorLock {
    // Hotkey matching, recording, settings storage and display enumeration (v1).
    internal static partial class SelfTests {
        static void InputAndDisplayTests(Action<string,Action> test) {
            test("Native display structures match Windows ABI",delegate { Assert(Marshal.SizeOf(typeof(Native.Path))==72); Assert(Marshal.SizeOf(typeof(Native.Mode))==64); Assert(Marshal.SizeOf(typeof(Native.SourceName))==84); Assert(Marshal.SizeOf(typeof(Native.TargetName))==420); });
            test("General two-key chord and autorepeat",delegate {
                int fired=0; var h=new Hotkeys(); h.Bindings.Add(new Binding("test",120,65)); h.Fired=delegate { fired++; };
                h.Feed(120,true); h.Feed(65,true); h.Feed(65,true); Assert(fired==1); h.Feed(65,false); h.Feed(65,true); Assert(fired==2); h.Dispose();
            });
            test("Three arbitrary keys work in reverse order",delegate {
                int fired=0; var h=new Hotkeys(); h.Bindings.Add(new Binding("test",120,65,83)); h.Fired=delegate { fired++; };
                h.Feed(83,true); h.Feed(65,true); Assert(fired==0); h.Feed(120,true); Assert(fired==1);
            });
            test("Single key fires once until release",delegate { int count=0;var h=new Hotkeys();h.Bindings.Add(new Binding("test",119));h.Fired=delegate{count++;};h.Feed(119,true);h.Feed(119,true);Assert(count==1);h.Feed(119,false);h.Feed(119,true);Assert(count==2); });
            test("Async reconciliation does not retrigger a suppressed held key",delegate {int count=0;var h=new Hotkeys();h.Bindings.Add(new Binding("test",119));h.Fired=delegate{count++;};h.Feed(119,true);h.Reconcile();h.Feed(119,true);Assert(count==1);h.Feed(119,false);h.Feed(119,true);Assert(count==2);});
            test("Left and right modifiers normalize correctly",delegate { int count=0;var h=new Hotkeys();h.Bindings.Add(new Binding("test",17,18,76));h.Fired=delegate{count++;};h.Feed(163,true);h.Feed(164,true);h.Feed(76,true);Assert(count==1); });
            test("Temporary hold has separate start and release",delegate {
                var calls=new List<bool>();var h=new Hotkeys();h.Bindings.Add(new Binding("temporary",120,65));h.Fired=delegate(string a,bool p){calls.Add(p);};h.Feed(120,true);h.Feed(65,true);h.Feed(120,false);h.Feed(65,false);Assert(calls.SequenceEqual(new[]{true,false}));
            });
            test("Extra held keys do not accidentally activate",delegate {int count=0;var h=new Hotkeys();h.Bindings.Add(new Binding("test",120,65));h.Fired=delegate{count++;};h.Feed(87,true);h.Feed(120,true);h.Feed(65,true);Assert(count==0);});
            test("Prefix and duplicate conflicts rejected",delegate {var bindings=new[]{new Binding("one",120)};Assert(Hotkeys.Validate(new[]{120,65},"two",bindings)!=null);Assert(Hotkeys.Validate(new[]{120},"two",bindings)!=null);Assert(Hotkeys.Validate(new[]{121,65},"two",bindings)==null);});
            test("Reserved and oversized shortcuts rejected",delegate { Assert(Hotkeys.Validate(new[]{17,18,19},"x",new Binding[0])!=null);Assert(Hotkeys.Validate(new[]{91,65},"x",new Binding[0])!=null);Assert(Hotkeys.Validate(new[]{17,18,46},"x",new Binding[0])!=null);Assert(Hotkeys.Validate(new[]{1,2,3,4},"x",new Binding[0])!=null); });
            test("Recording suspends actions and captures arbitrary chords",delegate {int count=0;int[] recorded=null;var h=new Hotkeys();h.Bindings.Add(new Binding("test",120));h.Fired=delegate{count++;};h.Recorded=delegate(int[] k){recorded=k;};h.StartCapture();h.Feed(120,true);h.Feed(65,true);h.Feed(65,false);h.Feed(120,false);Assert(count==0);Assert(recorded.Contains(120)&&recorded.Contains(65));h.StopCapture();h.Feed(120,true);Assert(count==1);});
            test("Recording retains held keys across async reconciliation",delegate {int[] recorded=null;var h=new Hotkeys();h.Recorded=delegate(int[] k){recorded=k;};h.StartCapture();h.Feed(120,true);h.Feed(65,true);h.Reconcile();h.Feed(83,true);Assert(recorded.Length==3&&recorded.Contains(120)&&recorded.Contains(65)&&recorded.Contains(83));});
            test("Emergency key works during recording",delegate {int count=0;var h=new Hotkeys();h.Fired=delegate(string a,bool p){if(a=="emergency")count++;};h.StartCapture();h.Feed(162,true);h.Feed(164,true);h.Feed(19,true);Assert(count==1);});
            test("Settings save and reload retains physical display identity",delegate {var s=Settings.Defaults();s.Selected="test-monitor-identity";s.Bindings.Add(new Binding("custom",120,65,83));Storage.Save("test-settings.xml",s);var restored=Storage.Load<Settings>("test-settings.xml");Assert(restored.Selected==s.Selected);Assert(restored.Bindings.Last().Keys.SequenceEqual(new[]{120,65,83}));Storage.Delete("test-settings.xml");});
            test("Active display capture can be serialized without applying changes",delegate {var snapshot=Displays.Capture();Assert(snapshot.PathCount>0);Storage.Save("test-snapshot.xml",snapshot);var restored=Storage.Load<DisplaySnapshot>("test-snapshot.xml");Assert(restored.Paths.SequenceEqual(snapshot.Paths));Assert(restored.Modes.SequenceEqual(snapshot.Modes));Storage.Delete("test-snapshot.xml");});
            test("Connected display enumeration returns unique identities",delegate {var monitors=Displays.List();Assert(monitors.Count>0);Assert(monitors.Select(m=>m.Id).Distinct().Count()==monitors.Count);Assert(monitors.Where(m=>m.Active).Any(m=>m.Bounds.Width>0));});
        }
    }
}
