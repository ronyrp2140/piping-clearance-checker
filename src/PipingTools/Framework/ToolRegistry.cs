using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace PipingTools.Framework
{
    /// <summary>Finds every ITool in PipingTools.dll and any PipingTools.*.dll beside it.</summary>
    public static class ToolRegistry
    {
        static List<ITool> _tools;
        /// <summary>Tools kept in the code but not shipped in this release (later / separate plugin).</summary>
        public static readonly HashSet<string> Later = new HashSet<string>(new[] { "PT_Mto", "PT_Bom" }, StringComparer.OrdinalIgnoreCase);

        public static IList<ITool> All
        {
            get
            {
                if (_tools == null) _tools = Discover();
                return _tools;
            }
        }

        static List<ITool> Discover()
        {
            var list = new List<ITool>();
            var asms = new List<Assembly> { typeof(ToolRegistry).Assembly };
            string dir = Path.GetDirectoryName(typeof(ToolRegistry).Assembly.Location);
            foreach (string f in Directory.GetFiles(dir, "PipingTools.*.dll"))
            {
                try { asms.Add(Assembly.LoadFrom(f)); }
                catch (Exception ex) { PtLog.Error("load " + f, ex); }
            }
            foreach (var a in asms)
            {
                Type[] types;
                try { types = a.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); PtLog.Write("partial type load " + a.GetName().Name + " (optional API missing?)"); }
                foreach (var t in types)
                {
                    if (t.IsAbstract || !typeof(ITool).IsAssignableFrom(t) || t.GetConstructor(Type.EmptyTypes) == null) continue;
                    try { var tool = (ITool)Activator.CreateInstance(t); if (!Later.Contains(tool.Id)) list.Add(tool); }
                    catch (Exception ex) { PtLog.Error("create " + t.FullName, ex); }
                }
            }
            PtLog.Write("Tools discovered: " + string.Join(", ", list.Select(x => x.Id + (x.IsAvailable ? "" : "(n/a)"))));
            return list;
        }

        public static ITool Find(string id)
        {
            return All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        public static void Run(string id)
        {
            var t = Find(id);
            if (t == null) { MessageBox.Show("Tool '" + id + "' is not installed.", "Piping Tools"); return; }
            if (!t.IsAvailable) { MessageBox.Show(t.Title + " is not available in this Navisworks product/version.", "Piping Tools"); return; }
            try { PtLog.Write("Run " + id); t.Run(); }
            catch (Exception ex)
            {
                PtLog.Error(id, ex);
                MessageBox.Show(t.Title + " failed:\n" + ex.Message + "\n\nDetails in " + PtLog.FilePath, "Piping Tools", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
