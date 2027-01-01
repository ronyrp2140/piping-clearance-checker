using Cursor = System.Windows.Forms.Cursor;
using Cursors = System.Windows.Forms.Cursors;
using View = System.Windows.Forms.View;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Navisworks.Api;
using PipingTools.Framework;

namespace PipingTools.Tools
{
    public sealed class ModelCheckTool : PageToolBase
    {
        public override string Id { get { return "PT_ModelCheck"; } }
        public override string Title { get { return "Model Check"; } }
        public override string Group { get { return "Checks"; } }
        public override string Description { get { return "Find parts with missing/blank required properties (Line No, Spec, Size...). CSV report, selects offenders, optional selection set."; } }

        public sealed class Result { public int Checked; public List<ModelItem> Bad = new List<ModelItem>(); public Dictionary<string, int> PerKey = new Dictionary<string, int>(); }

        public static Result Check(string path, IList<ModelItem> items, IList<string> required, bool inherit)
        {
            var res = new Result { Checked = 0 };
            foreach (var k in required) res.PerKey[k] = 0;
            // problem rows go to a temp file first so the summary can sit at the top without holding 50k rows in memory
            string tmp = path == null ? null : path + ".rows.tmp";
            using (var rows = tmp == null ? null : new CsvStream(tmp, new[] { "x" }))
            using (var pr = new PtProgress("Piping Tools - Model Check", items.Count))
            {
                var missing = new List<string>();
                foreach (var it in items)
                {
                    if (!pr.Step()) break;
                    res.Checked++;
                    missing.Clear();
                    foreach (var k in required) if (NwProps.Value(it, k, inherit).Length == 0) missing.Add(k);
                    if (missing.Count == 0) continue;
                    res.Bad.Add(it);
                    foreach (var m in missing) res.PerKey[m]++;
                    if (rows != null) rows.Row(new List<string> { NwProps.ModelFile(it), it.DisplayName ?? "", NwProps.PathOf(it), string.Join("; ", missing.Select(x => x.Replace("*Piping|", "").Replace("|", " : "))), missing.Count.ToString() });
                }
            }
            if (path != null)
            {
                using (var csv = new CsvStream(path, new[] { "Model", "Item Name", "Hierarchy Path", "Missing properties", "Missing count" }))
                {
                    csv.Row(new List<string> { "SUMMARY", "Items checked: " + res.Checked + (res.Checked < items.Count ? " (cancelled)" : ""), "Items with problems: " + res.Bad.Count, "", "" });
                    foreach (var kv in res.PerKey) csv.Row(new List<string> { "", "Missing " + kv.Key.Replace("*Piping|", "").Replace("|", " : "), kv.Value.ToString(), "", "" });
                    csv.Row(new List<string> { "", "", "", "", "" });
                }
                // append the rows (skip their dummy header line)
                using (var outp = new System.IO.StreamWriter(path, true, new System.Text.UTF8Encoding(false)))
                using (var inp = new System.IO.StreamReader(tmp))
                {
                    inp.ReadLine();
                    string l; while ((l = inp.ReadLine()) != null) outp.WriteLine(l);
                }
                try { System.IO.File.Delete(tmp); } catch { }
            }
            return res;
        }

        public override PtPage CreatePage()
        {
            var pg = new PtPage(Title, "Tick properties every part must have. Blank counts as missing. Problem parts get selected.");
            var scope = new ScopeRow(pg, "check");
            var mkSet = pg.AddRow("", new CheckBox { Text = "Save problem parts as a selection set", Checked = Settings.Get("check.set", "1") == "1", AutoSize = true });
            var keys = ModelKeys.Get();
            var pick = pg.AddRow("Required", new PropChecklist(keys, Guess.Saved("check.keys", keys, Guess.Useful(keys, 3))), 300);
            pg.AddButton("Run check...", () =>
            {
                var req = pick.Checked;
                if (req.Count == 0) { pg.SetStatus("Tick at least one required property.", true); return; }
                var items = scope.Items(pg);
                if (items == null) return;
                string path = PtPage.AskSave("ModelCheck_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv");
                if (path == null) return;
                Settings.Set("check.keys", string.Join("\n", req)); Settings.Set("check.set", mkSet.Checked ? "1" : "0");
                var r = Check(path, items, req, scope.Inherit.Checked);
                if (r.Bad.Count > 0)
                {
                    NwProps.Select(r.Bad);
                    if (mkSet.Checked) NwProps.SaveSelectionSet("Model Check " + DateTime.Now.ToString("yyyy-MM-dd HH.mm") + " (" + r.Bad.Count + ")", r.Bad);
                }
                string per = string.Join(", ", r.PerKey.Where(kv => kv.Value > 0).Select(kv => kv.Key.Replace("*Piping|", "").Replace("|", ":") + " " + kv.Value));
                pg.Finished(r.Checked + " parts checked, " + r.Bad.Count + " with missing data" + (per.Length > 0 ? " (" + per + ")" : "") + ".", path);
            }, true);
            return pg;
        }
    }
}
