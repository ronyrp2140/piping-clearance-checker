using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace ClearanceChecker.Core
{
    public static class Product { public const string Version="1.1.0.0"; }
    public sealed class ItemCoverage
    {
        public string StableId {get;set;}
        public string Discipline {get;set;}
        public string Category {get;set;}
        public string Spec {get;set;}
        public double? SizeMm {get;set;}
        public double? InsulationMm {get;set;}
        public Component Component()=>new Component{StableId=StableId,Category=Category,Discipline=Discipline,Spec=Spec,SizeMm=SizeMm,InsulationMm=InsulationMm};
    }
    public sealed class ReviewRow
    {
        public string Key {get;set;}
        public Finding Finding {get;set;}
        public bool Current {get;set;}=true;
        public string Change {get;set;}="New";
        public string ReviewStatus {get;set;}="Open";
        public string Comment {get;set;}="";
        public string LastSeenUtc {get;set;}
        public double? PreviousMm {get;set;}
        public double? PreviousRequiredMm {get;set;}
        public double? RequiredDeltaMm => PreviousRequiredMm.HasValue ? Finding.RequiredMm-PreviousRequiredMm : null;
        public double? DeltaMm => Finding.MeasuredMm.HasValue&&PreviousMm.HasValue ? Finding.MeasuredMm-PreviousMm : null;
        public double? ShortfallMm => Finding.MeasuredMm.HasValue ? Finding.RequiredMm-Finding.MeasuredMm : null;
    }
    public sealed class ReviewBook
    {
        public int Schema {get;set;}=1;
        public RunReport Report {get;set;}
        public string BaselineUtc {get;set;}
        public string ComparisonNote {get;set;}
        public List<ReviewRow> Rows {get;set;}=new List<ReviewRow>();
        public void Validate()
        {
            if(Schema!=1||Report==null||Report.Preset==null||Report.Results==null||Rows==null||Rows.Count>1000000)throw new ArgumentException("This is not a supported Clearance Checker review. Choose a saved review JSON file.");
            Report.Preset.Validate();
            if(Rows.Any(r=>r==null||r.Finding==null||string.IsNullOrEmpty(r.Key)||!Review.Statuses.Contains(r.ReviewStatus)||(r.Comment??"").Length>4000)||Rows.Select(r=>r.Key).Distinct().Count()!=Rows.Count)throw new ArgumentException("Review rows are incomplete, duplicated, or contain invalid review status/comments.");
            if(Report.Items<0||Report.ExaminedPairs<0||Rows.Count(r=>r.Current)!=Report.Results.Count||Rows.Any(r=>Review.PairKey(r.Finding)!=null&&r.Key!=Review.PairKey(r.Finding)))throw new ArgumentException("Review identity or row counts are inconsistent. Choose an unedited saved review file.");
            foreach(var row in Rows) {Check.Nonnegative(row.Finding.RequiredMm);Check.Nonnegative(row.Finding.LowerBoundMm);if(row.Finding.MeasuredMm.HasValue)Check.Nonnegative(row.Finding.MeasuredMm.Value);}
        }
    }
    public static class Review
    {
        public static readonly string[] Statuses={"Open","Investigating","To fix","Accepted","Closed","Needs recheck"};
        public static string Hash(string value) {using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","");}
        public static string Criteria(Preset p) => Hash(new JavaScriptSerializer().Serialize(new {p.Rules,p.Mapping,p.Options.ToleranceMm,p.Options.GeometryIncludesInsulation}));
        /// <summary>Native index paths are trusted only while the caller proves the same scene is unchanged.</summary>
        public static void UseSessionIdentities(IReadOnlyList<Component> items,string scene)
        {
            if(string.IsNullOrWhiteSpace(scene))throw new ArgumentException("An unchanged-scene identity is required.");
            var counts=items.Where(i=>!i.SessionIdentity&&!string.IsNullOrEmpty(i.StableId)).GroupBy(i=>i.StableId).ToDictionary(g=>g.Key,g=>g.Count());
            foreach(var item in items)
            {
                if(item.SessionIdentity||string.IsNullOrEmpty(item.StableId)||counts[item.StableId]!=1)
                {
                    if(!item.SessionIdentity)item.SourceStableId=item.StableId;
                    item.StableId="session/"+scene+"/"+item.Id;item.SessionIdentity=true;
                }
            }
        }
        public static string PairKey(Finding f)
        {
            if(string.IsNullOrWhiteSpace(f.AStableId)||string.IsNullOrWhiteSpace(f.BStableId))return null;
            var ids=new[]{f.AStableId,f.BStableId}.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            return Hash(new JavaScriptSerializer().Serialize(new{f.Rule,A=ids[0],B=ids[1]}));
        }
        public static ReviewBook Compare(RunReport current,ReviewBook previous,CancellationToken token)
        {
            if(current==null||current.Preset==null)throw new ArgumentException("Run a clearance check first.");
            previous?.Validate();bool comparable=previous!=null&&!current.Cancelled&&!current.Truncated&&!previous.Report.Cancelled&&!previous.Report.Truncated&&Criteria(current.Preset)==Criteria(previous.Report.Preset)&&current.ScopeKey==previous.Report.ScopeKey;
            var book=new ReviewBook{Report=current,BaselineUtc=previous?.Report.StartedUtc,ComparisonNote=previous==null ? "No baseline selected." : comparable ? "Same criteria and scope. Missing findings are resolved only when both stable item identities are available." : "Scope, criteria, or completeness differs. Absent findings are Not checked; no resolution is inferred."};
            var old=previous?.Rows.ToDictionary(r=>r.Key)??new Dictionary<string,ReviewRow>();var used=new HashSet<string>();int ordinal=0;
            var coverage=(current.Coverage??new List<ItemCoverage>()).Where(i=>i!=null&&!string.IsNullOrEmpty(i.StableId)).GroupBy(i=>i.StableId).Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.Single().Component());
            foreach(var f in current.Results)
            {
                token.ThrowIfCancellationRequested();string stable=PairKey(f);string key=stable??Hash(current.RunId+"/"+ordinal);ordinal++;
                if(!used.Add(key))throw new ArgumentException("Duplicate stable pair identities. Repair the model identity mapping before comparing revisions.");
                var row=new ReviewRow{Key=key,Finding=f,LastSeenUtc=current.StartedUtc,Change=stable==null ? "Identity unavailable" : "New"};
                if(old.TryGetValue(key,out var prior))
                {
                    row.Comment=prior.Comment;row.ReviewStatus=prior.ReviewStatus;row.PreviousMm=prior.Finding.MeasuredMm;row.PreviousRequiredMm=prior.Finding.RequiredMm;
                    bool changed=f.MeasuredMm!=prior.Finding.MeasuredMm||f.RequiredMm!=prior.Finding.RequiredMm||f.Severity!=prior.Finding.Severity||f.Method!=prior.Finding.Method||f.InsulationAMm!=prior.Finding.InsulationAMm||f.InsulationBMm!=prior.Finding.InsulationBMm;
                    row.Change=!comparable ? "Criteria/scope changed" : !prior.Current ? "Reopened" : changed ? "Changed" : "Unchanged";
                    if((changed||!comparable||!prior.Current)&&(row.ReviewStatus=="Accepted"||row.ReviewStatus=="Closed"))row.ReviewStatus="Needs recheck";
                }
                book.Rows.Add(row);
            }
            if(previous!=null)foreach(var prior in previous.Rows.Where(r=>!used.Contains(r.Key)))
            {
                token.ThrowIfCancellationRequested();bool resolved=comparable&&PairKey(prior.Finding)!=null&&coverage.TryGetValue(prior.Finding.AStableId,out var a)&&coverage.TryGetValue(prior.Finding.BStableId,out var b)&&!string.IsNullOrWhiteSpace(a.Category)&&!string.IsNullOrWhiteSpace(b.Category)&&current.Preset.Rules.Any(r=>r.Id==prior.Finding.Rule&&r.Matches(a,b))&&(current.Preset.Options.GeometryIncludesInsulation||!a.InsulationUnknown&&!b.InsulationUnknown&&(!prior.Finding.InsulationAMm.HasValue||a.InsulationMm.HasValue)&&(!prior.Finding.InsulationBMm.HasValue||b.InsulationMm.HasValue));
                book.Rows.Add(new ReviewRow{Key=prior.Key,Finding=prior.Finding,Current=false,LastSeenUtc=prior.LastSeenUtc,PreviousMm=prior.Finding.MeasuredMm,PreviousRequiredMm=prior.Finding.RequiredMm,Comment=prior.Comment,ReviewStatus=prior.ReviewStatus,Change=resolved ? "Resolved" : "Not checked"});
            }
            book.Validate();return book;
        }
        public static string Summary(RunReport report)
        {
            string prefix=report.Status+": "+report.Results.Count+" findings, "+report.ExaminedPairs+" candidate pairs, "+report.Items+" items.";
            if(report.Items==0)return prefix+" The scope contains no geometry. Choose another scope or open a model.";
            if(report.MatchingRules==0)return prefix+" No enabled rule matched the mapped items. Scan properties and check category aliases, spec and size filters.";
            return prefix+" Unavailable triangles: "+report.MissingTriangles+"; missing category/spec/size/discipline: "+report.MissingCategories+"/"+report.MissingSpec+"/"+report.MissingSize+"/"+report.MissingDiscipline+"; unknown pipe/equipment insulation: "+report.UnknownPipeInsulation+"/"+report.UnknownEquipmentInsulation+". "+(report.Results.Count==0 ? "No findings within the checked coverage; missing data is not a clearance certificate." : "Select a row to inspect and review it.");
        }
    }
    public sealed class ResultQuery
    {
        public string Search {get;set;}="";
        public string Severity {get;set;}="All";
        public string Status {get;set;}="All";
        public string Revision {get;set;}="Current";
        public string GroupBy {get;set;}="None";
        public string Group {get;set;}="All";
        public string Sort {get;set;}="Severity";
        public bool Descending {get;set;}
        public void Validate()
        {
            if((Search??"").Length>4000||!new[]{"All","Contact","Violation","Potential"}.Contains(Severity)||!new[]{"All"}.Concat(Review.Statuses).Contains(Status)||!new[]{"Current","All","New","Changed","Unchanged","Reopened","Resolved","Not checked","Identity unavailable","Criteria/scope changed"}.Contains(Revision)||!new[]{"None","Rule","Severity","Review status","Revision"}.Contains(GroupBy)||!new[]{"Severity","Rule","Item A","Measured mm","Required mm","Shortfall mm","Review status","Revision","Change mm"}.Contains(Sort))throw new ArgumentException("Saved filters are invalid. Clear filters or load valid settings.");
        }
        public static string GroupValue(ReviewRow r,string by) => by=="Rule" ? r.Finding.Rule : by=="Severity" ? r.Finding.Severity : by=="Review status" ? r.ReviewStatus : by=="Revision" ? r.Change : "All";
        public List<ReviewRow> Apply(IEnumerable<ReviewRow> rows,CancellationToken token,bool grouped=true)
        {
            Validate();
            var list=new List<ReviewRow>();foreach(var r in rows)
            {
                token.ThrowIfCancellationRequested();if(Severity!="All"&&r.Finding.Severity!=Severity||Status!="All"&&r.ReviewStatus!=Status||Revision=="Current"&&!r.Current||Revision!="Current"&&Revision!="All"&&r.Change!=Revision)continue;
                if(grouped&&Group!="All"&&GroupValue(r,GroupBy)!=Group)continue;
                string search=Search?.Trim();if(!string.IsNullOrEmpty(search)&&!(string.Join(" ",r.Finding.AName,r.Finding.BName,r.Finding.Rule,r.Comment,r.Finding.Note)??"").ToUpperInvariant().Contains(search.ToUpperInvariant()))continue;list.Add(r);
            }
            Func<ReviewRow,double?> numeric=Sort=="Measured mm" ? r=>r.Finding.MeasuredMm : Sort=="Required mm" ? r=>(double?)r.Finding.RequiredMm : Sort=="Shortfall mm" ? r=>r.ShortfallMm : Sort=="Change mm" ? r=>r.DeltaMm : (Func<ReviewRow,double?>)null;
            IEnumerable<ReviewRow> ordered;
            if(numeric!=null)ordered=Descending ? list.OrderBy(r=>!numeric(r).HasValue).ThenByDescending(numeric) : list.OrderBy(r=>!numeric(r).HasValue).ThenBy(numeric);
            else
            {
                Func<ReviewRow,string> text=r=>Sort=="Rule" ? r.Finding.Rule : Sort=="Item A" ? r.Finding.AName : Sort=="Review status" ? r.ReviewStatus : Sort=="Revision" ? r.Change : r.Finding.Severity=="Contact" ? "0" : r.Finding.Severity=="Violation" ? "1" : "2";
                ordered=Descending ? list.OrderByDescending(text,StringComparer.OrdinalIgnoreCase) : list.OrderBy(text,StringComparer.OrdinalIgnoreCase);
            }
            return ordered.ToList();
        }
    }
    public sealed class ReviewEdit
    {
        public string Key,Status,Comment;
        public static ReviewEdit Apply(ReviewRow row,string status,string comment)
        {
            if(!Review.Statuses.Contains(status)||(comment??"").Length>4000)throw new ArgumentException("Choose a review status and use a comment of at most 4000 characters.");
            var undo=new ReviewEdit{Key=row.Key,Status=row.ReviewStatus,Comment=row.Comment};row.ReviewStatus=status;row.Comment=comment??"";return undo;
        }
        public void Undo(ReviewBook book){var row=book.Rows.Single(r=>r.Key==Key);row.ReviewStatus=Status;row.Comment=Comment;}
    }
    public static class ReviewFile
    {
        private static JavaScriptSerializer Serializer => new JavaScriptSerializer{MaxJsonLength=128*1024*1024,RecursionLimit=64};
        public static void Save(string path,ReviewBook book,CancellationToken token)
        {book.Validate();token.ThrowIfCancellationRequested();string json=Serializer.Serialize(book);token.ThrowIfCancellationRequested();Atomic.Write(path,Encoding.UTF8.GetBytes(json),token);}
        public static ReviewBook Load(string path)
        {if(new FileInfo(path).Length>128*1024*1024)throw new ArgumentException("Review file is too large. Choose a smaller review file.");var book=Serializer.Deserialize<ReviewBook>(File.ReadAllText(path));if(book==null)throw new ArgumentException("Empty review file.");book.Validate();return book;}
    }
    public sealed class Preferences
    {
        public Preset Preset {get;set;}=new Preset();
        public string Scope {get;set;}="Whole model";
        public string SelectionSet {get;set;}
        public ResultQuery Query {get;set;}=new ResultQuery();
        public bool FilteredExport {get;set;}=true;
        public void Validate(){if(Preset==null||Query==null||!new[]{"Whole model","Current selection","Saved selection set"}.Contains(Scope))throw new ArgumentException("Settings are incomplete. Load a valid preset or reset settings.");Preset.Validate();Query.Validate();}
        public void Save(string path){Validate();Atomic.Write(path,Encoding.UTF8.GetBytes(new JavaScriptSerializer{MaxJsonLength=8*1024*1024}.Serialize(this)));}
        public static Preferences Load(string path){var p=new JavaScriptSerializer{MaxJsonLength=8*1024*1024}.Deserialize<Preferences>(File.ReadAllText(path));if(p==null)throw new ArgumentException("Empty settings.");p.Validate();return p;}
    }
    public static class FriendlyError
    {
        public static string Message(Exception error)
        {
            if(error is OperationCanceledException)return "Cancelled. The previous saved file was kept.";
            if(error is UnauthorizedAccessException)return "This folder is not writable. Choose a folder you can write to and try again.";
            if(error is PathTooLongException)return "Choose a shorter filename or folder path, then save again. Any previous saved file was kept.";
            if(error is IOException)return "Could not read or save the file. Close it in Excel or another program, check the folder and free disk space, then try again. Any previous saved file was kept.";
            if(error is FormatException||error is OverflowException)return "A number could not be read. Enter a finite positive distance in mm, or leave an optional size limit blank.";
            return error.Message+"\nReview the indicated settings and try again.";
        }
    }
}
