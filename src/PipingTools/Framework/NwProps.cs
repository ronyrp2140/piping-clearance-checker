using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Navisworks.Api;

namespace PipingTools.Framework
{
    /// <summary>Property helpers shared by all tools. Keys are "Category|Property" (display names).</summary>
    public static class NwProps
    {
        public static Document Doc { get { return Autodesk.Navisworks.Api.Application.ActiveDocument; } }

        public static bool HasModel
        {
            get { var d = Doc; return d != null && !d.IsClear && d.Models.Count > 0; }
        }

        /// <summary>Items to work on: current selection (with descendants) or the whole model.</summary>
        public static List<ModelItem> Scope(bool selectionOnly, bool geometryOnly)
        {
            var d = Doc;
            ResetCache();
            IEnumerable<ModelItem> src;
            if (selectionOnly) { if (d.CurrentSelection.IsEmpty) return new List<ModelItem>(); src = d.CurrentSelection.SelectedItems.DescendantsAndSelf; }
            else src = d.Models.RootItemDescendantsAndSelf;
            var list = new List<ModelItem>();
            foreach (var it in src)
            {
                if (geometryOnly && !it.HasGeometry) continue;
                list.Add(it);
            }
            return list;
        }

        public static string Key(string cat, string prop) { return cat + "|" + prop; }

        public static void Split(string key, out string cat, out string prop)
        {
            int i = key.IndexOf('|');
            cat = i < 0 ? "" : key.Substring(0, i);
            prop = i < 0 ? key : key.Substring(i + 1);
        }

        /// <summary>All property keys found on (a sample of) the items and their ancestors.</summary>
        public static List<string> CollectKeys(IList<ModelItem> items, int maxItems = 3000)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<ModelItem>();
            int step = Math.Max(1, items.Count / Math.Max(1, maxItems));
            for (int i = 0; i < items.Count; i += step)
            {
                for (ModelItem m = items[i]; m != null && seen.Add(m); m = m.Parent)
                    foreach (PropertyCategory c in m.PropertyCategories)
                        foreach (DataProperty p in c.Properties)
                            set.Add(Key(c.DisplayName, p.DisplayName));
            }
            var list = set.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            list.Insert(0, AutoBranch);
            list.Insert(0, AutoLine);
            return list;
        }

        public const string AutoLine = "*Piping|Line No (auto)";
        public const string AutoBranch = "*Piping|Branch (auto)";

        // Ancestors (pipes, branches, zones) are shared by thousands of parts: cache their
        // properties once. Leaf parts are looked up directly (keeps memory low on big models).
        static readonly Dictionary<ModelItem, Dictionary<string, string>> _anc = new Dictionary<ModelItem, Dictionary<string, string>>();
        static readonly Dictionary<ModelItem, string> _paths = new Dictionary<ModelItem, string>();
        static Document _cacheDoc;

        /// <summary>Call at the start of each tool run (model may have changed).</summary>
        public static void ResetCache() { _anc.Clear(); _paths.Clear(); _cacheDoc = Doc; }

        static void CheckDoc() { if (!ReferenceEquals(_cacheDoc, Doc) || _anc.Count > 300000) ResetCache(); }

        static string Direct(ModelItem m, string key)
        {
            string cat, prop;
            Split(key, out cat, out prop);
            DataProperty p = m.PropertyCategories.FindPropertyByDisplayName(cat, prop);
            return p == null ? "" : (Display(p.Value) ?? "").Trim();
        }

        /// <summary>Ancestor lookups are cached lazily, only for the keys actually asked for.</summary>
        static string Cached(ModelItem m, string key, Func<ModelItem, string> compute)
        {
            Dictionary<string, string> d;
            if (!_anc.TryGetValue(m, out d)) _anc[m] = d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string v;
            if (!d.TryGetValue(key, out v)) d[key] = v = compute(m);
            return v;
        }

        static string Own(ModelItem m, string key, bool isStart)
        {
            return isStart ? Direct(m, key) : Cached(m, key, x => Direct(x, key));
        }

        /// <summary>Value of a property on the item; if inherit, walk up to parents (PDMS/E3D/Plant3D
        /// exports often carry Line No / Spec on the pipe or branch, not on each fitting).
        /// Also understands the virtual keys AutoLine / AutoBranch.</summary>
        public static string Value(ModelItem item, string key, bool inherit)
        {
            CheckDoc();
            if (key == AutoLine) return FastLine(item);
            if (key == AutoBranch) return OwnerName(item, "BRAN", false);
            bool start = true;
            for (ModelItem m = item; m != null; m = inherit ? m.Parent : null)
            {
                string s = Own(m, key, start);
                start = false;
                if (s.Length > 0) return s;
                if (!inherit) break;
            }
            return "";
        }

        static readonly string[] LineProps = { "Line Number", "Line Number Tag", "LineNumberTag", "Line No", "LineNo", "Pipeline Number" };

        static string LinePropOf(ModelItem m)
        {
            foreach (PropertyCategory c in m.PropertyCategories)
                foreach (DataProperty p in c.Properties)
                    foreach (var lp in LineProps)
                        if (string.Equals(p.DisplayName, lp, StringComparison.OrdinalIgnoreCase))
                        {
                            string v = (Display(p.Value) ?? "").Trim();
                            if (v.Length > 0) return v;
                        }
            return "";
        }

