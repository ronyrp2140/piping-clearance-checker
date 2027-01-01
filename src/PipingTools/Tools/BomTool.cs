using Cursor = System.Windows.Forms.Cursor;
using Cursors = System.Windows.Forms.Cursors;
using View = System.Windows.Forms.View;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Navisworks.Api;
using PipingTools.Framework;

namespace PipingTools.Tools
{
    public sealed class BomTool : PageToolBase
    {
        public override string Id { get { return "PT_Bom"; } }
        public override string Title { get { return "BOM / Quantity"; } }
        public override string Group { get { return "Quantities"; } }
        public override string Description { get { return "Group items by up to 3 properties (e.g. Line No, Type, Size) and count them; optional sum of a numeric property such as Length."; } }

        public static int Build(string path, IList<ModelItem> items, IList<string> groupKeys, string sumKey, bool inherit)
        {
            var map = new Dictionary<string, Tuple<string[], int, double>>();
            using (var pr = new PtProgress("Piping Tools - BOM", items.Count))
            foreach (var it in items)
            {
                if (!pr.Step()) return -1;
                var vals = groupKeys.Select(k => NwProps.Value(it, k, inherit)).Select(v => v.Length == 0 ? "(blank)" : v).ToArray();
                string id = string.Join("\u0001", vals);
                double add = 0;
                if (!string.IsNullOrEmpty(sumKey))
                {
                    string sv = NwProps.Value(it, sumKey, inherit);
                    string num = new string(sv.TakeWhile(c => char.IsDigit(c) || c == '.' || c == '-').ToArray());
                    double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out add);
                }
                Tuple<string[], int, double> cur;
                map[id] = map.TryGetValue(id, out cur) ? Tuple.Create(vals, cur.Item2 + 1, cur.Item3 + add) : Tuple.Create(vals, 1, add);
            }
            var headers = groupKeys.Select(k => k.Replace("|", " : ")).ToList();
            headers.Add("Count");
            if (!string.IsNullOrEmpty(sumKey)) headers.Add("Sum of " + sumKey.Replace("|", " : "));
            var rows = map.Values.OrderBy(v => string.Join("\u0001", v.Item1), StringComparer.OrdinalIgnoreCase).Select(v =>
            {
                var r = v.Item1.ToList();
                r.Add(v.Item2.ToString(CultureInfo.InvariantCulture));
                if (!string.IsNullOrEmpty(sumKey)) r.Add(v.Item3.ToString("0.###", CultureInfo.InvariantCulture));
                return (IList<string>)r;
            }).ToList();
            var total = groupKeys.Select((k, i) => i == 0 ? "TOTAL" : "").ToList();
            total.Add(items.Count.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(sumKey)) total.Add(map.Values.Sum(v => v.Item3).ToString("0.###", CultureInfo.InvariantCulture));
            rows.Add(total);
            Csv.Write(path, headers, rows);
            return map.Count;
        }

        public override PtPage CreatePage()
        {
            var pg = new PtPage(Title, "Count parts grouped by up to 3 properties, e.g. Line No > Type > Bore. Optional sum (Length).");
            var scope = new ScopeRow(pg, "bom");
            var keys = ModelKeys.Get();
            var useful = Guess.Useful(keys);
            var g1 = pg.AddRow("Group by 1", new PropCombo(keys, Settings.Get("bom.g1", Guess.LineNo(keys))));
            var g2 = pg.AddRow("Group by 2", new PropCombo(keys, Settings.Get("bom.g2", Guess.Pick(keys, "TYPE", "Type"))));
            var g3 = pg.AddRow("Group by 3", new PropCombo(keys, Settings.Get("bom.g3", Guess.Pick(keys, "BORE", "HBOR", "Size"))));
            var sum = pg.AddRow("Sum (optional)", new PropCombo(keys, Settings.Get("bom.sum", Guess.Pick(keys, "LENG", "Length"))));
            pg.AddButton("Create BOM...", () =>
            {
                var gk = new[] { g1.Key, g2.Key, g3.Key }.Where(k => k.Length > 0).ToList();
                if (gk.Count == 0) { pg.SetStatus("Choose at least one Group by property.", true); return; }
                var items = scope.Items(pg);
                if (items == null) return;
                string path = PtPage.AskSave("BOM_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv");
                if (path == null) return;
                Settings.Set("bom.g1", g1.Key); Settings.Set("bom.g2", g2.Key); Settings.Set("bom.g3", g3.Key); Settings.Set("bom.sum", sum.Key);
                int n = Build(path, items, gk, sum.Key, scope.Inherit.Checked);
                if (n < 0) { pg.SetStatus("Cancelled - no file written."); return; }
                pg.Finished(n + " BOM lines from " + items.Count + " parts.", path);
            }, true);
            return pg;
        }
    }
}
