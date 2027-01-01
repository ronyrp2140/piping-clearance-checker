using Color = System.Drawing.Color;
using Cursor = System.Windows.Forms.Cursor;
using Cursors = System.Windows.Forms.Cursors;
using View = System.Windows.Forms.View;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Navisworks.Api;
using PipingTools.Framework;

namespace PipingTools.Tools
{
    static class Grid
    {
        public static ListView Make(params string[] cols)
        {
            var lv = new ListView { View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false, MultiSelect = true };
            foreach (var c in cols) lv.Columns.Add(c, c.Length < 8 ? 70 : 140);
            return lv;
        }
        public static void Export(ListView lv, PtPage pg, string name)
        {
            if (lv.Items.Count == 0) { pg.SetStatus("Nothing to export - run the tool first.", true); return; }
            string path = PtPage.AskSave(name + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv");
            if (path == null) return;
            var h = lv.Columns.Cast<ColumnHeader>().Select(c => c.Text).ToList();
            var rows = lv.Items.Cast<ListViewItem>().Select(i => (IList<string>)i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text).ToList());
            Csv.Write(path, h, rows);
            pg.Finished(lv.Items.Count + " rows exported.", path);
        }
        public static List<ModelItem> Tagged(ListView lv, bool selectedOnly)
        {
            var src = selectedOnly ? lv.SelectedItems.Cast<ListViewItem>() : lv.Items.Cast<ListViewItem>();
            return src.SelectMany(i => (i.Tag as List<ModelItem>) ?? new List<ModelItem>()).ToList();
        }
    }

    // ------------------------------------------------------------------ Line Browser
    public sealed class LineBrowserTool : PageToolBase
    {
        public override string Id { get { return "PT_LineBrowser"; } }
        public override string Title { get { return "Line Browser"; } }
        public override string Group { get { return "Line List"; } }
        public override string Description { get { return "All lines in the model with part counts. Filter, then Select / Isolate / Zoom / Save as selection sets."; } }

        public override PtPage CreatePage()
        {
            var pg = new PtPage(Title, "Every line number in the model. Type to filter; double-click a line to select and zoom.");
            var keys = ModelKeys.Get();
            var scope = new ScopeRow(pg, "lb");
            var key = pg.AddRow("Line No from", new PropCombo(keys, Settings.Get("lb.key", NwProps.AutoLine)));
            var filter = pg.AddRow("Filter", new TextBox());
            var lv = pg.AddRow("Lines", Grid.Make("Line No", "Parts"), 330);
            lv.Columns[0].Width = 260;
            LineIndex idx = null;
            Action fill = () =>
            {
                lv.BeginUpdate(); lv.Items.Clear();
                if (idx != null)
                {
                    string f = filter.Text.Trim();
                    foreach (var l in idx.Sorted)
                        if (f.Length == 0 || l.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0)
                            lv.Items.Add(new ListViewItem(new[] { l, idx.Lines[l].Count.ToString() }) { Tag = idx.Lines[l] });
                }
                lv.EndUpdate();
                if (idx != null) pg.SetStatus(lv.Items.Count + " of " + idx.Lines.Count + " lines shown; " + idx.NoLine.Count + " parts have no line no.");
            };
            filter.TextChanged += (s, e) => fill();
            Func<List<ModelItem>> sel = () =>
            {
                var l = Grid.Tagged(lv, true);
                if (l.Count == 0) pg.SetStatus("Pick one or more lines in the list first.", true);
                return l;
            };
            lv.DoubleClick += (s, e) => pg.Guard("zoom", () => { var l = sel(); if (l.Count > 0) { NwProps.Select(l); Viz.Zoom(l); } });
            pg.AddButton("Load lines", () =>
            {
                var items = scope.Items(pg); if (items == null) return;
                Settings.Set("lb.key", key.Key);
                idx = new LineIndex(items, key.Key, scope.Inherit.Checked);
                fill();
            }, true);
            pg.AddButton("Select", () => { var l = sel(); if (l.Count > 0) { NwProps.Select(l); pg.SetStatus(l.Count + " parts selected."); } });
            pg.AddButton("Isolate", () => { var l = sel(); if (l.Count > 0) { NwProps.Select(l); Viz.Isolate(l); Viz.Zoom(l); pg.SetStatus("Isolated " + l.Count + " parts. 'Show all' to undo."); } });
            pg.AddButton("Show all", () => { NwProps.Doc.Models.ResetAllHidden(); pg.SetStatus("All items visible."); });
            pg.AddButton("Save sets", () =>
            {
                var rows = lv.SelectedItems.Cast<ListViewItem>().ToList();
                if (rows.Count == 0) { pg.SetStatus("Pick lines to save as selection sets.", true); return; }
                foreach (var r in rows) NwProps.SaveSelectionSet("Line " + r.Text, (List<ModelItem>)r.Tag);
                pg.SetStatus(rows.Count + " selection sets created (Sets window).");
            });
            pg.AddButton("Export", () => Grid.Export(lv, pg, "LineList_Model"));
            return pg;
        }
    }

