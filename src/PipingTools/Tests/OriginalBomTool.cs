// Frozen before Step 1 from commit 9570b30751b1ee3d25802b32e387e4a28fc97a3e. Do not regenerate.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Navisworks.Api;
using PipingTools.Framework;
namespace PipingTools.Tools
{
    public static class OriginalBomTool
    {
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

    }
}
