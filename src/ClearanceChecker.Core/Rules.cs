using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Reflection;
using System.Threading;

[assembly: AssemblyVersion(ClearanceChecker.Core.Product.Version)]
[assembly: AssemblyFileVersion(ClearanceChecker.Core.Product.Version)]
[assembly: AssemblyProduct("RKSH Piping Tools - Clearance Checker")]
namespace ClearanceChecker.Core
{
    public sealed class Filter
    {
        public string Discipline {get;set;}="*";
        public string Category {get;set;}="*";
        public string Spec {get;set;}="*";
        public double? MinSizeMm {get;set;}
        public double? MaxSizeMm {get;set;}
        public bool Matches(Component item) => Text(Discipline,item.Discipline)&&Text(Category,item.Category)&&Text(Spec,item.Spec)&&(!MinSizeMm.HasValue||(item.SizeMm.HasValue&&item.SizeMm>=MinSizeMm))&&(!MaxSizeMm.HasValue||(item.SizeMm.HasValue&&item.SizeMm<=MaxSizeMm));
        public static bool Text(string pattern,string value) => pattern=="*"||(!string.IsNullOrWhiteSpace(value)&&string.Equals(pattern,value,StringComparison.OrdinalIgnoreCase));
        public void Validate()
        {
            if(string.IsNullOrWhiteSpace(Discipline)||string.IsNullOrWhiteSpace(Category)||string.IsNullOrWhiteSpace(Spec)) throw new ArgumentException("Use * for an unconstrained rule field.");
            if(MinSizeMm.HasValue) Check.Nonnegative(MinSizeMm.Value); if(MaxSizeMm.HasValue) Check.Nonnegative(MaxSizeMm.Value);
            if(MinSizeMm>MaxSizeMm) throw new ArgumentException("Size range is inverted.");
        }
    }
    public sealed class Rule
    {
        public string Id {get;set;}=Guid.NewGuid().ToString("N").Substring(0,8);
        public bool Enabled {get;set;}=true;
        public Filter A {get;set;}=new Filter{Category="Pipe"};
        public Filter B {get;set;}=new Filter{Category="Steel"};
        public double MinMm {get;set;}=100;
        public bool Matches(Component a,Component b) => Enabled&&((A.Matches(a)&&B.Matches(b))||(A.Matches(b)&&B.Matches(a)));
        public void Validate() { if(string.IsNullOrWhiteSpace(Id)||A==null||B==null) throw new ArgumentException("Rule ID and both filters are required."); A.Validate(); B.Validate(); Check.Nonnegative(MinMm); }
    }
    public sealed class Options
    {
        public double ToleranceMm {get;set;}=1;
        public int MaxPairs {get;set;}=100000;
        public int Threads {get;set;}=Math.Min(4,Environment.ProcessorCount);
        public int BatchSize {get;set;}=64;
        public int MaxTrianglesPerItem {get;set;}=200000;
        public int MaxTotalTriangles {get;set;}=2000000;
        public bool GeometryIncludesInsulation {get;set;}
        public void Validate() { Check.Nonnegative(ToleranceMm); if(ToleranceMm>10000||MaxPairs<1||MaxPairs>10000000||Threads<1||Threads>64||BatchSize<1||BatchSize>10000||MaxTrianglesPerItem<1||MaxTrianglesPerItem>5000000||MaxTotalTriangles<1||MaxTotalTriangles>20000000) throw new ArgumentException("Invalid tolerance / pair / thread / batch / triangle limit. Use the supported ranges shown in Run options."); }
    }
    public sealed class Mapping
    {
        public bool Inherit {get;set;}=true;
        public string NumericLengthUnit {get;set;}="mm";
        public Dictionary<string,string> LengthUnits {get;set;}=new Dictionary<string,string>();
        public Dictionary<string,string[]> Properties {get;set;}=new Dictionary<string,string[]> {
            {"discipline",new[]{"Item|Discipline","Element|Discipline","AVEVA|DISCIPLINE"}},
            {"category",new[]{"Element|Category","Item|Category","AVEVA|TYPE"}},
            {"spec",new[]{"AVEVA|PSPE","AVEVA|SPREF","Element|Specification","Item|Spec"}},
            {"size",new[]{"AVEVA|ABOR","AVEVA|BORE","Element|Nominal Diameter","Item|Nominal Size"}},
            {"insulation",new[]{"AVEVA|ITHK","Element|Insulation Thickness","Item|Insulation Thickness"}},
            {"identity",new[]{"Element ID|Value","Element|Unique Id","Element|Id","Item|GUID","AVEVA|NAME"}}};
        public Dictionary<string,string[]> Categories {get;set;}=new Dictionary<string,string[]> {
            {"Pipe",new[]{"Pipe","Pipes","Pipe Fittings","PIPE","TUBE","ELBO","TEE","VALV","REDU"}},
            {"Steel",new[]{"Structural Framing","Structural Columns","Steel","BEAM","COLUMN"}},
            {"Equipment",new[]{"Mechanical Equipment","Equipment","EQUI"}},
            {"Walkway",new[]{"Floors","Stairs","Walkway","WALK"}}};
        public string Category(string raw) => Categories.FirstOrDefault(p=>p.Value.Any(v=>string.Equals(v,raw,StringComparison.OrdinalIgnoreCase))).Key ?? raw;
        public void Validate()
        {
            Length.Parse("0",NumericLengthUnit);
            if(LengthUnits==null)throw new ArgumentException("LengthUnits must be an object.");foreach(var unit in LengthUnits.Values)Length.Parse("0",unit);
            if(Properties==null||Categories==null||new[]{"discipline","category","spec","size","insulation"}.Any(k=>!Properties.ContainsKey(k)||Properties[k]==null||Properties[k].Any(v=>string.IsNullOrWhiteSpace(v)||!v.Contains("|")))||Categories.Any(p=>p.Value==null)) throw new ArgumentException("Invalid property mapping.");
            if(Properties.Any(p=>p.Value==null||p.Value.Any(v=>string.IsNullOrWhiteSpace(v)||!v.Contains("|"))))throw new ArgumentException("Property keys must use Category|Property; empty candidate lists are allowed for unmapped fields.");
            if(Categories.Any(p=>string.IsNullOrWhiteSpace(p.Key)||p.Value.Any(string.IsNullOrWhiteSpace))||Categories.SelectMany(p=>p.Value.Select(v=>new{Alias=v,Category=p.Key})).GroupBy(p=>p.Alias,StringComparer.OrdinalIgnoreCase).Any(g=>g.Select(v=>v.Category).Distinct(StringComparer.OrdinalIgnoreCase).Count()>1))throw new ArgumentException("A category alias belongs to more than one category. Keep each alias under one category.");
        }
    }
    public sealed class Preset
    {
        public int Schema {get;set;}=1;
        public string Name {get;set;}="Piping clearances";
        public List<Rule> Rules {get;set;}=new List<Rule>{new Rule{Id="pipe-steel"},new Rule{Id="pipe-equipment",B=new Filter{Category="Equipment"},MinMm=150},new Rule{Id="pipe-pipe",B=new Filter{Category="Pipe"},MinMm=50},new Rule{Id="pipe-walkway",B=new Filter{Category="Walkway"},MinMm=200}};
        public Options Options {get;set;}=new Options();
        public Mapping Mapping {get;set;}=new Mapping();
        public void Validate()
        {
            if(Schema!=1||Rules==null||Options==null||Mapping==null||Rules.Count>1000) throw new ArgumentException("Unsupported or incomplete preset.");
            Options.Validate(); Mapping.Validate(); foreach(var r in Rules) {if(r==null) throw new ArgumentException("Null rule."); r.Validate();}
            if(Rules.Select(r=>r.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Rules.Count) throw new ArgumentException("Duplicate rule IDs.");
        }
    }
    public static class JsonPreset
    {
        private static JavaScriptSerializer Serializer => new JavaScriptSerializer{MaxJsonLength=8*1024*1024,RecursionLimit=64};
        public static string Serialize(Preset p) {p.Validate();return Serializer.Serialize(p);}
        public static Preset Parse(string json) {var fields=Serializer.Deserialize<Dictionary<string,object>>(json);if(fields==null||new[]{"Schema","Rules","Options","Mapping"}.Any(k=>!fields.ContainsKey(k)))throw new ArgumentException("This preset is incomplete. Import a Clearance Checker preset containing Schema, Rules, Options and Mapping.");var p=Serializer.Deserialize<Preset>(json); if(p==null) throw new ArgumentException("Empty preset.");p.Validate();return p;}
        public static void Save(string path,Preset p,CancellationToken token=default) { token.ThrowIfCancellationRequested();Atomic.Write(path,Encoding.UTF8.GetBytes(Serialize(p)),token); }
        public static Preset Load(string path) {if(new FileInfo(path).Length>8*1024*1024)throw new ArgumentException("Preset exceeds 8 MB. Choose a valid preset file.");return Parse(File.ReadAllText(path));}
    }
    public static class Atomic
    {
        public static void Write(string path,byte[] bytes,CancellationToken token=default)
        {
            token.ThrowIfCancellationRequested();path=Path.GetFullPath(path); Directory.CreateDirectory(Path.GetDirectoryName(path)); string tmp=path+".writing-"+Guid.NewGuid().ToString("N"); File.WriteAllBytes(tmp,bytes);token.ThrowIfCancellationRequested();Publish(tmp,path);
        }
        public static void Publish(string tmp,string path) { if(File.Exists(path)) File.Replace(tmp,path,path+".backup-"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff")+"-"+Guid.NewGuid().ToString("N")); else File.Move(tmp,path); }
    }
    public static class Length
    {
        public static double? Parse(string raw,string defaultUnit)
        {
            double factor;
            switch((defaultUnit??"").ToLowerInvariant()) {case "mm":factor=1;break;case "cm":factor=10;break;case "m":factor=1000;break;case "in":factor=25.4;break;case "ft":factor=304.8;break;default:throw new ArgumentException("Unit must be mm, cm, m, in or ft.");}
            if(string.IsNullOrWhiteSpace(raw)) return null;
            var fraction=Regex.Match(raw.Trim(),"^(?:(\\d+)\\s+)?(\\d+)/(\\d+)\\s*(in|ft|mm|cm|m|\"|')?$",RegexOptions.IgnoreCase);
            if(fraction.Success)
            {
                double whole=0,numerator,denominator;if(fraction.Groups[1].Success&&!double.TryParse(fraction.Groups[1].Value,NumberStyles.None,CultureInfo.InvariantCulture,out whole))return null;
                if(!double.TryParse(fraction.Groups[2].Value,NumberStyles.None,CultureInfo.InvariantCulture,out numerator)||!double.TryParse(fraction.Groups[3].Value,NumberStyles.None,CultureInfo.InvariantCulture,out denominator)||denominator==0)return null;
                return Parse((whole+numerator/denominator).ToString("R",CultureInfo.InvariantCulture)+fraction.Groups[4].Value,defaultUnit);
            }
            var match=Regex.Match(raw.Trim(),"^(?:DN\\s*)?([0-9]+(?:\\.[0-9]+)?|\\.[0-9]+)\\s*(mm|cm|m|in|ft|\"|')?$",RegexOptions.IgnoreCase);
            if(!match.Success) return null;
            double n; if(!double.TryParse(match.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out n)||double.IsInfinity(n)) return null;
            string unit=match.Groups[2].Value;
            if(raw.TrimStart().StartsWith("DN",StringComparison.OrdinalIgnoreCase)&&unit=="") return n;
            if(unit!="") return Parse(match.Groups[1].Value,unit=="\"" ? "in" : unit=="'" ? "ft" : unit);
            double result=n*factor;return double.IsInfinity(result)||double.IsNaN(result) ? (double?)null : result;
        }
    }
    public sealed class Component
    {
        public string Id {get;set;}
        public string StableId {get;set;}
        public string SourceStableId {get;set;}
        public bool SessionIdentity {get;set;}
        public string Name {get;set;}
        public string Discipline {get;set;}
        public string Category {get;set;}
        public string Spec {get;set;}
        public double? SizeMm {get;set;}
        public double? InsulationMm {get;set;}
        public Box Bounds {get;set;}
        public Mesh Mesh {get;set;}
        public string GeometryNote {get;set;}
        public bool GeometryRequested {get;set;}=true;
        public bool InsulationUnknown => (string.Equals(Category,"Pipe",StringComparison.OrdinalIgnoreCase)||string.Equals(Category,"Equipment",StringComparison.OrdinalIgnoreCase))&&!InsulationMm.HasValue;
    }
}