    // ------------------------------------------------------------------ Line List Compare
    public sealed class LineListCompareTool : PageToolBase
    {
        public override string Id { get { return "PT_LineCompare"; } }
        public override string Title { get { return "Line List Compare"; } }
        public override string Group { get { return "Line List"; } }
        public override string Description { get { return "Compare a line list (pasted from Excel or a CSV) with the lines in the model: missing in model, not in list, spec mismatch."; } }

        public override PtPage CreatePage()
        {
            var pg = new PtPage(Title, "Paste from Excel: column 1 = Line No, optional column 2 = Spec. Or load a CSV.");
            var keys = ModelKeys.Get();
            var scope = new ScopeRow(pg, "llc");
            var key = pg.AddRow("Model line no", new PropCombo(keys, Settings.Get("llc.key", NwProps.AutoLine)));
            var spec = pg.AddRow("Model spec", new PropCombo(keys, Settings.Get("llc.spec", Guess.Pick(keys, "PSPE", "Spec", "Specification"))));
            var loose = pg.AddRow("", new CheckBox { Text = "Partial match (contains)", AutoSize = true, Checked = Settings.Get("llc.loose", "1") == "1" });
            var box = pg.AddRow("Line list", new TextBox { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, AcceptsReturn = true, AcceptsTab = true, Font = new Font("Consolas", 9f) }, 140);
            var lv = pg.AddRow("Result", Grid.Make("Line No", "Status", "Parts", "List spec", "Model spec"), 220);
            lv.Columns[0].Width = 200; lv.Columns[1].Width = 130;
            lv.DoubleClick += (s, e) => pg.Guard("select", () => { var l = Grid.Tagged(lv, true); if (l.Count > 0) { NwProps.Select(l); Viz.Zoom(l); } });

            pg.AddButton("Load CSV...", () =>
            {
                using (var d = new OpenFileDialog { Filter = "CSV / text (*.csv;*.txt)|*.csv;*.txt|All files|*.*" })
                    if (d.ShowDialog() == DialogResult.OK)
                        box.Text = string.Join("\r\n", File.ReadAllLines(d.FileName).Select(l => string.Join("\t", Csv.SplitLine(l))) /* was: stripped every quote -> 8"-OWS... became 8-OWS (button check) */);
            });
            pg.AddButton("Compare", () =>
            {
                if (!NwProps.HasModel) { pg.SetStatus("Open a model first.", true); return; }
                var list = Parse(box.Text);
                if (list.Count == 0) { pg.SetStatus("Paste the line list first (one line number per row).", true); return; }
                Settings.Set("llc.key", key.Key); Settings.Set("llc.spec", spec.Key); Settings.Set("llc.loose", loose.Checked ? "1" : "0");
                var items = scope.Items(pg); if (items == null) return;
                var idx = new LineIndex(items, key.Key, scope.Inherit.Checked);
                if (idx.Cancelled) { pg.SetStatus("Cancelled."); return; }
                var model = idx.Lines.Keys.ToDictionary(k => k, LineIndex.Norm);
                var used = new HashSet<string>();
                int ok = 0, miss = 0, mism = 0;
                lv.BeginUpdate(); lv.Items.Clear();
                foreach (var e in list)
                {
                    string n = LineIndex.Norm(e.Key);
                    var hits = model.Where(m => m.Value == n || (loose.Checked && m.Value.Contains(n))).Select(m => m.Key).ToList();
                    if (hits.Count == 0) { miss++; Add(lv, e.Key, "MISSING IN MODEL", null, e.Value, ""); continue; }
                    var parts = hits.SelectMany(h => idx.Lines[h]).ToList();
                    hits.ForEach(h => used.Add(h));
                    string ms = spec.Key.Length == 0 ? "" : string.Join(" / ", parts.Select(p => NwProps.Value(p, spec.Key, true)).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(5));
                    bool bad = e.Value.Length > 0 && ms.Length > 0 && LineIndex.Norm(ms) != LineIndex.Norm(e.Value) && !LineIndex.Norm(ms).Contains(LineIndex.Norm(e.Value));
                    if (bad) mism++; else ok++;
                    Add(lv, e.Key, bad ? "SPEC MISMATCH" : "OK", parts, e.Value, ms);
                }
                int extra = 0;
                foreach (var m in idx.Sorted.Where(k => !used.Contains(k))) { extra++; Add(lv, m, "NOT IN LIST", idx.Lines[m], "", ""); }
                lv.EndUpdate();
                pg.SetStatus(string.Format("{0} OK, {1} missing in model, {2} spec mismatch, {3} model lines not in list.", ok, miss, mism, extra));
            }, true);
            pg.AddButton("Select problems", () =>
            {
                var l = lv.Items.Cast<ListViewItem>().Where(i => i.SubItems[1].Text != "OK").SelectMany(i => (i.Tag as List<ModelItem>) ?? new List<ModelItem>()).ToList();
                NwProps.Select(l); pg.SetStatus(l.Count + " parts selected (not-in-list and spec-mismatch lines).");
            });
            pg.AddButton("Export", () => Grid.Export(lv, pg, "LineListCompare"));
            return pg;
        }

