using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Navisworks.Api;

namespace PipingTools.Framework
{
    /// <summary>Parts grouped by line number (or any key). Built once, used by Line Browser / Compare / Spec check / MTO.</summary>
    public sealed class LineIndex
    {
        public readonly string Key;
        public readonly Dictionary<string, List<ModelItem>> Lines = new Dictionary<string, List<ModelItem>>(StringComparer.OrdinalIgnoreCase);
        public readonly List<ModelItem> NoLine = new List<ModelItem>();
        public bool Cancelled;

        /// <summary>Empty index for callers that feed items in UI-thread slices. No progress dialog or message pumping.</summary>
        public LineIndex(string key) { Key = key; }

        /// <summary>Add one item using the same lookup as the original synchronous constructor.</summary>
        public void Add(ModelItem item, bool inherit)
        {
            string v = NwProps.Value(item, Key, inherit);
            if (v.Length == 0) { NoLine.Add(item); return; }
            List<ModelItem> line;
            if (!Lines.TryGetValue(v, out line)) Lines[v] = line = new List<ModelItem>();
            line.Add(item);
        }

        public LineIndex(IList<ModelItem> items, string key, bool inherit)
        {
            Key = key;
            using (var pr = new PtProgress("Piping Tools - reading line numbers", items.Count))
                foreach (var it in items)
                {
                    if (!pr.Step()) { Cancelled = true; break; }
                    Add(it, inherit);
                }
        }

        public IEnumerable<string> Sorted { get { return Lines.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase); } }

        /// <summary>Normalise a line number for comparing list vs model: upper case, no spaces, no leading '/'.</summary>
        public static string Norm(string s)
        {
            if (s == null) return "";
            var t = new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray()).TrimStart('/').ToUpperInvariant();
            return t;
        }
    }

    public static class Viz
    {
        /// <summary>Hide everything except the given parts (keeps their parents visible).</summary>
        public static void Isolate(ICollection<ModelItem> keep)
        {
            var doc = NwProps.Doc;
            doc.Models.ResetAllHidden();
            var keepSet = new HashSet<ModelItem>(keep);
            var anc = new HashSet<ModelItem>();
            foreach (var k in keep) for (var m = k.Parent; m != null && anc.Add(m); m = m.Parent) { }
            var hide = new ModelItemCollection();
            foreach (var root in doc.Models.RootItems)
                if (!anc.Contains(root) && !keepSet.Contains(root)) hide.Add(root);
            foreach (var a in anc)
            {
                if (keepSet.Contains(a)) continue;
                foreach (var c in a.Children)
                    if (!anc.Contains(c) && !keepSet.Contains(c)) hide.Add(c);
            }
            doc.Models.SetHidden(hide, true);
        }

        public static void Zoom(IEnumerable<ModelItem> items)
        {
            var doc = NwProps.Doc;
            var c = new ModelItemCollection();
            c.AddRange(items);
            if (c.Count == 0) return;
            var box = c.BoundingBox();
            if (box == null || box.IsEmpty) return;
            var vp = doc.CurrentViewpoint.Value.CreateCopy();
            vp.ZoomBox(box);
            doc.CurrentViewpoint.CopyFrom(vp);
        }

        /// <summary>Saved viewpoint looking at the given box (with a margin) - optional folder.</summary>
        public static SavedViewpoint ViewpointFor(BoundingBox3D box, string name, double margin)
        {
            var doc = NwProps.Doc;
            var vp = doc.CurrentViewpoint.Value.CreateCopy();
            if (box != null && !box.IsEmpty)
            {
                var d = new Vector3D(margin, margin, margin);
                vp.ZoomBox(new BoundingBox3D(box.Min - d, box.Max + d));
            }
            return new SavedViewpoint(vp) { DisplayName = name };
        }
    }
}
