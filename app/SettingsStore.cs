// Loads and saves the settings file, and keeps a small log. Both live in %APPDATA%\Never60Hz.
using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PCMonitor
{
    public static class SettingsStore
    {
        static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Id);
        static readonly string FilePath = Path.Combine(Dir, "settings.json"), LogPath = Path.Combine(Dir, "log.txt");
        static readonly object logLock = new object();
        public static bool ReadOnly;      // demo mode never touches the real file

        public static Settings Load(out bool first)
        {
            first = !File.Exists(FilePath);
            Settings s = null;
            if (!first && !ReadOnly)
            {
                try { s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath, Encoding.UTF8)); }
                catch (Exception ex)
                {
                    Log("Settings could not be read, starting fresh. The old file is kept as settings.broken.json. " + ex.Message);
                    try { File.Copy(FilePath, Path.Combine(Dir, "settings.broken.json"), true); } catch { }
                }
            }
            s = s ?? new Settings();
            s.Repair();
            return s;
        }

        public static void Save(Settings s)
        {
            if (ReadOnly) return;
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(s), new UTF8Encoding(false));
                // Swap the finished file in, so a power cut never leaves half a file.
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch (Exception ex) { Log("Settings could not be saved: " + ex.Message); }
        }

        public static void Log(string text)
        {
            lock (logLock)
            {
                try
                {
                    Directory.CreateDirectory(Dir);
                    if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 256 * 1024) File.Delete(LogPath);
                    File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine);
                }
                catch { }
            }
        }
    }
}
