using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace MonitorLock {
    public class Binding {
        public string Action = "";
        public int[] Keys = new int[0];
        public Binding() { }
        public Binding(string action, params int[] keys) { Action=action; Keys=keys; }
    }
    public class Settings {
        public const int CurrentVersion = 5;
        // Older files miss newer elements and load with the defaults below.
        public int Version = CurrentVersion;
        public string Selected = "";
        public bool CloseToTray = true;
        public bool Toasts = true;
        public string TripTarget = "";
        public bool TripFocus = true;
        public List<Binding> Bindings = new List<Binding>();
        public List<Alias> Aliases = new List<Alias>();
        public List<GameRule> Games = new List<GameRule>();
        public List<DisplayPreset> Presets = new List<DisplayPreset>();
        // Device paths of no-entry monitors (v5).
        public List<string> Blocked = new List<string>();
        public static Settings Defaults() {
            var s=new Settings();
            s.Bindings.Add(new Binding("toggle", 17, 18, 76));
            s.Bindings.Add(new Binding("unlock", 17, 18, 85));
            s.Bindings.Add(new Binding("current", 17, 18, 67));
            s.Bindings.Add(new Binding("extend", 17, 18, 69));
            s.Bindings.Add(new Binding("temporary"));
            s.Bindings.Add(new Binding("trip"));
            s.Bindings.Add(new Binding("block"));
            return s;
        }
    }
    // Matched by executable file name so game updates that move the install folder keep working.
    public class GameRule {
        public string Exe = "";
        public string Path = "";
        public string Name = "";
        public string Monitor = "";
        public bool Enabled = true;
    }
    // A saved display layout. Monitors are identified by device path, which survives reboots; the primary sits at (0,0).
    public class DisplayPreset {
        public string Id = "";
        public string Name = "";
        public List<PresetMonitor> Monitors = new List<PresetMonitor>();
    }
    public class PresetMonitor {
        public string Id = "";
        public string Name = "";
        public int X, Y, Width, Height;
    }
    public class Alias { public string Id=""; public string Name=""; }
    internal static class Storage {
        public static string DirectoryPath;
        public static string FilePath(string name) { return Path.Combine(DirectoryPath, name); }
        public static T Load<T>(string name) where T:class {
            try { using(var f=File.OpenRead(FilePath(name))) return (T)new XmlSerializer(typeof(T)).Deserialize(f); }
            catch { return null; }
        }
        public static void Save<T>(string name, T value) {
            string target=FilePath(name), temp=target+".tmp";
            Directory.CreateDirectory(DirectoryPath);
            using(var f=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None)) { new XmlSerializer(typeof(T)).Serialize(f,value); f.Flush(true); }
            if(File.Exists(target)) File.Replace(temp,target,null); else File.Move(temp,target);
        }
        public static void Delete(string name) { try { File.Delete(FilePath(name)); } catch { } }
        // Falls back to %LOCALAPPDATA%\MonitorLock when the program folder is read-only.
        public static void Log(string message) {
            string line=DateTime.Now.ToString("s")+" "+message+Environment.NewLine;
            try { Directory.CreateDirectory(DirectoryPath); File.AppendAllText(FilePath("MonitorLock.log"),line); return; } catch { }
            try { string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MonitorLock"); Directory.CreateDirectory(dir); File.AppendAllText(Path.Combine(dir,"MonitorLock.log"),line); } catch { }
        }
    }
}
