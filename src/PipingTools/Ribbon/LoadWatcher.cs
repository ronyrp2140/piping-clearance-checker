using System;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Navisworks.Api;
using Autodesk.Navisworks.Api.Plugins;
using PipingTools.Framework;
using PipingTools.Tools;

namespace PipingTools.Ribbon
{
    /// <summary>Writes a load record to %LOCALAPPDATA%\PipingTools\PipingTools.log and,
    /// when PIPINGTOOLS_SELFTEST=&lt;folder&gt; is set, runs the tools on the opened model (test proof).</summary>
    [Plugin("PipingToolsLoad", "RKSH", DisplayName = "Piping Tools loader")]
    public sealed class LoadWatcher : EventWatcherPlugin
    {
#if SELFTEST
        System.Windows.Forms.Timer _timer;
        int _ticks;
#endif

        public override void OnLoaded()
        {
            PageToolBase.ShowInPane = PipingPane.ShowTool;
            try
            {
                PtLog.Write("Loaded PipingTools " + typeof(LoadWatcher).Assembly.GetName().Version + " in " + System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName
                    + " API " + typeof(Document).Assembly.GetName().Version);
#if SELFTEST   // test builds only (build_bundles.ps1 -SelfTest); release builds contain no self-test trigger
                string dir = Environment.GetEnvironmentVariable("PIPINGTOOLS_SELFTEST");
                if (!string.IsNullOrEmpty(dir))
                {
                    _timer = new System.Windows.Forms.Timer { Interval = 3000 };
                    _timer.Tick += (s, e) => Tick(dir);
                    _timer.Start();
                }
#endif
            }
            catch (Exception ex) { PtLog.Error("OnLoaded", ex); }
        }

