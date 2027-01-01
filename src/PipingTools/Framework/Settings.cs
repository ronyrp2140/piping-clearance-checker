using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PipingTools.Framework
{
    /// <summary>Tiny key=value settings file in %APPDATA%\PipingTools\settings.ini.</summary>
    public static class Settings
    {
        static Dictionary<string, string> _v;
        static string PathFile
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PipingTools");
                Directory.CreateDirectory(d);
                return Path.Combine(d, "settings.ini");
            }
        }
        static void Load()
        {
            if (_v != null) return;
            _v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(PathFile))
                    foreach (var l in File.ReadAllLines(PathFile))
                    {
                        int i = l.IndexOf('=');
                        if (i > 0) _v[l.Substring(0, i)] = l.Substring(i + 1).Replace("\\n", "\n");
                    }
            }
            catch (Exception ex) { PtLog.Error("Settings.Load", ex); }
        }
        public static string Get(string key, string def)
        {
            Load();
            string v;
            return _v.TryGetValue(key, out v) ? v : def;
        }
        public static void Set(string key, string value)
        {
            Load();
            _v[key] = value ?? "";
            try
            {
                var sb = new StringBuilder();
                foreach (var kv in _v) sb.AppendLine(kv.Key + "=" + kv.Value.Replace("\r", "").Replace("\n", "\\n"));
                File.WriteAllText(PathFile, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex) { PtLog.Error("Settings.Set", ex); }
        }
    }
}
