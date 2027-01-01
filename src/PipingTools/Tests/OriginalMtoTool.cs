// Frozen before Step 1 from commit 9570b30751b1ee3d25802b32e387e4a28fc97a3e. Do not regenerate.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Navisworks.Api;
using PipingTools.Framework;
namespace PipingTools.Tools
{
    public static class OriginalMtoTool
    {
        public sealed class Opt
        {
            public string LineKey = NwProps.AutoLine, TypeKey = Aveva.Type, DescKey = "AVEVA|DESC", SizeKey = Aveva.Bore + ";" + Aveva.CompBore, SpreKey = Aveva.Spre, PspeKey = Aveva.Pspe, LenKey = Aveva.Leng;
            public ISet<string> PipeTypes = new HashSet<string>(new[] { "TUBE", "TUBI", "PIPE SEGMENT" }, StringComparer.OrdinalIgnoreCase);
            public ISet<string> SkipTypes = new HashSet<string>(new[] { "ATTA" }, StringComparer.OrdinalIgnoreCase);
            public string ExcludeFile = "INSU";
            public bool PerLine = true, PipingOnly = true, BranchBore = true, CodeAsDesc = true, BoxLength = true;
            public double LenDiv = 1000.0; // LENG in mm
        }

        public static int Build(string path, IList<ModelItem> items, Opt o, out double totalMetres)
        {
            totalMetres = 0; NwProps.ResetCache(); Aveva.ResetCache();
            var qty = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var info = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            using (var pr = new PtProgress("Piping Tools - MTO", items.Count))
                foreach (var it in items)
                {
                    if (!pr.Step()) return -1;
                    if (!string.IsNullOrEmpty(o.ExcludeFile) && NwProps.InFileLike(it, o.ExcludeFile)) continue;
                    string ln = Aveva.Clean(NwProps.Value(it, o.LineKey, true));
                    if (o.PipingOnly && ln.Length == 0) continue;
                    string ty = Aveva.ItemType(it, o.TypeKey);
                    if (ty.Length == 0 || o.SkipTypes.Contains(ty)) continue;
                    string spre = Aveva.Val(it, o.SpreKey);
                    string de = Aveva.Val(it, o.DescKey);
                    if (de.Length == 0 && o.CodeAsDesc) de = Aveva.SpecLeaf(spre);
                    string sz = Aveva.Size(it, o.SizeKey, o.BranchBore);
                    string sp = Aveva.Spec(it, o.SpreKey, o.PspeKey);
                    bool isPipe = o.PipeTypes.Contains(ty);
                    double q = 1;
                    if (isPipe)
                    {
                        double l = Aveva.Num(Aveva.Val(it, o.LenKey));
                        q = !double.IsNaN(l) && l > 0 ? l / o.LenDiv : (o.BoxLength ? Aveva.BoxLength(it) : 0);
                        totalMetres += q;
                    }
                    string lineCol = o.PerLine ? (ln.Length == 0 ? "(no line)" : ln) : "";
                    string id = string.Join("\u0001", lineCol, ty, de, sz, sp);
                    double cur; qty.TryGetValue(id, out cur); qty[id] = cur + q;
                    if (!info.ContainsKey(id)) info[id] = new[] { lineCol, ty, de, sz, sp, isPipe ? "M" : "NOS" };
                }
            var rows = new List<IList<string>>();
            int sr = 0;
            var ci = CultureInfo.InvariantCulture;
            foreach (var g in info.GroupBy(kv => kv.Value[0]).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                double nos = 0, m = 0;
                foreach (var kv in g.OrderBy(kv => kv.Value[5] == "M" ? 0 : 1).ThenBy(kv => kv.Value[1]).ThenBy(kv => SpecBoreCheckTool.Num(kv.Value[3])).ThenBy(kv => kv.Value[2]))
                {
                    var v = kv.Value; double q = qty[kv.Key];
                    if (v[5] == "M") m += q; else nos += q;
                    rows.Add(new List<string> { (++sr).ToString(), v[0], v[1], v[2], v[3], v[4], q.ToString(v[5] == "M" ? "0.00" : "0", ci), v[5] });
                }
                if (o.PerLine)
                {
                    rows.Add(new List<string> { "", "Subtotal " + g.Key, "", "", "", "", nos.ToString("0", ci) + " NOS + " + m.ToString("0.00", ci) + " M", "" });
                    rows.Add(new List<string> { "", "", "", "", "", "", "", "" });
                }
            }
            rows.Add(new List<string> { "", "TOTAL", "", "", "", "", "pipe " + totalMetres.ToString("0.00", ci) + " M", "" });
            Csv.Write(path, new[] { "Sr No", "Line No", "Item", "Description", "Size", "Spec", "Qty", "Unit" }, rows);
            return sr;
        }
    }
}
