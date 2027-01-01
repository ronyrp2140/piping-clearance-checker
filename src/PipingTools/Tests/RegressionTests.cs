using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Navisworks.Api;
using PipingTools.Framework;
using PipingTools.Tools;

internal static class RegressionTests
{
    private static int _passed;
    private static string _golden, _out;
    private static bool _capture;
    private static void Check(bool value, string why) { if (!value) throw new Exception(why); }
    private static void Test(string name, Action action) { action(); _passed++; Console.WriteLine("PASS " + name); }
    private static ModelItem Part(ModelItem parent, string type, string size = "", string desc = "", string spre = "")
    {
        return parent.Add(type).Set(Aveva.Type, type).Set(Aveva.Bore, size).Set("AVEVA|DESC", desc).Set(Aveva.Spre, spre);
    }
    private static ModelItem Branch(ModelItem root, string line, string bore, string spec)
    {
        return root.Add(line).Set(Aveva.Type, "PIPE").Set("AVEVA|NAME", "/" + line).Set(Aveva.Pspe, "/PIPE-SPEC")
            .Add("branch").Set(Aveva.Type, "BRAN").Set(Aveva.Hbor, bore).Set(Aveva.Pspe, spec);
    }
    private static void Box(ModelItem part, double length)
    {
        part.Box = new BoundingBox3D(new Point3D(0, 0, 0), new Point3D(length, 10, 10));
    }
    private static List<ModelItem> Fixture()
    {
        var doc = new Document(); Application.ActiveDocument = doc;
        var root = new ModelItem("PIPING.rvm"); doc.Models.RootItems.Add(root);
        var b = Branch(root, "Z-20", "80mm", "/B2");
        var a = Branch(root, "a-10", "150", "/A1");
        var caseLine = Branch(root, "A-10", "150", "/A1");
        var implicitTube = a.Add("unnamed"); Box(implicitTube, 2345);
        var boxTube = Part(b, "TUBI").Set(Aveva.Leng, "-5mm"); Box(boxTube, 1200);
        var invalidTube = Part(b, "PIPE SEGMENT").Set(Aveva.Leng, "invalid"); Box(invalidTube, 700);
        var zeroTube = Part(b, "TUBE").Set(Aveva.Leng, "0mm"); Box(zeroTube, 500);
        var insu = new ModelItem("plant_insu.RVM"); doc.Models.RootItems.Add(insu);
        var ib = Branch(insu, "Z-20", "80", "/B2");
        var missing = Part(root, "PCOM", "unset", "Nulref", "=0/0");
        var inherited = root.Add("inherited").Set(Aveva.Pspe, "/P3").Set("Plant|Line Number", "fallback-line");
        var fallback = Part(inherited, "CAP", "0", "na", "0mm");
        var items = new List<ModelItem> {
            Part(b, "VALV", "100", "Gate", "/B2/GATE"),
            Part(a, "TUBE", "150").Set(Aveva.Leng, "1234.5mm"),
            Part(a, "ELBO", "100", "Z elbow", "/A1/Z"),
            Part(a, "ELBO", "20", "B elbow", "/A1/B"),
            Part(a, "ELBO", "20", "A elbow", "/A1/A"),
            Part(a, "ELBO", "unknown", "Last", "/A1/LAST"),
            Part(caseLine, "elbo", "20", "a ELBOW", "/a1/A"),
            Part(caseLine, "FLAN", "80", "Separate line case", "/A1/F"),
            implicitTube, boxTube, invalidTube, zeroTube,
            Part(a, "REDU", "unset", "", "/A1/RED-CODE").Set(Aveva.CompBore, "150 x 80"),
            Part(a, "TEE", "0mm", "", "/A1/TEE-CODE"),
            Part(a, "ATTA", "150", "Support"), Part(ib, "VALV", "80", "Insulation"),
            missing, fallback, root.Add("no type"),
            Part(a, "VALV", "80", "quote, \"inch\"; Ø\r\nnext line", "/A1/Q"),
            Part(a, "VALV", "80", "=SUM(1,2)", "/A1/F"),
            Part(a, "VALV", "80", "+cmd", "/A1/F"),
            Part(a, "VALV", "80", "@formula", "/A1/F"),
            Part(a, "VALV", "80", "-legacy text", "/A1/F"),
            Part(a, "VALV", "80", "00123", "/A1/F"),
            Part(a, "TUBE", "50").Set(Aveva.Leng, "unset"),
            Part(a, "COUP", "", "", "PLAIN-SPEC"),
            Part(a, "UNIO", "", "", "/ROOT/")
        };
        // Custom keys test every public property selector and metre divisor.
        var custom = Part(b, "PCOM").Set("Custom|Line", "=custom,line").Set("Custom|Type", "HOSE")
            .Set("Custom|Desc", "custom description").Set("Custom|Size2", "6in")
            .Set("Custom|Spre", "/CUSTOM/CODE").Set("Custom|Length", "2.5m");
        items.Add(custom);
        b.Set("Custom|Pspe", "/CUSTOM-FALLBACK");
        items.Add(Part(b, "PCOM").Set("Custom|Type", "HOSE").Set("Custom|Length", "3m"));
        foreach (var item in items) item.Set("Test|Amount", "2.75 kg");
        items[0].Set("Test|Amount", "-1.25 kg"); items[1].Set("Test|Amount", "bad");
        items[2].Set("Test|Amount", ".5m");
        return items;
    }
    private static OriginalMtoTool.Opt Original(MtoTool.Opt options)
    {
        var result = new OriginalMtoTool.Opt();
        foreach (var field in typeof(MtoTool.Opt).GetFields()) typeof(OriginalMtoTool.Opt).GetField(field.Name).SetValue(result, field.GetValue(options));
        return result;
    }
    private static void Bytes(string name, string original, string current)
    {
        var expected = File.ReadAllBytes(original);
        Check(expected.Length >= 3 && expected[0] == 0xef && expected[1] == 0xbb && expected[2] == 0xbf, name + " UTF8 BOM");
        Check(expected.SequenceEqual(File.ReadAllBytes(current)), name + " original/current CSV bytes differ");
        string path = Path.Combine(_golden, name + ".csv");
        if (_capture) { Check(!File.Exists(path), "Refusing to overwrite golden " + path); File.WriteAllBytes(path, expected); }
        Check(expected.SequenceEqual(File.ReadAllBytes(path)), name + " frozen golden differs");
    }
    private static void Mto(string name, MtoTool.Opt options, List<ModelItem> items = null)
    {
        items = items ?? Fixture();
        string before = Path.Combine(_out, name + "-original.csv"), after = Path.Combine(_out, name + "-current.csv");
        double originalMetres, currentMetres;
        int originalRows = OriginalMtoTool.Build(before, items, Original(options), out originalMetres);
        int currentRows = MtoTool.Build(after, items, options, out currentMetres);
        Check(originalRows == currentRows && originalMetres.Equals(currentMetres), name + " return values");
        Bytes(name, before, after);
    }
    private static void Bom(string name, IList<string> keys, string sum, bool inherit)
    {
        var items = Fixture();
        string before = Path.Combine(_out, name + "-original.csv"), after = Path.Combine(_out, name + "-current.csv");
        int originalRows = OriginalBomTool.Build(before, items, keys, sum, inherit);
        int currentRows = BomTool.Build(after, items, keys, sum, inherit);
        Check(originalRows == currentRows, name + " return value"); Bytes(name, before, after);
    }
    public static int Main(string[] args)
    {
        try
        {
            _golden = args[0]; _out = args[1]; _capture = args[2] == "capture";
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            if (_capture) Directory.CreateDirectory(_golden);
            for (int mask = 0; mask < 32; mask++)
            {
                int bits = mask;
                Test("MTO all boolean options " + bits, () => Mto("mto-options-" + bits.ToString("D2"), new MtoTool.Opt {
                    PerLine = (bits & 1) != 0, PipingOnly = (bits & 2) != 0, BranchBore = (bits & 4) != 0,
                    CodeAsDesc = (bits & 8) != 0, BoxLength = (bits & 16) != 0 }));
            }
            Test("MTO custom keys/types/skips/metres/no exclusion", () => Mto("mto-custom", new MtoTool.Opt {
                LineKey = "Custom|Line", TypeKey = "Custom|Type", DescKey = "Custom|Desc", SizeKey = "Custom|Size1; Custom|Size2",
                SpreKey = "Custom|Spre", PspeKey = "Custom|Pspe", LenKey = "Custom|Length", LenDiv = 1,
                PipeTypes = new HashSet<string>(new[] { "HOSE" }), SkipTypes = new HashSet<string>(new[] { "TUBE" }), ExcludeFile = "", PipingOnly = false }));
            Test("MTO include INSU and ATTA/custom file exclusion", () => {
                Mto("mto-include", new MtoTool.Opt { ExcludeFile = null, SkipTypes = new HashSet<string>() });
                Mto("mto-file", new MtoTool.Opt { ExcludeFile = "PIPING" });
            });
            Test("MTO no pipe types/null size key", () => Mto("mto-no-pipe", new MtoTool.Opt { PipeTypes = new HashSet<string>(), SizeKey = null }));
            Test("MTO empty input", () => Mto("mto-empty", new MtoTool.Opt(), new List<ModelItem>()));
            Test("MTO culture-dependent sorting retained", () => {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR"); Mto("mto-fr", new MtoTool.Opt());
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            });
            Test("golden independently checked totals/order/quoting/fallbacks", () => {
                string s = File.ReadAllText(Path.Combine(_golden, "mto-options-31.csv"));
                Check(s.Contains("pipe 5.98 M"), "expected 1.2345 + 2.345 + 1.2 + .7 + .5 metres");
                Check(s.IndexOf(",TUBE,") < s.IndexOf(",ELBO,"), "pipes first");
                Check(s.IndexOf(",A elbow,20,") < s.IndexOf(",Z elbow,100,"), "numeric size order");
                Check(s.Contains(",ELBO,A elbow,20,A1,2,NOS"), "case-insensitive grouping keeps first label");
                Check(s.Contains("Subtotal a-10") && s.Contains("Subtotal A-10") && s.Contains("Subtotal Z-20"), "legacy line casing and subtotals");
                Check(s.Contains(",TEE,TEE-CODE,150,A1,1,NOS") && s.Contains(",REDU,RED-CODE,150 x 80,A1,1,NOS"), "bore/code fallbacks");
                Check(s.Contains("\"quote, \"\"inch\"\"; Ø\r\nnext line\"") && s.Contains("\"'=SUM(1,2)\"") && s.Contains("'+cmd") && s.Contains("'@formula"), "CSV safety");
                Check(s.Contains(",-legacy text,") && s.Contains(",00123,"), "preserve legacy minus/leading-zero behavior");
                Check(!s.Contains("Insulation") && !s.Contains("Support"), "exclusions");
                Check(File.ReadAllText(Path.Combine(_golden, "mto-options-29.csv")).Contains("(no line)"), "missing line");
                Check(!File.ReadAllText(Path.Combine(_golden, "mto-options-30.csv")).Contains("Subtotal"), "summary");
            });
            Test("BOM three keys/sum/inherited values", () => Bom("bom-sum", new[] { NwProps.AutoLine, Aveva.Type, Aveva.Hbor }, "Test|Amount", true));
            Test("BOM quoting/formulas/blanks/no sum", () => Bom("bom-desc", new[] { "AVEVA|DESC" }, "", false));
            Test("BOM no inheritance with sum", () => Bom("bom-own", new[] { Aveva.Pspe, Aveva.Bore }, "Test|Amount", false));
            Test("MTO/BOM cancellation at every item leaves no file; partial metres unchanged", () => {
                var items = Fixture(); var options = new MtoTool.Opt();
                for (int at = 1; at <= items.Count; at++)
                {
                    PtProgress.CancelAt = at;
                    string p = Path.Combine(_out, "cancel-" + at + ".csv");
                    double a, b;
                    Check(OriginalMtoTool.Build(p, items, Original(options), out a) == -1 && !File.Exists(p), "original MTO cancellation");
                    Check(MtoTool.Build(p, items, options, out b) == -1 && !File.Exists(p) && a.Equals(b), "current MTO cancellation");
                    Check(OriginalBomTool.Build(p, items, new[] { Aveva.Type }, "", false) == -1 && !File.Exists(p), "original BOM cancellation");
                    Check(BomTool.Build(p, items, new[] { Aveva.Type }, "", false) == -1 && !File.Exists(p), "current BOM cancellation");
                }
                string existing = Path.Combine(_out, "existing.csv"); File.WriteAllText(existing, "keep me");
                double ignored; MtoTool.Build(existing, items, options, out ignored); BomTool.Build(existing, items, new[] { Aveva.Type }, "", false);
                Check(File.ReadAllText(existing) == "keep me", "cancel does not overwrite existing file");
                PtProgress.CancelAt = int.MaxValue;
            });
            Console.WriteLine("Regression: " + _passed + " passed, 0 failed"); return 0;
        }
        catch (Exception ex) { Console.WriteLine("FABC " + ex); return 1; }
    }
}
