using System;
using System.Collections.Generic;
using System.Linq;
using PipingTools.Framework;

internal static class CoreTests
{
    private static int _passed;
    private static void Check(bool value, string why) { if (!value) throw new Exception(why); }
    private static void Test(string name, Action action) { action(); _passed++; Console.WriteLine("PASS " + name); }
    private static MtoCore.Input Input(string type = "VALV", string line = "L1", string size = "150", object source = null)
    {
        return new MtoCore.Input { Source = source, Type = type, Line = line, Size = size, Spec = "A1", CatalogueCode = "CODE" };
    }
    public static int Main()
    {
        try
        {
            Test("classification exclusions and missing values", () => {
                var o = new MtoCore.Options();
                Check(MtoCore.Classify(Input("ATTA"), o) == null, "ATTA");
                Check(MtoCore.Classify(Input("atta"), o) == null, "case-insensitive skip");
                Check(MtoCore.Classify(Input(""), o) == null, "missing type");
                Check(MtoCore.Classify(Input(line: ""), o) == null, "missing required line");
                var excluded = Input(); excluded.ExcludedFile = true; Check(MtoCore.Classify(excluded, o) == null, "excluded file");
                o.PipingOnly = false; var p = MtoCore.Classify(Input(line: ""), o);
                Check(p.Line == "" && p.Quantity == 1 && p.Unit == "NOS", "missing line remains available to pane");
                Check(MtoCore.GroupKey(p).StartsWith("(no line)\u0001"), "legacy line placeholder");
            });
            Test("pipe metres, fallback, disabled geometry and divisor", () => {
                var o = new MtoCore.Options(); var input = Input("tubi"); input.Length = 2345; input.BoxMetres = 9;
                var part = MtoCore.Classify(input, o); Check(part.Quantity == 2.345 && part.Unit == "M", "positive length wins");
                foreach (var length in new[] { double.NaN, 0, -5 }) { input.Length = length; Check(MtoCore.Classify(input, o).Quantity == 9, "box fallback"); }
                o.BoxLength = false; Check(MtoCore.Classify(input, o).Quantity == 0, "zero quantity retained");
                input.Length = 2.5; o.LenDiv = 1; Check(MtoCore.Classify(input, o).Quantity == 2.5, "metre property");
                input.Type = "VALV"; Check(MtoCore.Classify(input, o).Quantity == 1, "nonpipe ignores length");
            });
            Test("catalogue fallback and source snapshot", () => {
                var source = new object(); var input = Input(source: source); var o = new MtoCore.Options();
                var p = MtoCore.Classify(input, o); input.Size = "changed";
                Check(p.Description == "CODE" && p.Size == "150" && ReferenceEquals(p.Source, source), "snapshot and source association");
                o.CodeAsDesc = false; Check(MtoCore.Classify(input, o).Description == "", "disabled fallback");
                input.Description = "Description"; Check(MtoCore.Classify(input, o).Description == "Description", "own description wins");
                input.Description = null; input.CatalogueCode = null; input.Size = null; input.Spec = null;
                Check(MtoCore.Classify(input, o).Size == "" && MtoCore.Classify(input, o).Description == "", "null display fields");
            });
            Test("custom pipe/skip sets preserve caller comparer", () => {
                var o = new MtoCore.Options { PipeTypes = new HashSet<string>(new[] { "HOSE" }), SkipTypes = new HashSet<string>(new[] { "OMIT" }) };
                var input = Input("HOSE"); input.Length = 1000;
                Check(MtoCore.Classify(input, o).Unit == "M", "custom pipe"); input.Type = "hose";
                Check(MtoCore.Classify(input, o).Unit == "NOS", "case-sensitive caller set"); input.Type = "OMIT";
                Check(MtoCore.Classify(input, o) == null, "custom skip");
            });
            Test("group quantities, first labels, exact source occurrences and no implicit dedupe", () => {
                var source = new object(); var o = new MtoCore.Options();
                var first = MtoCore.Classify(Input(source: source), o);
                var secondInput = Input("valv", "l1", source: new object()); secondInput.Spec = "a1";
                var second = MtoCore.Classify(secondInput, o);
                var rows = MtoCore.Aggregate(new[] { first, null, second, first });
                Check(rows.Count == 1 && rows[0].Quantity == 3, "same group including repeated occurrence");
                Check(rows[0].First == first && rows[0].Parts.SequenceEqual(new[] { first, second, first }), "first label and ordered sources");
                Check(ReferenceEquals(rows[0].Parts[0].Source, source), "source identity retained");
                Check(MtoCore.Aggregate(new MtoCore.Part[0]).Count == 0, "empty scope");
            });
            Test("summary grouping retains original lines in contributing parts", () => {
                var o = new MtoCore.Options(); var a = MtoCore.Classify(Input(line: "L1"), o); var b = MtoCore.Classify(Input(line: "L2"), o);
                Check(MtoCore.Aggregate(new[] { a, b }).Count == 2, "default per-line groups");
                var row = MtoCore.Aggregate(new[] { a, b }, p => MtoCore.GroupKey(p, false)).Single();
                Check(row.Quantity == 2 && row.Parts.Select(p => p.Line).SequenceEqual(new[] { "L1", "L2" }), "summary source traceability");
            });
            Test("arbitrary grouping across every subset of line/type/description/size/spec", () => {
                var parts = new List<MtoCore.Part>(); var o = new MtoCore.Options();
                for (int n = 0; n < 32; n++) {
                    var i = Input((n & 1) == 0 ? "VALV" : "FLAN", (n & 2) == 0 ? "L1" : "L2", (n & 4) == 0 ? "80" : "150", new object());
                    i.Spec = (n & 8) == 0 ? "A1" : "B2"; i.Description = (n & 16) == 0 ? "A" : "B";
                    parts.Add(MtoCore.Classify(i, o));
                }
                for (int mask = 0; mask < 32; mask++) {
                    int flags = mask;
                    var rows = MtoCore.Aggregate(parts, p => string.Join("|", new[] { p.Type, p.Line, p.Size, p.Spec, p.Description }
                        .Where((v, n) => (flags & (1 << n)) != 0)));
                    int dimensions = Enumerable.Range(0, 5).Count(n => (flags & (1 << n)) != 0);
                    Check(rows.Count == (1 << dimensions) && rows.All(r => r.Quantity == 32 / rows.Count), "subset " + mask);
                    Check(rows.SelectMany(r => r.Parts).Count() == 32, "sources for subset " + mask);
                }
            });
            Test("family grouping can use caller metadata and preserve units", () => {
                var o = new MtoCore.Options(); var valve = MtoCore.Classify(Input(source: "valve-family"), o);
                var flange = MtoCore.Classify(Input("FLAN", source: "flange-family"), o);
                var tubeInput = Input("TUBE", source: "pipe-family"); tubeInput.Length = 5000; var tube = MtoCore.Classify(tubeInput, o);
                var rows = MtoCore.Aggregate(new[] { valve, flange, tube }, p => p.Source + "|" + p.Unit);
                Check(rows.Count == 3 && rows[2].Quantity == 5 && rows[2].First.Unit == "M", "family extension without MTO duplication");
            });
            Test("missing types are opt-in and legacy defaults still exclude them", () => {
                var input = Input(""); var options = new MtoCore.Options();
                Check(MtoCore.Classify(input, options) == null, "legacy missing type");
                options.IncludeMissingType = true;
                var part = MtoCore.Classify(input, options); Check(part.Type == "" && part.Quantity == 1 && part.Unit == "NOS", "opt-in unknown component");
                input.Type = null; Check(MtoCore.Classify(input, options).Type == "", "null type");
                input.ExcludedFile = true; Check(MtoCore.Classify(input, options) == null, "exclusions still apply");
            });
            Test("external quantity retains fields and source without mutating classification", () => {
                var part = MtoCore.Classify(Input(source: new object()), new MtoCore.Options());
                var external = MtoCore.WithQuantity(part, 3);
                Check(part.Quantity == 1 && external.Quantity == 3 && ReferenceEquals(part.Source, external.Source), "nonmutating external quantity");
                Check(external.Description == part.Description && external.Spec == part.Spec && external.Unit == part.Unit, "fields preserved");
                Check(MtoCore.Aggregate(new[] { external, MtoCore.WithQuantity(part, 2) }).Single().Quantity == 5, "shared external aggregation");
                foreach (double bad in new[] { -1, double.NaN, double.PositiveInfinity }) {
                    bool rejected = false; try { MtoCore.WithQuantity(part, bad); } catch (ArgumentOutOfRangeException) { rejected = true; }
                    Check(rejected, "invalid external quantity");
                }
            });
            Console.WriteLine("Pure core: " + _passed + " passed, 0 failed"); return 0;
        }
        catch (Exception ex) { Console.WriteLine("FABC " + ex); return 1; }
    }
}