        static void Add(ListView lv, string line, string status, List<ModelItem> parts, string ls, string ms)
        {
            var it = new ListViewItem(new[] { line, status, parts == null ? "0" : parts.Count.ToString(), ls, ms }) { Tag = parts };
            if (status != "OK") it.ForeColor = status == "NOT IN LIST" ? Color.DarkOrange : Color.Firebrick;
            lv.Items.Add(it);
        }

        public static List<KeyValuePair<string, string>> Parse(string text)
        {
            var res = new List<KeyValuePair<string, string>>();
            var seen = new HashSet<string>();
            foreach (var raw in (text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var c = raw.Split('\t', ';');
                string l = c[0].Trim(), sp = c.Length > 1 ? c[1].Trim() : "";
                if (l.Length == 0 || l.StartsWith("line", StringComparison.OrdinalIgnoreCase)) continue; // header row
                if (seen.Add(LineIndex.Norm(l))) res.Add(new KeyValuePair<string, string>(l, sp));
            }
            return res;
        }
    }

    // ------------------------------------------------------------------ Spec / Bore check
    public sealed class SpecBoreCheckTool : PageToolBase
    {
        public override string Id { get { return "PT_SpecBore"; } }
        public override string Title { get { return "Spec / Bore Check"; } }
        public override string Group { get { return "Checks"; } }
        public override string Description { get { return "Per line: distinct specs and bores. Flags lines with more than one spec, parts without spec, and bores larger than the line's head bore."; } }

