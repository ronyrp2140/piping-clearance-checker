using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace ClearanceChecker.Core
{
    public sealed class ClearanceTestPlan
    {
        public string RuleId {get;set;}
        public List<string> A {get;set;}
        public List<string> B {get;set;}
        public double ThresholdMm {get;set;}
        public bool UnknownInsulation {get;set;}
    }
    public static class NativePlan
    {
        public static List<ClearanceTestPlan> Build(IReadOnlyList<Component> items,Preset preset,CancellationToken token=default)
        {
            preset.Validate(); var plans=new List<ClearanceTestPlan>();long pairs=0;
            foreach(var rule in preset.Rules.Where(r=>r.Enabled))
            {
                token.ThrowIfCancellationRequested();
                var seen=new HashSet<string>(StringComparer.Ordinal);
                var a=items.Where(rule.A.Matches).GroupBy(i=>preset.Options.GeometryIncludesInsulation ? 0 : i.InsulationMm??0);
                var b=items.Where(rule.B.Matches).GroupBy(i=>preset.Options.GeometryIncludesInsulation ? 0 : i.InsulationMm??0).ToArray();
                foreach(var x in a) foreach(var y in b)
                {
                    token.ThrowIfCancellationRequested();
                    var left=x.Select(i=>i.Id).OrderBy(s=>s,StringComparer.Ordinal).ToList();var right=y.Select(i=>i.Id).OrderBy(s=>s,StringComparer.Ordinal).ToList();
                    long shared=left.Intersect(right).Count();long potential=(long)left.Count*right.Count-shared*(shared+1)/2;if(potential==0)continue;
                    double threshold=rule.MinMm+x.Key+y.Key-preset.Options.ToleranceMm; if(threshold<=0)continue;
                    string sx=string.Join("\n",left),sy=string.Join("\n",right);string key=string.CompareOrdinal(sx,sy)<0 ? sx+"\0"+sy : sy+"\0"+sx;
                    if(!seen.Add(key))continue;
                    pairs+=potential;if(pairs>preset.Options.MaxPairs)throw new ArgumentException("Native test selections exceed Max pairs. Narrow the scope or raise the limit.");
                    plans.Add(new ClearanceTestPlan{RuleId=rule.Id,A=left,B=right,ThresholdMm=threshold,UnknownInsulation=!preset.Options.GeometryIncludesInsulation&&(x.Any(i=>i.InsulationUnknown)||y.Any(i=>i.InsulationUnknown))});
                    if(plans.Count>1000)throw new ArgumentException("More than 1000 native tests. Narrow the scope.");
                }
            }
            return plans;
        }
    }
}
