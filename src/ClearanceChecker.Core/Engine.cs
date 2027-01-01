using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ClearanceChecker.Core
{
    public sealed class Finding
    {
        public string Rule {get;set;}
        public string AId {get;set;}
        public string BId {get;set;}
        public string AStableId {get;set;}
        public string BStableId {get;set;}
        public string AName {get;set;}
        public string BName {get;set;}
        public string Severity {get;set;}
        public double? MeasuredMm {get;set;}
        public double LowerBoundMm {get;set;}
        public double RequiredMm {get;set;}
        public double NominalMm {get;set;}
        public double? InsulationAMm {get;set;}
        public double? InsulationBMm {get;set;}
        public string Method {get;set;}
        public string Note {get;set;}
    }
    public sealed class RunReport
    {
        public string Model {get;set;}
        public string RunId {get;set;}=Guid.NewGuid().ToString("N");
        public string ScopeKey {get;set;}="Whole model";
        public int MatchingRules {get;set;}
        public List<ItemCoverage> Coverage {get;set;}=new List<ItemCoverage>();
        public string StartedUtc {get;set;}=DateTime.UtcNow.ToString("o");
        public int Items {get;set;}
        public int ExaminedPairs {get;set;}
        public int MissingTriangles {get;set;}
        public int PrefilterExcludedItems {get;set;}
        public int MissingCategories {get;set;}
        public int UnknownPipeInsulation {get;set;}
        public int UnknownEquipmentInsulation {get;set;}
        public int MissingSpec {get;set;}
        public int MissingSize {get;set;}
        public int MissingDiscipline {get;set;}
        public bool Truncated {get;set;}
        public bool Cancelled {get;set;}
        public double ElapsedSeconds {get;set;}
        public Preset Preset {get;set;}
        public List<Finding> Results {get;set;}=new List<Finding>();
        public string Status => Cancelled ? "Cancelled (partial)" : Truncated ? "Pair limit reached (partial)" : "Complete";
    }
    public static class Engine
    {
        public static double Allowance(Component a,Component b,Options options) => options.GeometryIncludesInsulation ? 0 : (a.InsulationMm??0)+(b.InsulationMm??0);
        public static Rule Effective(Component a,Component b,IEnumerable<Rule> rules) => rules.Where(r=>r.Matches(a,b)).OrderByDescending(r=>r.MinMm).ThenBy(r=>r.Id,StringComparer.Ordinal).FirstOrDefault();
        private sealed class Pair { public Component A,B; public Rule Rule; }
        private static IEnumerable<Pair> Candidates(IReadOnlyList<Component> items,Preset preset,CancellationToken token)
        {
            var index=new SpatialIndex(items.Select(i=>i.Bounds).ToArray());
            double radius=(preset.Rules.Where(r=>r.Enabled).Select(r=>r.MinMm).DefaultIfEmpty(0).Max()+(preset.Options.GeometryIncludesInsulation ? 0 : 2*items.Select(i=>i.InsulationMm??0).DefaultIfEmpty(0).Max()))/1000;
            for(int i=0;i<items.Count;i++)
            {
                token.ThrowIfCancellationRequested();
                foreach(int j in index.Query(items[i].Bounds,radius).Where(j=>j>i).OrderBy(j=>j))
                {
                    token.ThrowIfCancellationRequested();var a=items[i];var b=items[j];var rule=Effective(a,b,preset.Rules);if(rule==null)continue;
                    if(a.Bounds.Distance(b.Bounds)*1000+preset.Options.ToleranceMm>=rule.MinMm+Allowance(a,b,preset.Options))continue;
                    yield return new Pair{A=a,B=b,Rule=rule};
                }
            }
        }
        /// <summary>Only these items need COM triangles; rules and boxes are evaluated first.</summary>
        public static HashSet<string> GeometryCandidates(IReadOnlyList<Component> items,Preset preset,CancellationToken token)
        {
            preset.Validate();var ids=new HashSet<string>();foreach(var pair in Candidates(items,preset,token).Take(preset.Options.MaxPairs)){ids.Add(pair.A.Id);ids.Add(pair.B.Id);}return ids;
        }
        public static RunReport Run(IReadOnlyList<Component> items,Preset preset,string model,CancellationToken token,Action<int> progress=null)
        {
            // Clone all settings so caller edits cannot affect a running calculation.
            preset=JsonPreset.Parse(JsonPreset.Serialize(preset));
            if(items.Any(i=>i==null||string.IsNullOrWhiteSpace(i.Id))||items.Select(i=>i.Id).Distinct().Count()!=items.Count) throw new ArgumentException("Unique nonempty component IDs are required.");
            var watch=Stopwatch.StartNew(); var report=new RunReport{Model=model,Items=items.Count,Preset=preset,MissingTriangles=items.Count(i=>i.GeometryRequested&&(i.Mesh==null||i.Mesh.Count==0)),PrefilterExcludedItems=items.Count(i=>!i.GeometryRequested),MissingCategories=items.Count(i=>string.IsNullOrEmpty(i.Category)),UnknownPipeInsulation=items.Count(i=>i.InsulationUnknown)};
            var batch=new List<Pair>();
            report.MissingSpec=items.Count(i=>string.IsNullOrWhiteSpace(i.Spec));report.MissingSize=items.Count(i=>!i.SizeMm.HasValue);report.MissingDiscipline=items.Count(i=>string.IsNullOrWhiteSpace(i.Discipline));report.UnknownPipeInsulation=items.Count(i=>string.Equals(i.Category,"Pipe",StringComparison.OrdinalIgnoreCase)&&i.InsulationUnknown);report.UnknownEquipmentInsulation=items.Count(i=>string.Equals(i.Category,"Equipment",StringComparison.OrdinalIgnoreCase)&&i.InsulationUnknown);
            var stable=items.Where(i=>!string.IsNullOrWhiteSpace(i.StableId)).GroupBy(i=>i.StableId).Where(g=>g.Count()==1).Select(g=>g.Single()).ToDictionary(i=>i.Id,i=>i.StableId);
            report.Coverage=items.Where(i=>stable.ContainsKey(i.Id)).Select(i=>new ItemCoverage{StableId=i.StableId,Category=i.Category,Discipline=i.Discipline,Spec=i.Spec,SizeMm=i.SizeMm,InsulationMm=i.InsulationMm}).ToList();
            report.MatchingRules=preset.Rules.Count(r=>r.Enabled&&Applicable(items,r));
            try
            {
                foreach(var pair in Candidates(items,preset,token))
                {
                    token.ThrowIfCancellationRequested();
                    if(report.ExaminedPairs+batch.Count>=preset.Options.MaxPairs) {report.Truncated=true;break;}
                    batch.Add(pair);if(batch.Count>=preset.Options.BatchSize)Flush(batch,report,stable,token,progress);
                }
                if(batch.Count>0) Flush(batch,report,stable,token,progress);
            }
            catch(OperationCanceledException) {report.Cancelled=true;}
            report.ElapsedSeconds=watch.Elapsed.TotalSeconds; return report;
        }
        private static bool Applicable(IReadOnlyList<Component> items,Rule rule)
        {
            var a=items.FirstOrDefault(rule.A.Matches);var b=items.FirstOrDefault(rule.B.Matches);
            return a!=null&&b!=null&&(a.Id!=b.Id||items.Any(i=>i.Id!=a.Id&&(rule.A.Matches(i)||rule.B.Matches(i))));
        }
        private static void Flush(List<Pair> pairs,RunReport report,Dictionary<string,string> stable,CancellationToken token,Action<int> progress)
        {
            var results=new Finding[pairs.Count];
            Parallel.For(0,pairs.Count,new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=report.Preset.Options.Threads},k=>{
                var p=pairs[k]; double required=p.Rule.MinMm+Allowance(p.A,p.B,report.Preset.Options); bool mesh=p.A.Mesh!=null&&p.B.Mesh!=null&&p.A.Mesh.Count>0&&p.B.Mesh.Count>0;
                double lower=p.A.Bounds.Distance(p.B.Bounds)*1000; double? measured=mesh ? p.A.Mesh.DistanceTo(p.B.Mesh,token)*1000 : (double?)null;
                if((measured??lower)+report.Preset.Options.ToleranceMm>=required) return;
                bool unknown=!report.Preset.Options.GeometryIncludesInsulation&&(p.A.InsulationUnknown||p.B.InsulationUnknown);
                results[k]=new Finding{Rule=p.Rule.Id,AId=p.A.Id,BId=p.B.Id,AName=p.A.Name,BName=p.B.Name,Severity=!mesh||unknown ? "Potential" : measured<=report.Preset.Options.ToleranceMm ? "Contact" : "Violation",MeasuredMm=measured,LowerBoundMm=lower,RequiredMm=required,NominalMm=p.Rule.MinMm,InsulationAMm=p.A.InsulationMm,InsulationBMm=p.B.InsulationMm,Method=mesh ? "COM triangles" : "Box lower bound",Note=(unknown ? "Pipe/equipment insulation missing; required is a known minimum. " : "")+(mesh ? "Tessellated distance; containment checked for native closed solids. " : "No exact distance; inspect geometry. ")+p.A.GeometryNote+" "+p.B.GeometryNote};
            });
            foreach(var result in results.Where(r=>r!=null)){result.AStableId=stable.TryGetValue(result.AId,out string a) ? a : null;result.BStableId=stable.TryGetValue(result.BId,out string b) ? b : null;if((a??"").StartsWith("session/",StringComparison.Ordinal)||(b??"").StartsWith("session/",StringComparison.Ordinal))result.Note+=" Pair identity is limited to this unchanged open-model session; configure a unique source identity for revision matching.";report.Results.Add(result);}report.ExaminedPairs+=pairs.Count; pairs.Clear(); progress?.Invoke(report.ExaminedPairs);
        }
    }
}