        public override PtPage CreatePage()
        {
            var pg = new PtPage(Title, "Finds lines whose parts use more than one spec, parts with no spec, and unusual bores.");
            var scope = new ScopeRow(pg, "sb");
            var keys = ModelKeys.Get();
            var key = pg.AddRow("Line No from", new PropCombo(keys, Settings.Get("sb.key", NwProps.AutoLine)));
            var spec = pg.AddRow("Spec property", new PropCombo(keys, Settings.Get("sb.spec2", Guess.Pick(keys, "SPRE", "PSPE", "Spec"))));
            var bore = pg.AddRow("Bore property", new PropCombo(keys, Settings.Get("sb.bore2", Guess.Pick(keys, "BORE", ":COMPBORE", "ABOR", "Size"))));
            var ignore = pg.AddRow("Ignore types", new TextBox { Text = Settings.Get("sb.ignore", "ATTA,INST,TUBE") });
            var only = pg.AddRow("", new CheckBox { Text = "Show only lines with problems", Checked = true, AutoSize = true });
            pg.AddNote("Spec = first segment of SPRE (/A3A_E/EL90 -> A3A_E). Supports (ATTA) and instruments (INST) use their own catalogues, so they are ignored. "
                + "SPEC <> BRANCH = part spec differs from its branch PSPE. Double-click a row to select the offending parts.");
            var lv = pg.AddRow("Result", Grid.Make("Line No", "Problem", "Parts", "Specs", "Branch specs", "Bores", "Off-spec parts"), 300);
            lv.Columns[0].Width = 200; lv.Columns[1].Width = 170;
            lv.DoubleClick += (s, e) => pg.Guard("select", () => { var l = Grid.Tagged(lv, true); if (l.Count > 0) { NwProps.Select(l); Viz.Zoom(l); } });
            pg.AddButton("Check", () =>
            {
                var items = scope.Items(pg); if (items == null) return;
                Settings.Set("sb.key", key.Key); Settings.Set("sb.spec2", spec.Key); Settings.Set("sb.bore2", bore.Key); Settings.Set("sb.ignore", ignore.Text);
                var ign = new HashSet<string>(ignore.Text.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
                var idx = new LineIndex(items, key.Key, true);
                if (idx.Cancelled) { pg.SetStatus("Cancelled."); return; }
                int bad;
                var rows = Check(idx, spec.Key, bore.Key, ign, out bad);
                lv.BeginUpdate(); lv.Items.Clear();
                foreach (var r in rows)
                {
                    if (only.Checked && r.Problem == "OK") continue;
                    var it = new ListViewItem(new[] { r.Line, r.Problem, r.Parts.ToString(), r.Specs, r.BranchSpecs, r.Bores, r.Flagged.Count.ToString() }) { Tag = r.Flagged.Count > 0 ? r.Flagged : r.All };
                    if (r.Problem != "OK") it.ForeColor = Color.Firebrick;
                    lv.Items.Add(it);
                }
                lv.EndUpdate();
                pg.SetStatus(bad + " of " + idx.Lines.Count + " lines have problems. Double-click selects the offending parts.");
            }, true);
            pg.AddButton("Select all problems", () => { var l = Grid.Tagged(lv, false); NwProps.Select(l); pg.SetStatus(l.Count + " parts selected."); });
            pg.AddButton("Export", () => Grid.Export(lv, pg, "SpecBoreCheck"));
            return pg;
        }

        public sealed class Row { public string Line, Problem, Specs, BranchSpecs, Bores; public int Parts; public List<ModelItem> Flagged = new List<ModelItem>(), All; }

        public static List<Row> Check(LineIndex idx, string specKey, string boreKey, ISet<string> ignoreTypes, out int bad)
        {
            bad = 0;
            var res = new List<Row>();
            foreach (var l in idx.Sorted)
            {
                var parts = idx.Lines[l];
                var r = new Row { Line = l, Parts = parts.Count, All = parts };
                var specOf = new Dictionary<ModelItem, string>();
                var brSpecs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var offBranch = new List<ModelItem>();
                foreach (var p in parts)
                {
                    if (ignoreTypes.Contains(Aveva.ItemType(p, Aveva.Type))) continue;
                    string s = Aveva.SpecRoot(Aveva.Val(p, specKey));
                    if (s.Length == 0) continue;
                    specOf[p] = s;
                    var b = Aveva.Branch(p);
                    string bs = b == null ? "" : Aveva.SpecRoot(Aveva.AVal(b, Aveva.Pspe));
                    if (bs.Length > 0) { brSpecs.Add(bs); if (!string.Equals(bs, s, StringComparison.OrdinalIgnoreCase)) offBranch.Add(p); }
                }
                var groups = specOf.Values.GroupBy(v => v, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ToList();
                var probs = new List<string>();
                if (groups.Count > 1)
                {
                    probs.Add("MULTI-SPEC");
                    string main = groups[0].Key;
                    r.Flagged.AddRange(specOf.Where(kv => !string.Equals(kv.Value, main, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key));
                }
                if (offBranch.Count > 0) { probs.Add("SPEC <> BRANCH"); r.Flagged.AddRange(offBranch.Where(x => !r.Flagged.Contains(x))); }
                r.Problem = probs.Count == 0 ? "OK" : string.Join(", ", probs);
                if (probs.Count > 0) bad++;
                r.Specs = string.Join(" / ", groups.Select(g => g.Key + " (" + g.Count() + ")"));
                r.BranchSpecs = string.Join(" / ", brSpecs);
                r.Bores = string.Join(" / ", parts.Select(p => Aveva.Size(p, boreKey, true)).Where(v => v.Length > 0).Distinct().OrderBy(Num).Take(12));
                res.Add(r);
            }
            return res;
        }

        public static string SpecRoot(string v) { return Aveva.SpecRoot(v); }
        public static double Num(string v) { double d = Aveva.Num(v); return double.IsNaN(d) ? double.MaxValue : d; }
    }

    // ------------------------------------------------------------------ MTO (BOQ style)
    public sealed class MtoTool : PageToolBase
    {
        public override string Id { get { return "PT_Mto"; } }
        public override string Title { get { return "MTO (BOQ style)"; } }
        public override string Group { get { return "Quantities"; } }
        public override string Description { get { return "Material take-off per line in BOQ layout: Sr No, Line No, Item, Description, Size, Spec, Qty, Unit, with line subtotals. Pipe (incl. implicit tube) in metres."; } }

        public sealed class Opt
        {
            public string LineKey = NwProps.AutoLine, TypeKey = Aveva.Type, DescKey = "AVEVA|DESC", SizeKey = Aveva.Bore + ";" + Aveva.CompBore, SpreKey = Aveva.Spre, PspeKey = Aveva.Pspe, LenKey = Aveva.Leng;
            public ISet<string> PipeTypes = new HashSet<string>(new[] { "TUBE", "TUBI", "PIPE SEGMENT" }, StringComparer.OrdinalIgnoreCase);
            public ISet<string> SkipTypes = new HashSet<string>(new[] { "ATTA" }, StringComparer.OrdinalIgnoreCase);
            public string ExcludeFile = "INSU";
            public bool PerLine = true, PipingOnly = true, BranchBore = true, CodeAsDesc = true, BoxLength = true;
            public double LenDiv = 1000.0; // LENG in mm
        }

        public override PtPage CreatePage()
        {
            var pg = new PtPage(Title, "BOQ-style take-off per line. Pipe in metres (LENG, or measured from the tube geometry), everything else in Nos.");
            var scope = new ScopeRow(pg, "mto");
            var keys = ModelKeys.Get();
            var d = new Opt();
            var line = pg.AddRow("Line No", new PropCombo(keys, Settings.Get("mto.line", NwProps.AutoLine)));
            var type = pg.AddRow("Item type", new PropCombo(keys, Settings.Get("mto.type2", Guess.Pick(keys, "TYPE", "Type"))));
            var desc = pg.AddRow("Description", new PropCombo(keys, Settings.Get("mto.desc2", Guess.Pick(keys, "DESC", "Description"))));
            var size = pg.AddRow("Size (a;b = first found)", new PropCombo(keys, Settings.Get("mto.size2", d.SizeKey)));
            var spec = pg.AddRow("Spec (SPRE)", new PropCombo(keys, Settings.Get("mto.spec2", Guess.Pick(keys, "SPRE", "PSPE", "Spec"))));
            var len = pg.AddRow("Length", new PropCombo(keys, Settings.Get("mto.len", Guess.Pick(keys, "LENG", "Length"))));
            var pipeTypes = pg.AddRow("Pipe types", new TextBox { Text = Settings.Get("mto.pipetypes2", "TUBE,TUBI,PIPE SEGMENT") });
            var skipTypes = pg.AddRow("Leave out types", new TextBox { Text = Settings.Get("mto.skip", "ATTA") });
            var unit = pg.AddRow("LENG unit", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
            unit.Items.AddRange(new object[] { "mm (divide by 1000)", "m (as is)" });
            unit.SelectedIndex = Settings.Get("mto.unit", "0") == "1" ? 1 : 0;
            Func<string, string, string, CheckBox> cb = (t, k, def) => pg.AddRow("", new CheckBox { Text = t, AutoSize = true, Checked = Settings.Get(k, def) == "1" });
            var sub = cb("One block per line with subtotal rows (untick = project summary)", "mto.perline", "1");
            var pip = cb("Piping only (parts that belong to a line)", "mto.piping", "1");
            var bb = cb("Size from branch head bore (HBOR) when the part has none", "mto.hbor", "1");
            var code = cb("Description = catalogue code from SPRE when DESC is empty", "mto.code", "1");
            var box = cb("Measure tube length from geometry when LENG is missing", "mto.box", "1");
            var insu = cb("Leave out insulation files (*INSU* - they repeat the piping)", "mto.noinsu", "1");
            pg.AddNote("Measured lengths are exact for straight runs along X/Y/Z and close for skewed runs. Bends are counted in NOS.");
            pg.AddButton("Create MTO...", () =>
            {
                var items = scope.Items(pg); if (items == null) return;
                string path = PtPage.AskSave("MTO_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv"); if (path == null) return;
                Settings.Set("mto.line", line.Key); Settings.Set("mto.type2", type.Key); Settings.Set("mto.desc2", desc.Key); Settings.Set("mto.size2", size.Key);
                Settings.Set("mto.spec2", spec.Key); Settings.Set("mto.len", len.Key); Settings.Set("mto.pipetypes2", pipeTypes.Text); Settings.Set("mto.skip", skipTypes.Text);
                Settings.Set("mto.unit", unit.SelectedIndex.ToString());
                foreach (var x in new[] { Tuple.Create(sub, "mto.perline"), Tuple.Create(pip, "mto.piping"), Tuple.Create(bb, "mto.hbor"), Tuple.Create(code, "mto.code"), Tuple.Create(box, "mto.box"), Tuple.Create(insu, "mto.noinsu") })
                    Settings.Set(x.Item2, x.Item1.Checked ? "1" : "0");
                Func<string, ISet<string>> set = t => new HashSet<string>(t.Split(',').Select(q => q.Trim()).Where(q => q.Length > 0), StringComparer.OrdinalIgnoreCase);
                var o = new Opt { LineKey = line.Key, TypeKey = type.Key, DescKey = desc.Key, SizeKey = size.Key, SpreKey = spec.Key, LenKey = len.Key,
                    PipeTypes = set(pipeTypes.Text), SkipTypes = set(skipTypes.Text), PerLine = sub.Checked, PipingOnly = pip.Checked, BranchBore = bb.Checked,
                    CodeAsDesc = code.Checked, BoxLength = box.Checked, ExcludeFile = insu.Checked ? "INSU" : "", LenDiv = unit.SelectedIndex == 0 ? 1000.0 : 1.0 };
                double metres;
                int n = Build(path, items, o, out metres);
                if (n < 0) { pg.SetStatus("Cancelled - no file written."); return; }
                pg.Finished(n + " MTO rows from " + items.Count + " parts, pipe " + metres.ToString("0.0", CultureInfo.InvariantCulture) + " m.", path);
            }, true);
            return pg;
        }

        public static int Build(string path, IList<ModelItem> items, Opt o, out double totalMetres)
        {
            totalMetres = 0; MtoNavisworksAdapter.ResetCache();
            var parts = new List<MtoCore.Part>();
            var options = MtoNavisworksAdapter.CoreOptions(o);
            using (var pr = new PtProgress("Piping Tools - MTO", items.Count))
                foreach (var it in items)
                {
                    if (!pr.Step()) return -1;
                    var part = MtoCore.Classify(MtoNavisworksAdapter.Read(it, o), options);
                    if (part == null) continue;
                    parts.Add(part);
                    if (part.Unit == "M") totalMetres += part.Quantity;
                }
            var rows = MtoCore.Aggregate(parts, part => MtoCore.GroupKey(part, o.PerLine));
            return MtoCsv.Write(path, rows, o.PerLine, totalMetres);
        }
    }
}