        /// <summary>Line number for AVEVA PDMS/E3D (name of owning PIPE element) or Plant 3D/others
        /// (first property called Line Number / Line Number Tag...).</summary>
        static string OwnerName(ModelItem item, string avevaType, bool useLineProps)
        {
            bool start = true;
            for (ModelItem m = item; m != null; m = m.Parent)
            {
                string t = Own(m, "AVEVA|TYPE", start);
                if (string.Equals(t, avevaType, StringComparison.OrdinalIgnoreCase))
                {
                    string n = Own(m, "AVEVA|NAME", start);
                    return (n.Length > 0 ? n : (m.DisplayName ?? "")).TrimStart('/');
                }
                if (useLineProps)
                {
                    string v = start ? LinePropOf(m) : Cached(m, "#lineprop", LinePropOf);
                    if (v.Length > 0) return v;
                }
                start = false;
            }
            return "";
        }

        /// <summary>Fast Line No (auto) for big models: a leaf only reads its own TYPE; the owner walk is cached per parent.</summary>
        public static string FastLine(ModelItem item)
        {
            CheckDoc();
            string t = Direct(item, "AVEVA|TYPE");
            if (string.Equals(t, "PIPE", StringComparison.OrdinalIgnoreCase)) return OwnerName(item, "PIPE", true);
            if (item.Parent == null) return t.Length > 0 ? "" : LinePropOf(item);
            if (t.Length == 0) { string v = LinePropOf(item); if (v.Length > 0) return v; }
            return Cached(item.Parent, "#autoline", p => OwnerName(p, "PIPE", true));
        }

        /// <summary>True when the item sits under a source file (e.g. "...INSU.RVM") whose name contains token.</summary>
        public static bool InFileLike(ModelItem item, string token)
        {
            CheckDoc();
            if (string.IsNullOrEmpty(token) || item == null || item.Parent == null) return false;
            return Cached(item.Parent, "#file:" + token, p => FileHas(p, token)) == "1";
        }
        static string FileHas(ModelItem p, string token)
        {
            string n = p.DisplayName ?? "";
            if (System.Text.RegularExpressions.Regex.IsMatch(n, @"\.(rvm|nwc|nwd|dwg|ifc|dgn|rvt|nwf)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                return n.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0 ? "1" : "";
            return p.Parent == null ? "" : Cached(p.Parent, "#file:" + token, q => FileHas(q, token));
        }

        /// <summary>Same as AutoLine but without any caching - used by the self-test to verify the cache.</summary>
        /// <summary>Cached lookup for ancestors (pipes/branches) shared by many parts.</summary>
        public static string Anc(ModelItem m, string key) { CheckDoc(); return Cached(m, key, x => Direct(x, key)); }

        public static string LineNoUncached(ModelItem item)
        {
            for (ModelItem m = item; m != null; m = m.Parent)
            {
                if (string.Equals(Direct(m, "AVEVA|TYPE"), "PIPE", StringComparison.OrdinalIgnoreCase))
                {
                    string n = Direct(m, "AVEVA|NAME");
                    return (n.Length > 0 ? n : (m.DisplayName ?? "")).TrimStart('/');
                }
                string v = LinePropOf(m);
                if (v.Length > 0) return v;
            }
            return "";
        }

        public static string Display(VariantData v)
        {
            try
            {
                if (v == null || v.IsNone) return "";
                if (v.IsDisplayString) return v.ToDisplayString();
                if (v.IsDouble) return v.ToDouble().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                if (v.IsDoubleLength) return v.ToDoubleLength().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                if (v.IsInt32) return v.ToInt32().ToString(System.Globalization.CultureInfo.InvariantCulture);
                string s = v.ToString();
                // VariantData.ToString() yields "DisplayString:abc" style prefixes
                int i = s.IndexOf(':');
                return i > 0 && i < 20 ? s.Substring(i + 1) : s;
            }
            catch { return ""; }
        }

        public static string PathOf(ModelItem item)
        {
            if (item == null) return "";
            string p;
            if (_paths.TryGetValue(item, out p)) return p;
            string parent = item.Parent == null ? "" : PathOf(item.Parent);
            p = parent.Length == 0 ? (item.DisplayName ?? "") : parent + " > " + (item.DisplayName ?? "");
            if (item.Children.Any()) _paths[item] = p; // cache only containers
            return p;
        }

        public static string ModelFile(ModelItem item)
        {
            for (ModelItem m = item; m != null; m = m.Parent)
                if (m.Parent == null) return m.DisplayName ?? "";
            return "";
        }

        public static void Select(IEnumerable<ModelItem> items)
        {
            var c = new ModelItemCollection();
            c.AddRange(items);
            Doc.CurrentSelection.CopyFrom(c);
        }

        public static void SaveSelectionSet(string name, IEnumerable<ModelItem> items)
        {
            var c = new ModelItemCollection();
            c.AddRange(items);
            var ss = new SelectionSet(c) { DisplayName = name };
            Doc.SelectionSets.AddCopy(ss);
        }
    }
}

