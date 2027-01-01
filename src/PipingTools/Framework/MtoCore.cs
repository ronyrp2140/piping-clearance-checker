using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PipingTools.Framework
{
    /// <summary>In-memory MTO classification and grouping. No Navisworks, UI or file access.</summary>
    public static class MtoCore
    {
        /// <summary>Values resolved by a reader (cleaned strings, branch fallbacks and model units).
        /// Source is an opaque caller-owned handle; the core never reads or modifies it.</summary>
        public sealed class Input
        {
            public object Source;
            public string Line = "", Type = "", Description = "", CatalogueCode = "", Size = "", Spec = "";
            public double Length = double.NaN, BoxMetres;
            public bool ExcludedFile;
        }

        public sealed class Options
        {
            public ISet<string> PipeTypes = new HashSet<string>(new[] { "TUBE", "TUBI", "PIPE SEGMENT" }, StringComparer.OrdinalIgnoreCase);
            public ISet<string> SkipTypes = new HashSet<string>(new[] { "ATTA" }, StringComparer.OrdinalIgnoreCase);
            public bool PipingOnly = true, CodeAsDesc = true, BoxLength = true;
            // Opt-in for non-AVEVA consumers; legacy MTO still excludes missing types.
            public bool IncludeMissingType;
            public double LenDiv = 1000.0;
        }

        /// <summary>One classified occurrence. Missing line stays empty; display placeholders belong to the exporter.</summary>
        public sealed class Part
        {
            public object Source { get; private set; }
            public string Line { get; private set; }
            public string Type { get; private set; }
            public string Description { get; private set; }
            public string Size { get; private set; }
            public string Spec { get; private set; }
            public string Unit { get; private set; }
            public double Quantity { get; private set; }

            internal Part(Input input, string description, bool pipe, double quantity)
            {
                Source = input.Source; Line = input.Line ?? ""; Type = input.Type ?? "";
                Description = description; Size = input.Size ?? ""; Spec = input.Spec ?? "";
                Unit = pipe ? "M" : "NOS"; Quantity = quantity;
            }
        }

        /// <summary>Group quantity and its contributing parts, in input order.
        /// First supplies the original display labels; custom groups may span several labels.</summary>
        public sealed class Row
        {
            private readonly List<Part> _parts = new List<Part>();
            public string Key { get; private set; }
            public Part First { get; private set; }
            public double Quantity { get; private set; }
            public ReadOnlyCollection<Part> Parts { get; private set; }

            internal Row(string key, Part first) { Key = key; First = first; Parts = _parts.AsReadOnly(); }
            internal void Add(Part part) { _parts.Add(part); Quantity += part.Quantity; }
        }

        /// <summary>Returns null for excluded files, missing required line/type, or skipped types.
        /// Inputs are already cleaned by the reader; lengths use the configured divisor or resolved box metres.</summary>
        public static Part Classify(Input input, Options options)
        {
            if (input == null) throw new ArgumentNullException("input");
            if (options == null) throw new ArgumentNullException("options");
            if (input.ExcludedFile || (options.PipingOnly && string.IsNullOrEmpty(input.Line)) ||
                (!options.IncludeMissingType && string.IsNullOrEmpty(input.Type)) || options.SkipTypes.Contains(input.Type ?? "")) return null;
            string description = input.Description ?? "";
            if (description.Length == 0 && options.CodeAsDesc) description = input.CatalogueCode ?? "";
            bool pipe = options.PipeTypes.Contains(input.Type);
            double quantity = pipe ? (!double.IsNaN(input.Length) && input.Length > 0 ? input.Length / options.LenDiv :
                (options.BoxLength ? input.BoxMetres : 0)) : 1;
            return new Part(input, description, pipe, quantity);
        }

        /// <summary>Use an explicit quantity from an external list with the same classified fields/unit.
        /// Does not modify the original part or introduce any file/property-reading behavior.</summary>
        public static Part WithQuantity(Part part, double quantity)
        {
            if (part == null) throw new ArgumentNullException("part");
            if (double.IsNaN(quantity) || double.IsInfinity(quantity) || quantity < 0) throw new ArgumentOutOfRangeException("quantity");
            return new Part(new Input { Source = part.Source, Line = part.Line, Type = part.Type, Size = part.Size, Spec = part.Spec },
                part.Description, part.Unit == "M", quantity);
        }

        /// <summary>Legacy MTO key: line, type, description, size, spec. Keeps the original separator and casing rules.</summary>
        public static string GroupKey(Part part, bool perLine = true)
        {
            return string.Join("\u0001", perLine ? (part.Line.Length == 0 ? "(no line)" : part.Line) : "",
                part.Type, part.Description, part.Size, part.Spec);
        }

        /// <summary>Case-insensitive grouping, preserving first-seen labels and group order.
        /// Supply a key selector for arbitrary groups (include Unit when grouping different item types).
        /// Null classifications are ignored. Occurrences are NOT deduplicated: scope/component dedupe is the caller's job.</summary>
        public static ReadOnlyCollection<Row> Aggregate(IEnumerable<Part> parts, Func<Part, string> groupKey = null)
        {
            if (parts == null) throw new ArgumentNullException("parts");
            var accumulator = new Accumulator(groupKey);
            foreach (var part in parts) accumulator.Add(part);
            return accumulator.Rows;
        }

        /// <summary>The same aggregation in caller-controlled slices. No native/UI access.</summary>
        public sealed class Accumulator
        {
            private readonly Dictionary<string, Row> _map = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
            private readonly List<Row> _rows = new List<Row>();
            private readonly Func<Part, string> _key;
            public ReadOnlyCollection<Row> Rows { get; private set; }
            public Accumulator(Func<Part, string> key = null) { _key = key ?? (p => GroupKey(p)); Rows = _rows.AsReadOnly(); }
            public void Add(Part part)
            {
                if (part == null) return;
                string key = _key(part);
                Row row;
                if (!_map.TryGetValue(key, out row)) { row = new Row(key, part); _map.Add(key, row); _rows.Add(row); }
                row.Add(part);
            }
        }
    }
}
