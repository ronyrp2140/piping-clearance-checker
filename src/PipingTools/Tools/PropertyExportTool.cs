using Cursor = System.Windows.Forms.Cursor;
using Cursors = System.Windows.Forms.Cursors;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Navisworks.Api;
using PipingTools.Framework;

namespace PipingTools.Tools
{
    public static class Guess
    {
        // exact property names first (AVEVA PDMS/E3D, Plant 3D, SP3D/Revit style), then loose hints
        static readonly string[][] Wanted =
        {
            new[]{ "PSPE", "Spec", "Piping Spec", "Pipe Spec", "Specification", "Spec Name" },
            new[]{ "BORE", "HBOR", ":COMPBORE", "Size", "Nominal Size", "NPS", "Nominal Diameter", "DN" },
            new[]{ "TYPE", "Component Type", "Part Family", "Type" },
            new[]{ "AREA", "Area", "Zone", "Unit" },
            new[]{ ":PIDNO", "P&ID", "PID", "P&ID Number" },
            new[]{ "DESC", "Description", "Part Description" },
            new[]{ "LENG", "Length" },
        };
        static bool Junk(string cat) { return cat.StartsWith("Geometry", StringComparison.OrdinalIgnoreCase) || cat.StartsWith("Transform", StringComparison.OrdinalIgnoreCase) || cat.StartsWith("Material", StringComparison.OrdinalIgnoreCase) || cat.StartsWith("*"); }

        public static List<string> Useful(IList<string> keys, int max = 8)
        {
            var r = new List<string>();
            string line = LineNo(keys);
            if (line.Length > 0) r.Add(line);
            foreach (var group in Wanted)
            {
                if (r.Count >= max) break;
                foreach (var w in group)
                {
                    var k = keys.FirstOrDefault(x => { string c, p; NwProps.Split(x, out c, out p); return !Junk(c) && string.Equals(p, w, StringComparison.OrdinalIgnoreCase); });
                    if (k != null) { if (!r.Contains(k)) r.Add(k); break; }
                }
            }
            return r;
        }
        public static string LineNo(IList<string> keys)
        {
            return keys.FirstOrDefault(k => k.EndsWith("|Line Number", StringComparison.OrdinalIgnoreCase) || k.EndsWith("|Line Number Tag", StringComparison.OrdinalIgnoreCase) || k.EndsWith("|LineNumberTag", StringComparison.OrdinalIgnoreCase) || k.EndsWith("|Line No", StringComparison.OrdinalIgnoreCase))
                ?? (keys.Contains(NwProps.AutoLine) ? NwProps.AutoLine : "");
        }
        /// <summary>First key whose property name equals one of the names (ignores Geometry/Material categories).</summary>
        public static string Pick(IList<string> keys, params string[] names)
        {
            foreach (var w in names)
            {
                var k = keys.FirstOrDefault(x => { string c, p; NwProps.Split(x, out c, out p); return !Junk(c) && string.Equals(p, w, StringComparison.OrdinalIgnoreCase); });
                if (k != null) return k;
            }
            return "";
        }

        public static List<string> Saved(string setting, IList<string> keys, List<string> fallback)
        {
            var s = Settings.Get(setting, "");
            if (s.Length == 0) return fallback;
            return s.Split('\n').Where(x => x.Length > 0).ToList();
        }
    }

    public sealed class PropertyExportTool : PageToolBase
    {
        public override string Id { get { return "PT_PropExport"; } }
        public override string Title { get { return "Property Export"; } }
        public override string Group { get { return "Properties"; } }
        public override string Description { get { return "Export chosen properties of selected (or all) items to an Excel-ready CSV, one row per item."; } }

        public static int Export(string path, IList<ModelItem> items, IList<string> keys, bool inherit)
        {
            var headers = new List<string> { "Model", "Item Name", "Hierarchy Path" };
            headers.AddRange(keys.Select(k => k.Replace("|", " : ")));
            using (var csv = new CsvStream(path, headers))
            using (var pr = new PtProgress("Piping Tools - Property Export", items.Count))
            {
                var r = new List<string>(keys.Count + 3);
                foreach (var it in items)
                {
                    if (!pr.Step()) break;
                    r.Clear();
                    r.Add(NwProps.ModelFile(it)); r.Add(it.DisplayName ?? ""); r.Add(NwProps.PathOf(it));
                    foreach (var k in keys) r.Add(NwProps.Value(it, k, inherit));
                    csv.Row(r);
                }
                return csv.Rows;
            }
        }

        public override PtPage CreatePage()
        {
            var pg = new PtPage(Title, "Tick properties, then Export. One CSV row per part. Opens in Excel.");
            var scope = new ScopeRow(pg, "export");
            var geo = pg.AddRow("", new CheckBox { Text = "Only parts with geometry", Checked = true, AutoSize = true });
            var keys = ModelKeys.Get();
            var pick = pg.AddRow("Columns", new PropChecklist(keys, Guess.Saved("export.keys", keys, Guess.Useful(keys))), 320);
            pg.AddButton("Export CSV...", () =>
            {
                var chosen = pick.Checked;
                if (chosen.Count == 0) { pg.SetStatus("Tick at least one property.", true); return; }
                var items = scope.Items(pg, geo.Checked);
                if (items == null) return;
                string path = PtPage.AskSave("PropertyExport_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv");
                if (path == null) return;
                Settings.Set("export.keys", string.Join("\n", chosen));
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int n = Export(path, items, chosen, scope.Inherit.Checked);
                pg.Finished(n + " of " + items.Count + " parts exported in " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s" + (n < items.Count ? " (cancelled)" : ""), path);
            }, true);
            pg.AddButton("Select scope", () => { var it = scope.Items(pg, geo.Checked); if (it != null) { NwProps.Select(it); pg.SetStatus(it.Count + " parts selected."); } });
            return pg;
        }
    }
}
