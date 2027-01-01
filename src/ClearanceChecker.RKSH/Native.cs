using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Autodesk.Navisworks.Api;
using Autodesk.Navisworks.Api.Clash;
using Autodesk.Navisworks.Api.ComApi;
using ClearanceChecker.Core;
using PipingTools.Framework;
using COM=Autodesk.Navisworks.Api.Interop.ComApi;
using NwApp=Autodesk.Navisworks.Api.Application;
using Component=ClearanceChecker.Core.Component;
using Rule=ClearanceChecker.Core.Rule;

namespace ClearanceChecker.RKSH
{
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class PrimitiveSink : COM.InwSimplePrimitivesCB
    {
        public readonly List<Tri> Triangles=new List<Tri>();
        public Array Transform;
        public double Scale;
        public int Limit;
        public bool OtherPrimitives;
        public CancellationToken Token;
        private V Vertex(COM.InwSimpleVertex v) {var p=(Array)v.coord; int k=p.GetLowerBound(0);return V.Transform(new V(Convert.ToDouble(p.GetValue(k)),Convert.ToDouble(p.GetValue(k+1)),Convert.ToDouble(p.GetValue(k+2))),Transform,Scale);}
        public void Triangle(COM.InwSimpleVertex a,COM.InwSimpleVertex b,COM.InwSimpleVertex c) {Token.ThrowIfCancellationRequested(); if(Triangles.Count>=Limit) throw new InvalidOperationException("Triangle limit reached; partial meshes are never measured.");Triangles.Add(new Tri(Vertex(a),Vertex(b),Vertex(c)));}
        public void Line(COM.InwSimpleVertex a,COM.InwSimpleVertex b) {OtherPrimitives=true;}
        public void Point(COM.InwSimpleVertex a) {OtherPrimitives=true;}
        public void SnapPoint(COM.InwSimpleVertex a) { }
    }
    public sealed class NativeSnapshot : IDisposable
    {
        public readonly Document Document;
        public readonly string FileName;
        public readonly Units Units;
        public readonly List<Component> Items=new List<Component>();
        public readonly Dictionary<string,ModelItem> Native=new Dictionary<string,ModelItem>();
        private readonly ModelItem[] roots;
#if !NAVIS_MODEL_TRANSFORM_EVENTS
        private readonly Transform3D[] transforms;
        private bool SceneChanged() { return Document.IsDisposed || Document.IsClear || !roots.SequenceEqual(Document.Models.Select(m=>m.RootItem)) || !Document.Models.Select((m,i)=>m.Transform.Equals(transforms[i])).All(same=>same); }
        private void TransactionCompleted(object sender,EventArgs args) { if(SceneChanged()) Changed(sender,args); }
#endif
        private bool invalid;
        public bool IsStale => invalid;
        public event Action Invalidated;
        public NativeSnapshot(Document doc)
        {
            Document=doc;FileName=doc.FileName;Units=doc.Units;roots=doc.Models.Select(m=>m.RootItem).ToArray();
            doc.Models.CollectionChanged+=Changed;
#if NAVIS_MODEL_TRANSFORM_EVENTS
            doc.Models.ModelTransformChanged+=Changed;
#else
            transforms=doc.Models.Select(m=>new Transform3D(m.Transform)).ToArray();
            doc.TransactionEnded+=TransactionCompleted;
            doc.Models.ModelItemPropertiesChanged+=Changed;
#endif
#if NAVIS_FILE_UPDATE_EVENTS
            doc.FilesUpdated+=Changed;
#endif
            doc.UnitsChanged+=Changed;doc.FileNameChanged+=Changed;NwApp.ActiveDocumentChanged+=Changed;
        }
        private void Changed(object sender,EventArgs args){if(!invalid){invalid=true;Invalidated?.Invoke();}}
        public void Dispose(){NwApp.ActiveDocumentChanged-=Changed;if(!Document.IsDisposed){Document.Models.CollectionChanged-=Changed;
#if NAVIS_MODEL_TRANSFORM_EVENTS
            Document.Models.ModelTransformChanged-=Changed;
#else
            Document.TransactionEnded-=TransactionCompleted;Document.Models.ModelItemPropertiesChanged-=Changed;
#endif
#if NAVIS_FILE_UPDATE_EVENTS
            Document.FilesUpdated-=Changed;
#endif
            Document.UnitsChanged-=Changed;Document.FileNameChanged-=Changed;}
#if !NAVIS_MODEL_TRANSFORM_EVENTS
            foreach(var transform in transforms)transform.Dispose();
#endif
        }
        public void EnsureCurrent()
        {
#if !NAVIS_MODEL_TRANSFORM_EVENTS
            if(!invalid && SceneChanged()) Changed(this,EventArgs.Empty);
#endif
            if(invalid||Document.IsDisposed||!ReferenceEquals(Document,NwApp.ActiveDocument)||Document.IsClear||Document.FileName!=FileName||Document.Units!=Units||!roots.SequenceEqual(Document.Models.Select(m=>m.RootItem))) throw new InvalidOperationException("The model changed. Run the check again.");
        }
        public void EnsureVisualCurrent()
        {
            if(Document.IsDisposed||!ReferenceEquals(Document,NwApp.ActiveDocument)||Document.IsClear||!roots.SequenceEqual(Document.Models.Select(m=>m.RootItem)))throw new InvalidOperationException("Original scene is no longer available for restoring overrides.");
        }
        public ModelItem[] Pair(Finding result) {EnsureCurrent();return new[]{Native[result.AId],Native[result.BId]};}
    }
    public static class NativeReader
    {
        private static string Read(ModelItem item,Mapping mapping,string field)
        { return mapping.Properties[field].Select(key=>NwProps.Value(item,key,mapping.Inherit)).FirstOrDefault(v=>!string.IsNullOrWhiteSpace(v)); }
        private static double? ReadLength(ModelItem item,Mapping mapping,string field,double scale)
        {
            foreach(string key in mapping.Properties[field])
            {
                NwProps.Split(key,out string cat,out string prop);
                for(var p=item;p!=null;p=mapping.Inherit ? p.Parent : null)
                {
                    var value=p.PropertyCategories.FindPropertyByDisplayName(cat,prop)?.Value;
                    if(value==null||value.IsNone) continue;
                    if(value.IsDoubleLength) {double n=value.ToDoubleLength()*scale*1000; return n>=0&&!double.IsInfinity(n)&&!double.IsNaN(n) ? n : (double?)null;}
                    string raw=NwProps.Display(value); if(!string.IsNullOrWhiteSpace(raw)) return Length.Parse(raw,mapping.LengthUnits.TryGetValue(field,out string unit) ? unit : mapping.NumericLengthUnit);
                }
            }
            return null;
        }
        private static string StableIdentity(ModelItem item,Preset preset)
        {
            string identity;
            identity=item.InstanceGuid==Guid.Empty ? null : item.InstanceGuid.ToString("D");
            if(identity==null&&preset.Mapping.Properties.TryGetValue("identity",out var identityKeys))
            {
                string value=identityKeys.Select(key=>NwProps.Value(item,key,preset.Mapping.Inherit)).FirstOrDefault(v=>!string.IsNullOrWhiteSpace(v));
                if(value!=null)identity="mapped/"+Review.Hash(NwProps.ModelFile(item)+"|"+value);
            }
            return identity;
        }
        public static Component Add(NativeSnapshot snapshot,ModelItem item,Preset preset,CancellationToken token,bool extractGeometry=true)
        {
            snapshot.EnsureCurrent(); token.ThrowIfCancellationRequested();
            double scale=UnitConversion.ScaleFactor(snapshot.Document.Units,Units.Meters); var box=item.BoundingBox(); if(box.IsEmpty) return null;
            V min=new V(box.Min.X*scale,box.Min.Y*scale,box.Min.Z*scale),max=new V(box.Max.X*scale,box.Max.Y*scale,box.Max.Z*scale);
            string id=string.Join("/",snapshot.Document.Models.CreateIndexPath(item)); if(snapshot.Native.ContainsKey(id)) return null;
            var c=new Component{Id=id,Name=NwProps.PathOf(item),Category=preset.Mapping.Category(Read(item,preset.Mapping,"category")),Discipline=Read(item,preset.Mapping,"discipline"),Spec=Read(item,preset.Mapping,"spec"),SizeMm=ReadLength(item,preset.Mapping,"size",scale),InsulationMm=ReadLength(item,preset.Mapping,"insulation",scale),Bounds=new Box(min,max)};
            c.StableId=StableIdentity(item,preset);
            c.GeometryRequested=extractGeometry;snapshot.Items.Add(c);snapshot.Native.Add(id,item);if(extractGeometry)Extract(snapshot,c,preset,token);return c;
        }
        public static void Extract(NativeSnapshot snapshot,Component c,Preset preset,CancellationToken token,int available=int.MaxValue)
        {
            snapshot.EnsureCurrent();token.ThrowIfCancellationRequested();c.GeometryRequested=true;c.GeometryNote=null;c.Mesh=null;
            if(available<=0){c.GeometryNote="Total triangle memory budget reached. Narrow scope or raise Max cached triangles; box fallback only.";return;}
            var item=snapshot.Native[c.Id];double scale=UnitConversion.ScaleFactor(snapshot.Document.Units,Units.Meters);
            try
            {
                var sink=new PrimitiveSink{Scale=scale,Limit=Math.Min(available,preset.Options.MaxTrianglesPerItem),Token=token};
                var path=ComApiBridge.ToInwOaPath(item);
                foreach(COM.InwOaFragment3 frag in path.Fragments())
                {
                    token.ThrowIfCancellationRequested(); sink.Transform=(Array)frag.GetLocalToWorldMatrix().Matrix;
                    frag.GenerateSimplePrimitives(COM.nwEVertexProperty.eNONE,sink);
                }
                if(sink.OtherPrimitives||sink.Triangles.Count==0) c.GeometryNote="Unavailable or mixed line/point geometry.";
                else if(sink.Triangles.Any(t=>!c.Bounds.Contains(t.A,1e-4)||!c.Bounds.Contains(t.B,1e-4)||!c.Bounds.Contains(t.C,1e-4))) c.GeometryNote="Fragment/world bounding-box mismatch; no exact distance.";
                else c.Mesh=new Mesh(sink.Triangles,item.Geometry.IsSolid);
            }
            catch(OperationCanceledException) {throw;}
            catch(Exception e) when(e is COMException||e is InvalidCastException||e is ArgumentException||e is InvalidOperationException)
            {token.ThrowIfCancellationRequested();c.GeometryNote="Triangle extraction fallback: "+e.Message;}
        }
        public static NativeSnapshot Read(Document doc,IEnumerable<ModelItem> items,Preset preset,CancellationToken token)
        {preset.Validate();NwProps.ResetCache();var snapshot=new NativeSnapshot(doc);foreach(var item in items) Add(snapshot,item,preset,token);return snapshot;}
        public static void VerifyProperties(NativeSnapshot snapshot,Component c,Preset preset)
        {
            snapshot.EnsureCurrent();var item=snapshot.Native[c.Id];var m=preset.Mapping;double scale=UnitConversion.ScaleFactor(snapshot.Document.Units,Units.Meters);
            if((c.SessionIdentity ? c.SourceStableId : c.StableId)!=StableIdentity(item,preset)||c.Category!=m.Category(Read(item,m,"category"))||c.Discipline!=Read(item,m,"discipline")||c.Spec!=Read(item,m,"spec")||c.SizeMm!=ReadLength(item,m,"size",scale)||c.InsulationMm!=ReadLength(item,m,"insulation",scale))throw new InvalidOperationException("Mapped model properties changed after this check. Run again before using model links or creating native tests.");
        }
    }
    public sealed class NativeTestSummary
    {
        public string Name {get;set;}
        public string Guid {get;set;}
        public string Rule {get;set;}
        public int ACount {get;set;}
        public int BCount {get;set;}
        public int Results {get;set;}
        public double RequiredMm {get;set;}
        public string Note {get;set;}
    }
    public static class NativeTests
    {
        public static int Count(SavedItem item) => item is ClashResult ? 1 : item is GroupItem group ? group.Children.Sum(Count) : 0;
        /// <summary>Separate tests per exact insulation thickness bucket. Never alter existing tests.</summary>
        public static List<NativeTestSummary> Create(NativeSnapshot snapshot,Preset preset,bool run,CancellationToken token,Action<int> progress=null)
        {
            snapshot.EnsureCurrent();var plan=NativePlan.Build(snapshot.Items,preset,token);
            var result=new List<NativeTestSummary>();
            string runId=DateTime.UtcNow.ToString("yyyyMMdd_HHmmss")+"_"+System.Guid.NewGuid().ToString("N").Substring(0,6);
            foreach(var p in plan)
            {
                result.Add(CreateOne(snapshot,p,preset,run,token,runId,result.Count+1));progress?.Invoke(result.Count);
            }
            return result;
        }
        public static NativeTestSummary CreateOne(NativeSnapshot snapshot,ClearanceTestPlan p,Preset preset,bool run,CancellationToken token,string runId,int ordinal)
        {
                token.ThrowIfCancellationRequested();snapshot.EnsureCurrent();
                var tests=snapshot.Document.GetClash()?.TestsData;if(tests==null)throw new InvalidOperationException("Open Navisworks Manage to create Clash Detective tests.");
                double factor=UnitConversion.ScaleFactor(Units.Millimeters,snapshot.Document.Units);
                var test=new ClashTest{DisplayName="Clearance Checker / "+runId+" / "+p.RuleId+" / "+ordinal,TestType=ClashTestType.Clearance,Tolerance=p.ThresholdMm*factor};
                var a=new ModelItemCollection();a.AddRange(p.A.Select(id=>snapshot.Native[id]));var b=new ModelItemCollection();b.AddRange(p.B.Select(id=>snapshot.Native[id]));
                test.SelectionA.Selection.CopyFrom(a);test.SelectionB.Selection.CopyFrom(b);tests.TestsAddCopy(tests.Value.TestsRoot,test);
                var added=(ClashTest)tests.Value.TestsRoot.Children.Last();var identity=added.Guid;
                if(run) {tests.TestsRunTest(added);added=tests.Value.TestsRoot.Children.OfType<ClashTest>().Single(t=>t.Guid==identity);}
                return new NativeTestSummary{Name=added.DisplayName,Guid=added.Guid.ToString("D"),Rule=p.RuleId,ACount=a.Count,BCount=b.Count,Results=Count(added),RequiredMm=p.ThresholdMm+preset.Options.ToleranceMm,Note=(p.UnknownInsulation ? "Unknown insulation: known minimum only. " : "")+"Native solid semantics may differ from triangle surfaces. Overlapping rules create independent tests."};
        }
    }
    public sealed class VisualSession : IDisposable
    {
        private sealed class Appearance {public ModelItem Item;public Color Active,Permanent;public double Transparency,PermanentTransparency;}
        private readonly NativeSnapshot snapshot;
        private readonly Dictionary<ModelItem,Appearance> colors=new Dictionary<ModelItem,Appearance>();
        private readonly Dictionary<ModelItem,bool> hidden=new Dictionary<ModelItem,bool>();
        public bool IsDisposed {get;private set;}
        private ModelItemCollection previousSelection;
        private Viewpoint previousView;
        public VisualSession(NativeSnapshot snapshot)
        {
            this.snapshot=snapshot;NwApp.ActiveDocumentChanging+=BeforeChange;snapshot.Document.Models.CollectionChanging+=BeforeChange;
#if NAVIS_MODEL_TRANSFORM_EVENTS
            snapshot.Document.Models.ModelTransformChanging+=BeforeChange;
#else
            // Older hosts have no transform-before event. Restore before any transaction.
            snapshot.Document.TransactionBeginning+=BeforeChange;
#endif
#if NAVIS_FILE_UPDATE_EVENTS
            snapshot.Document.FilesUpdating+=BeforeChange;
#else
            snapshot.Document.TransactionBeginning+=BeforeChange;
#endif
            snapshot.Document.FileSaving+=BeforeChange;
        }
        private void BeforeChange(object sender,EventArgs args){Dispose();}
        public void Focus(IEnumerable<ModelItem> items,bool zoom)
        {
            if(IsDisposed)throw new ObjectDisposedException(nameof(VisualSession));snapshot.EnsureCurrent();
            if(previousSelection==null){previousSelection=new ModelItemCollection();previousSelection.CopyFrom(snapshot.Document.CurrentSelection.SelectedItems);previousView=snapshot.Document.CurrentViewpoint.CreateCopy();}
            var selected=new ModelItemCollection();selected.AddRange(items);snapshot.Document.CurrentSelection.CopyFrom(selected);
            var box=selected.BoundingBox();if(zoom&&!box.IsEmpty){var view=snapshot.Document.CurrentViewpoint.CreateCopy();view.ZoomBox(box);snapshot.Document.ActiveView.CopyViewpointFrom(view,ViewChange.JumpCut);}
        }
        public void Highlight(IEnumerable<ModelItem> items)
        {
            if(IsDisposed)throw new ObjectDisposedException(nameof(VisualSession));snapshot.EnsureCurrent();RestoreColors();foreach(var item in items.SelectMany(i=>i.DescendantsAndSelf).Where(i=>i.HasGeometry).Distinct())
            {
                if(!colors.ContainsKey(item)) {var g=item.Geometry;colors[item]=new Appearance{Item=item,Active=g.ActiveColor,Permanent=g.PermanentColor,Transparency=g.ActiveTransparency,PermanentTransparency=g.PermanentTransparency};}
                snapshot.Document.Models.OverrideTemporaryColor(new[]{item},new Color(1,.25,0));
            }
        }
        public void HideOthers(IEnumerable<ModelItem> items)
        {
            if(IsDisposed)throw new ObjectDisposedException(nameof(VisualSession));snapshot.EnsureCurrent();if(hidden.Count!=0) RestoreHidden();
            var keep=new HashSet<ModelItem>();foreach(var item in items) {foreach(var child in item.DescendantsAndSelf) keep.Add(child);for(var p=item;p!=null;p=p.Parent) keep.Add(p);}
            foreach(var item in snapshot.Document.Models.RootItemDescendantsAndSelf) hidden[item]=item.IsHidden;
            snapshot.Document.Models.SetHidden(hidden.Keys.Where(i=>!keep.Contains(i)),true);snapshot.Document.Models.SetHidden(keep,false);
        }
        private void RestoreHidden()
        {foreach(var group in hidden.GroupBy(p=>p.Value)) snapshot.Document.Models.SetHidden(group.Select(p=>p.Key),group.Key);hidden.Clear();}
        private void RestoreColors()
        {
            foreach(var old in colors.Values)
            {
                snapshot.Document.Models.ResetTemporaryMaterials(new[]{old.Item});
                if(!old.Active.Equals(old.Permanent))snapshot.Document.Models.OverrideTemporaryColor(new[]{old.Item},old.Active);
                if(old.Transparency!=old.PermanentTransparency)snapshot.Document.Models.OverrideTemporaryTransparency(new[]{old.Item},old.Transparency);
            }
            colors.Clear();
        }
        public void Dispose()
        {
            if(IsDisposed)return;IsDisposed=true;
            try
            {
                snapshot.EnsureVisualCurrent();
                RestoreColors();
                RestoreHidden();
                if(previousSelection!=null){snapshot.Document.CurrentSelection.CopyFrom(previousSelection);snapshot.Document.ActiveView.CopyViewpointFrom(previousView,ViewChange.JumpCut);}
            }
            catch(InvalidOperationException) { }
            finally {colors.Clear();hidden.Clear();NwApp.ActiveDocumentChanging-=BeforeChange;snapshot.Document.Models.CollectionChanging-=BeforeChange;
#if NAVIS_MODEL_TRANSFORM_EVENTS
            snapshot.Document.Models.ModelTransformChanging-=BeforeChange;
#else
            snapshot.Document.TransactionBeginning-=BeforeChange;
#endif
#if NAVIS_FILE_UPDATE_EVENTS
            snapshot.Document.FilesUpdating-=BeforeChange;
#else
            snapshot.Document.TransactionBeginning-=BeforeChange;
#endif
            snapshot.Document.FileSaving-=BeforeChange;}
        }
    }
}
