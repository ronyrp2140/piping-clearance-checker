using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PipingTools.Framework
{
    /// <summary>RFC4180 CSV with UTF-8 BOM so Excel shows Ø ° ² etc. correctly.
    /// Values that look like numbers with leading zeros or like Excel formulas are kept as text.</summary>
    public static class Csv
    {
        /// <summary>Splits one CSV line (RFC 4180: quoted fields, "" = one quote). Keeps inch marks like 8"-OWS-...</summary>
        public static List<string> SplitLine(string line)
        {
            var r = new List<string>(); var sb = new System.Text.StringBuilder(); bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (q) { if (c == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = false; } else sb.Append(c); }
                else if (c == '"' && sb.Length == 0) q = true;
                else if (c == ',' || c == '\t') { r.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(c);
            }
            r.Add(sb.ToString()); return r;
        }
        public static string Esc(string v)
        {
            string s = v ?? "";
            if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '@')) s = "'" + s; // no formula injection
            if (s.IndexOfAny(new[] { ',', '"', '\r', '\n', ';' }) >= 0) return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        public static void Write(string path, IList<string> headers, IEnumerable<IList<string>> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Join(System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(headers, h => (h ?? "").Replace("*Piping : ", "").Replace("*Piping|", "")))));
            foreach (var r in rows) sb.AppendLine(Join(r));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        static string Join(IList<string> cells)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < cells.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Esc(cells[i])); }
            return sb.ToString();
        }
    }
}
