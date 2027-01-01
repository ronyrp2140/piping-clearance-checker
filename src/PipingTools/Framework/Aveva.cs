using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Navisworks.Api;

namespace PipingTools.Framework
{
    /// <summary>AVEVA/PDMS (RVM -> Navisworks) helpers: null values, spec names, size, implicit tubes, lengths.</summary>
    public static class Aveva
    {
        public const string Type = "AVEVA|TYPE", Spre = "AVEVA|SPRE", Pspe = "AVEVA|PSPE", Hbor = "AVEVA|HBOR", Bore = "AVEVA|BORE", CompBore = "AVEVA|:COMPBORE", Leng = "AVEVA|LENG";

        /// <summary>AVEVA writes unset / =0/0 / Nulref for empty references.</summary>
        public static string Clean(string v)
        {
            v = (v ?? "").Trim();
            if (v.Length == 0) return "";
            var l = v.ToLowerInvariant();
            if (l == "unset" || l == "nulref" || l == "=0/0" || l == "0mm" || l == "0" || l == "na") return "";
            return v;
        }

        public static string AVal(ModelItem it, string key) { return it == null || string.IsNullOrEmpty(key) ? "" : Clean(NwProps.Anc(it, key)); }
        public static string Val(ModelItem it, string key) { return it == null || string.IsNullOrEmpty(key) ? "" : Clean(NwProps.Value(it, key, false)); }

        /// <summary>Owning BRANCH (first ancestor with TYPE BRAN), or null.</summary>
        public static ModelItem Branch(ModelItem it)
        {
            return it == null || it.Parent == null ? null : BranchOf(it.Parent);
        }
        static readonly Dictionary<ModelItem, ModelItem> _bran = new Dictionary<ModelItem, ModelItem>();
        static Document _branDoc;
        /// <summary>Branch for an ancestor node, cached (thousands of parts share one branch).</summary>
        static ModelItem BranchOf(ModelItem p)
        {
            if (!ReferenceEquals(_branDoc, NwProps.Doc) || _bran.Count > 300000) { _bran.Clear(); _branDoc = NwProps.Doc; }
            ModelItem r;
            if (_bran.TryGetValue(p, out r)) return r;
            string t = AVal(p, Type);
            r = t == "BRAN" ? p : t == "PIPE" || p.Parent == null ? null : BranchOf(p.Parent);
            _bran[p] = r;
            return r;
        }
        public static void ResetCache() { _bran.Clear(); }
        /// <summary>Unnamed geometry directly under a BRANCH = the implicit pipe tube RVM exports.</summary>
        public static bool IsImplicitTube(ModelItem it)
        {
            return Val(it, Type).Length == 0 && it.Parent != null && AVal(it.Parent, Type) == "BRAN";
        }

        public static string ItemType(ModelItem it, string typeKey)
        {
            string t = Val(it, typeKey);
            if (t.Length == 0 && IsImplicitTube(it)) return "TUBE";
            return t;
        }

        /// <summary>"/A93A_E/EL90BWTT" -> "A93A_E".</summary>
        public static string SpecRoot(string spre)
        {
            spre = Clean(spre);
            if (spre.StartsWith("/")) return spre.Substring(1).Split('/')[0];
            return spre;
        }
        /// <summary>"/A93A_E/EL90BWTT" -> "EL90BWTT" (catalogue component code).</summary>
        public static string SpecLeaf(string spre)
        {
            spre = Clean(spre);
            int i = spre.LastIndexOf('/');
            return i >= 0 && i < spre.Length - 1 && spre.IndexOf('/', 1) > 0 ? spre.Substring(i + 1) : "";
        }

        /// <summary>Part spec: root of SPRE, or the branch/pipe PSPE.</summary>
        public static string Spec(ModelItem it, string spreKey, string pspeKey)
        {
            string s = SpecRoot(Val(it, spreKey));
            if (s.Length > 0) return s;
            var b = Branch(it);
            return SpecRoot(b != null ? AVal(b, pspeKey) : Clean(NwProps.Value(it, pspeKey, true)));
        }

        /// <summary>Size: part's own bore property, else the branch head bore (HBOR).</summary>
        public static string Size(ModelItem it, string sizeKey, bool branchFallback)
        {
            foreach (var k in (sizeKey ?? "").Split(';'))
            {
                string v = Val(it, k.Trim());
                if (v.Length > 0) return v;
            }
            if (!branchFallback) return "";
            var b = Branch(it);
            return b == null ? "" : AVal(b, Hbor);
        }

        public static double Num(string v)
        {
            double d;
            var n = new string((v ?? "").TakeWhile(c => char.IsDigit(c) || c == '.' || c == '-').ToArray());
            return double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : double.NaN;
        }

        /// <summary>Metres per model unit.</summary>
        public static double UnitToMetre()
        {
            switch (NwProps.Doc.Units)
            {
                case Units.Millimeters: return 0.001;
                case Units.Centimeters: return 0.01;
                case Units.Feet: return 0.3048;
                case Units.Inches: return 0.0254;
                case Units.Kilometers: return 1000;
                default: return 1.0;
            }
        }

        /// <summary>Tube length estimate from its bounding box (m): sqrt(dx2+dy2+dz2 - 2*D2), D = smallest side (OD).
        /// Exact for tubes along an axis; close for skewed straight runs.</summary>
        public static double BoxLength(ModelItem it)
        {
            var bb = it.BoundingBox();
            if (bb == null || bb.IsEmpty) return 0;
            double dx = bb.Max.X - bb.Min.X, dy = bb.Max.Y - bb.Min.Y, dz = bb.Max.Z - bb.Min.Z;
            double d = Math.Min(dx, Math.Min(dy, dz));
            double l2 = dx * dx + dy * dy + dz * dz - 2 * d * d;
            return (l2 > 0 ? Math.Sqrt(l2) : Math.Max(dx, Math.Max(dy, dz))) * UnitToMetre();
        }
    }
}

