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
        public string Selected = "";
        public bool CloseToTray = true;
        public bool Toasts = true;
        public List<Binding> Bindings = new List<Binding>();
        public List<Alias> Aliases = new List<Alias>();
        public static Settings Defaults() {
            var s=new Settings();
            s.Bindings.Add(new Binding("toggle", 17, 18, 76));
            s.Bindings.Add(new Binding("unlock", 17, 18, 85));
            s.Bindings.Add(new Binding("current", 17, 18, 67));
            s.Bindings.Add(new Binding("extend", 17, 18, 69));
            s.Bindings.Add(new Binding("temporary"));
            return s;
        }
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
        public static void Log(string message) { try { File.AppendAllText(FilePath("MonitorLock.log"),DateTime.Now.ToString("s")+" "+message+Environment.NewLine); } catch { } }
    }
}