        public override void OnUnloading()
        {
#if SELFTEST
            if (_timer != null) _timer.Stop();
#endif
        }

#if SELFTEST
        void Tick(string dir)
        {
            _ticks++;
            if (!NwProps.HasModel && _ticks < 100) return; // wait up to ~5 min for model
            _timer.Stop();
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            Action<string> L = s => { log.AppendLine(DateTime.Now.ToString("HH:mm:ss ") + s); File.WriteAllText(Path.Combine(dir, "selftest.log"), log.ToString(), Encoding.UTF8); };
            try
            {
                L("Process: " + System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
                L("Navisworks API: " + typeof(Document).Assembly.GetName().Version);
                foreach (PluginRecord r in Autodesk.Navisworks.Api.Application.Plugins.PluginRecords)
                    if (r.Id.EndsWith(".RKSH") || r.Id.EndsWith(".APEX")) L("Plugin record: " + r.Id + " loaded=" + r.IsLoaded);
                foreach (var t in ToolRegistry.All) L("Tool: " + t.Id + " '" + t.Title + "' available=" + t.IsAvailable);
                if (!NwProps.HasModel) { L("NO MODEL OPEN - stop"); return; }
                L("Model: " + NwProps.Doc.FileName);
                var geo = NwProps.Scope(false, true);
                L("Geometry items: " + geo.Count);
                var keys = NwProps.CollectKeys(geo);
                L("Property keys: " + keys.Count);
                File.WriteAllLines(Path.Combine(dir, "property_keys.txt"), keys);
                var useful = Guess.Useful(keys);
                L("Useful keys: " + string.Join(", ", useful));
                string line = Guess.LineNo(keys);
                if (Environment.GetEnvironmentVariable("PIPINGTOOLS_SELFTEST_V2ONLY") != "1") {
                int n = PropertyExportTool.Export(Path.Combine(dir, "PropertyExport.csv"), geo, useful, true);
                L("PropertyExport rows: " + n);

                var gk = new[] { line }.Concat(useful.Where(k => k != line).Take(1)).Where(k => k.Length > 0).ToList();
                int b = BomTool.Build(Path.Combine(dir, "BOM.csv"), geo, gk, keys.FirstOrDefault(k => k.EndsWith("|Length", StringComparison.OrdinalIgnoreCase)), true);
                L("BOM lines: " + b + " grouped by " + string.Join(" > ", gk));
                var r2 = ModelCheckTool.Check(Path.Combine(dir, "ModelCheck.csv"), geo, useful.Take(3).ToList(), true);
                L("ModelCheck: checked " + r2.Checked + ", bad " + r2.Bad.Count);
                var legend = ColourByPropertyTool.Apply(geo, line, true, true);
                Csv.Write(Path.Combine(dir, "ColourLegend.csv"), new[] { line, "Items", "Colour" }, legend.Select(x => (System.Collections.Generic.IList<string>)x));
                L("Colour groups: " + legend.Count);
                var clash = ToolRegistry.Find("PT_ClashExport");
                if (clash != null && clash.IsAvailable)
                {
                    var m = clash.GetType().GetMethod("Export");
                    if (m != null) L("ClashExport rows: " + m.Invoke(null, new object[] { Path.Combine(dir, "ClashExport.csv"), line }));
                }
                try
                {
                    using (var bmp = NwProps.Doc.ActiveView.GenerateImage(ImageGenerationStyle.ScenePlusOverlay, 1280, 800, true))
                        bmp.Save(Path.Combine(dir, "view_coloured.png"));
                    L("Saved view_coloured.png");
                }
                catch (Exception ex) { L("GenerateImage failed: " + ex.Message); }
                }
                if (Environment.GetEnvironmentVariable("PIPINGTOOLS_SELFTEST_PROBE") == "1")
                {
                    var pk = new[] { "AVEVA|TYPE", "AVEVA|NAME", "AVEVA|:COMPBORE", "AVEVA|:COMPTYPE", "AVEVA|:SIZE", "AVEVA|BORE", "AVEVA|ABOR", "AVEVA|HBOR", "AVEVA|DESC", "AVEVA|SPRE", "AVEVA|PSPE", "AVEVA|LENG", "AVEVA|:SPREF" };
                    using (var w = new StreamWriter(Path.Combine(dir, "probe.tsv"), false, Encoding.UTF8))
                    {
                        w.WriteLine("Name\tParentName\tParentTYPE\tGrandTYPE\tLine\tBoxDX\tBoxDY\tBoxDZ\t" + string.Join("\t", pk) + "\tParent:" + string.Join("\tParent:", pk));
                        var perType = new System.Collections.Generic.Dictionary<string, int>();
                        foreach (var it in geo)
                        {
                            string ln = NwProps.Value(it, NwProps.AutoLine, true);
                            if (ln.Length == 0) continue;
                            string key = it.DisplayName.Split(' ')[0] + "|" + (it.Parent == null ? "" : NwProps.Value(it.Parent, "AVEVA|TYPE", false));
                            int c; perType.TryGetValue(key, out c); if (c >= 6) continue; perType[key] = c + 1;
                            var bb = it.BoundingBox(); var par = it.Parent; var gp = par == null ? null : par.Parent;
                            w.WriteLine(string.Join("\t", new[] { it.DisplayName, par == null ? "" : par.DisplayName, par == null ? "" : NwProps.Value(par, "AVEVA|TYPE", false), gp == null ? "" : NwProps.Value(gp, "AVEVA|TYPE", false), ln,
                                bb == null ? "" : (bb.Max.X - bb.Min.X).ToString("0.###"), bb == null ? "" : (bb.Max.Y - bb.Min.Y).ToString("0.###"), bb == null ? "" : (bb.Max.Z - bb.Min.Z).ToString("0.###") }
                                .Concat(pk.Select(k => NwProps.Value(it, k, false))).Concat(pk.Select(k => par == null ? "" : NwProps.Value(par, k, false)))));
                        }
                    }
                    L("PROBE written; units " + NwProps.Doc.Units);
                }

                // ---- v2: new tools + pane
                try
                {
                    foreach (var pt in ToolRegistry.All.OfType<IPageTool>())
                    {
                        try { using (var p = pt.CreatePage()) L("Page OK: " + pt.Id + " (" + p.Body.Controls.Count + " controls)"); }
                        catch (Exception ex) { L("Page FABC: " + pt.Id + " " + ex.Message); }
                    }
                    var swIdx = System.Diagnostics.Stopwatch.StartNew();
                    var idx = new LineIndex(geo, NwProps.AutoLine, true);
                    L("LineIndex time " + swIdx.Elapsed.TotalSeconds.ToString("0.0") + "s");
                    L("LineIndex: " + idx.Lines.Count + " lines, " + idx.NoLine.Count + " parts without line");
                    {
                        int same = 0, diff = 0; var ex = new System.Collections.Generic.List<string>();
                        for (int vi = 0; vi < geo.Count; vi += Math.Max(1, geo.Count / 3000))
                        {
                            string a1 = NwProps.Value(geo[vi], NwProps.AutoLine, true), a2 = NwProps.LineNoUncached(geo[vi]);
                            if (a1 == a2) same++; else { diff++; if (ex.Count < 10) ex.Add(NwProps.PathOf(geo[vi]) + " cached='" + a1 + "' direct='" + a2 + "'"); }
                        }
                        L("LineNo cache verify: same " + same + ", different " + diff);
                        foreach (var e in ex) L("  diff: " + e);
                    }

                    File.WriteAllLines(Path.Combine(dir, "LineBrowser_lines.txt"), idx.Sorted.Select(k => k + "\t" + idx.Lines[k].Count));
                    var first = idx.Sorted.FirstOrDefault();
                    if (first != null)
                    {
                        Viz.Isolate(idx.Lines[first]); Viz.Zoom(idx.Lines[first]);
                        try { using (var bmp = NwProps.Doc.ActiveView.GenerateImage(ImageGenerationStyle.ScenePlusOverlay, 1280, 800, true)) bmp.Save(Path.Combine(dir, "isolate_line.png")); } catch { }
                        L("Isolate+Zoom OK on line " + first);
                        NwProps.Doc.Models.ResetAllHidden();
                    }
                    var listText = string.Join("\n", idx.Sorted.Take(3).Select(k => k.TrimStart('/'))) + "\nLINE-NOT-IN-MODEL-999";
                    var list = LineListCompareTool.Parse(listText);
                    var normModel = idx.Lines.Keys.Select(LineIndex.Norm).ToList();
                    L("LineCompare: list " + list.Count + ", found " + list.Count(e => normModel.Any(m => m.Contains(LineIndex.Norm(e.Key)))) + " (expect " + Math.Min(3, idx.Lines.Count) + ")");
                    int bad;
                    var ign = new System.Collections.Generic.HashSet<string>(new[] { "ATTA", "INST", "TUBE" }, StringComparer.OrdinalIgnoreCase);
                    var sb = SpecBoreCheckTool.Check(idx, Aveva.Spre, Aveva.Bore + ";" + Aveva.CompBore, ign, out bad);
                    L("SpecBore: lines with problems " + bad + " of " + idx.Lines.Count + " (MULTI-SPEC " + sb.Count(r => r.Problem.Contains("MULTI")) + ", SPEC<>BRANCH " + sb.Count(r => r.Problem.Contains("BRANCH")) + ")");
                    Csv.Write(Path.Combine(dir, "SpecBoreCheck.csv"), new[] { "Line No", "Problem", "Parts", "Specs", "Branch specs", "Bores", "Off-spec parts", "Off-spec part paths (first 5)" },
                        sb.Select(r => (System.Collections.Generic.IList<string>)new System.Collections.Generic.List<string> { r.Line, r.Problem, r.Parts.ToString(), r.Specs, r.BranchSpecs, r.Bores, r.Flagged.Count.ToString(),
                            string.Join(" || ", r.Flagged.Take(5).Select(f => NwProps.PathOf(f) + " [" + Aveva.Val(f, Aveva.Spre) + "]")) }));
                    double metres;
                    int mto = MtoTool.Build(Path.Combine(dir, "MTO.csv"), geo, new MtoTool.Opt(), out metres);
                    L("MTO rows: " + mto + ", pipe metres: " + metres.ToString("0.0") + " (MTO step " + swIdx.Elapsed.TotalSeconds.ToString("0.0") + "s since LineIndex start)");
                    PipingPane.ShowTool("PT_LineBrowser");
                    L("Pane shown: " + (PipingPane.Current != null));
                    if (Environment.GetEnvironmentVariable("PIPINGTOOLS_SELFTEST_CLASH") == "1")
                    {
                        var cv = ToolRegistry.Find("PT_ClashViews");
                        var m2 = cv == null ? null : cv.GetType().GetMethod("SelfTest");
                        L(m2 == null ? "Clash self-test not available" : "CLASH: " + m2.Invoke(null, new object[] { @"F:\navis_suite\test\clash_test_copy.nwd", Path.Combine(dir, "ClashExport.csv"), NwProps.AutoLine }));
                    }
                }
                catch (Exception ex) { L("V2 ERROR " + ex); }

                L("SELFTEST DONE");
            }
            catch (Exception ex) { L("SELFTEST ERROR " + ex); }
        }
    #endif
    }
}





