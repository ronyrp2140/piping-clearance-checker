using System;
using System.IO;
using System.Text;

namespace PipingTools.Framework
{
    public static class PtLog
    {
        public static string Dir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingTools");
                Directory.CreateDirectory(d);
                return d;
            }
        }
        public static string FilePath { get { return Path.Combine(Dir, "PipingTools.log"); } }

        public static void Write(string msg)
        {
            try
            {
                File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { /* logging must never break Navisworks */ }
        }

        public static void Error(string where, Exception ex)
        {
            Write("ERROR in " + where + ": " + ex);
        }
    }
}
