using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PipingTools.Framework
{
    /// <summary>Original BOQ layout over the reusable in-memory rows.</summary>
    public static class MtoCsv
    {
        public static int Write(string path, IEnumerable<MtoCore.Row> groups, bool perLine, double totalMetres)
        {
            var rows = new List<IList<string>>();
            int sr = 0;
            var ci = CultureInfo.InvariantCulture;
            Func<MtoCore.Part, string> line = p => perLine ? (p.Line.Length == 0 ? "(no line)" : p.Line) : "";
            // Line blocks intentionally remain case-sensitive, as in the original exporter.
            foreach (var g in groups.GroupBy(r => line(r.First)).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                double nos = 0, m = 0;
                foreach (var row in g.OrderBy(r => r.First.Unit == "M" ? 0 : 1).ThenBy(r => r.First.Type)
                    .ThenBy(r => SortSize(r.First.Size)).ThenBy(r => r.First.Description))
                {
                    var v = row.First; double q = row.Quantity;
                    if (v.Unit == "M") m += q; else nos += q;
                    rows.Add(new List<string> { (++sr).ToString(), line(v), v.Type, v.Description, v.Size, v.Spec,
                        q.ToString(v.Unit == "M" ? "0.00" : "0", ci), v.Unit });
                }
                if (perLine)
                {
                    rows.Add(new List<string> { "", "Subtotal " + g.Key, "", "", "", "", nos.ToString("0", ci) + " NOS + " + m.ToString("0.00", ci) + " M", "" });
                    rows.Add(new List<string> { "", "", "", "", "", "", "", "" });
                }
            }
            rows.Add(new List<string> { "", "TOTAL", "", "", "", "", "pipe " + totalMetres.ToString("0.00", ci) + " M", "" });
            Csv.Write(path, new[] { "Sr No", "Line No", "Item", "Description", "Size", "Spec", "Qty", "Unit" }, rows);
            return sr;
        }

        private static double SortSize(string value) { double d = Aveva.Num(value); return double.IsNaN(d) ? double.MaxValue : d; }
    }
}
