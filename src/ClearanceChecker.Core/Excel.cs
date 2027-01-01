using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Threading;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;

namespace ClearanceChecker.Core
{
    public static class Excel
    {
        public static int Validate(string path) {using(var file=SpreadsheetDocument.Open(path,false)) return new OpenXmlValidator().Validate(file).Count();}
        public static void Write(string path,RunReport report)
        {Write(path,Review.Compare(report,null,CancellationToken.None),null,CancellationToken.None);}
        public static void Write(string path,ReviewBook book,IReadOnlyList<ReviewRow> visible,CancellationToken token,Action<int> progress=null)
        {
            book.Validate();var report=book.Report;var rows=visible??book.Rows;
            if(rows.Count>1048575) throw new ArgumentException("Excel supports at most 1048575 result rows. Filter the results or save a review JSON file.");
            token.ThrowIfCancellationRequested();
            path=Path.GetFullPath(path); Directory.CreateDirectory(Path.GetDirectoryName(path)); string tmp=path+".writing-"+Guid.NewGuid().ToString("N")+".xlsx";
            using(var file=SpreadsheetDocument.Create(tmp,SpreadsheetDocumentType.Workbook))
            {
                var wb=file.AddWorkbookPart(); wb.Workbook=new Workbook(new BookViews(new WorkbookView()),new Sheets());
                var data=Sheet(wb,"Clearances",new[]{"Severity","Rule","Item A ID","Item A","Item B ID","Item B","Measured mm","Required mm","Box lower bound mm","Nominal mm","Insulation A mm","Insulation B mm","Method","Notes","Review status","Comment","Revision state","Current","Previous mm","Change mm","Shortfall mm","Review key","Previous required mm","Required change mm"});
                int done=0;
                foreach(var row in rows) {token.ThrowIfCancellationRequested();var r=row.Finding;Row(data,new object[]{r.Severity,r.Rule,r.AId,r.AName,r.BId,r.BName,r.MeasuredMm,r.RequiredMm,r.LowerBoundMm,r.NominalMm,r.InsulationAMm,r.InsulationBMm,r.Method,r.Note,row.ReviewStatus,row.Comment,row.Change,row.Current ? "Yes" : "No",row.PreviousMm,row.DeltaMm,row.ShortfallMm,row.Key,row.PreviousRequiredMm,row.RequiredDeltaMm});if(++done%100==0)progress?.Invoke(done);}
                data.Parent.Append(new AutoFilter{Reference="A1:X"+(rows.Count+1)});
                var rules=Sheet(wb,"Rules",new[]{"ID","Enabled","A discipline","A category","A spec","A min size mm","A max size mm","B discipline","B category","B spec","B min size mm","B max size mm","Minimum mm"});
                foreach(var r in report.Preset.Rules) Row(rules,new object[]{r.Id,r.Enabled.ToString(),r.A.Discipline,r.A.Category,r.A.Spec,r.A.MinSizeMm,r.A.MaxSizeMm,r.B.Discipline,r.B.Category,r.B.Spec,r.B.MinSizeMm,r.B.MaxSizeMm,r.MinMm});
                var meta=Sheet(wb,"Run",new[]{"Key","Value"});
                var values=new Dictionary<string,object>{{"Product","Clearance Checker "+Product.Version},{"Model",report.Model},{"Started UTC",report.StartedUtc},{"Status",report.Status},{"Items",report.Items},{"Examined pairs",report.ExaminedPairs},{"Results",report.Results.Count},{"Exported review rows",rows.Count},{"Scope",report.ScopeKey},{"Comparison",book.ComparisonNote},{"Baseline UTC",book.BaselineUtc},{"Missing triangle items",report.MissingTriangles},{"Missing category items",report.MissingCategories},{"Unknown pipe insulation",report.UnknownPipeInsulation},{"Elapsed seconds",report.ElapsedSeconds},{"Distance units","mm"},{"Tolerance mm",report.Preset.Options.ToleranceMm},{"Maximum pairs",report.Preset.Options.MaxPairs},{"Threads",report.Preset.Options.Threads},{"Batch size",report.Preset.Options.BatchSize},{"Geometry includes insulation",report.Preset.Options.GeometryIncludesInsulation.ToString()},{"Geometry basis","Tessellated surfaces with containment for native closed solids; review unresolved geometry in Clash Detective."}};
                foreach(var v in values) Row(meta,new object[]{v.Key,v.Value});
                string json=JsonPreset.Serialize(report.Preset);for(int offset=0;offset<json.Length;offset+=30000)Row(meta,new object[]{"Preset JSON part "+(offset/30000+1),json.Substring(offset,Math.Min(30000,json.Length-offset))});
                Row(meta,new object[]{"Prefilter excluded items",report.PrefilterExcludedItems});Row(meta,new object[]{"Missing spec",report.MissingSpec});Row(meta,new object[]{"Missing size",report.MissingSize});Row(meta,new object[]{"Missing discipline",report.MissingDiscipline});Row(meta,new object[]{"Unknown equipment insulation",report.UnknownEquipmentInsulation});
                var summary=Sheet(wb,"Review summary",new[]{"Rule","Severity","Review status","Revision state","Rows"});
                foreach(var group in rows.GroupBy(r=>new{r.Finding.Rule,r.Finding.Severity,r.ReviewStatus,r.Change})){token.ThrowIfCancellationRequested();Row(summary,new object[]{group.Key.Rule,group.Key.Severity,group.Key.ReviewStatus,group.Key.Change,group.Count()});}
                foreach(var part in wb.WorksheetParts) part.Worksheet.Save(); wb.Workbook.Save();
            }
            using(var check=SpreadsheetDocument.Open(tmp,false)) { var errors=new List<string>();foreach(var error in new OpenXmlValidator().Validate(check)){token.ThrowIfCancellationRequested();errors.Add(error.Description);}if(errors.Count!=0)throw new InvalidDataException("Open XML validation failed: "+string.Join("; ",errors)); }
            token.ThrowIfCancellationRequested();
            Atomic.Publish(tmp,path);
            progress?.Invoke(rows.Count);
        }
        private static SheetData Sheet(WorkbookPart wb,string name,string[] headers)
        {
            var part=wb.AddNewPart<WorksheetPart>(); var data=new SheetData(); part.Worksheet=new Worksheet(new SheetViews(new SheetView(new Pane{VerticalSplit=1,TopLeftCell="A2",ActivePane=PaneValues.BottomLeft,State=PaneStateValues.Frozen}){WorkbookViewId=0}),data);
            wb.Workbook.Sheets.Append(new Sheet{Name=name,Id=wb.GetIdOfPart(part),SheetId=(uint)wb.Workbook.Sheets.ChildElements.Count+1}); Row(data,headers.Cast<object>().ToArray()); return data;
        }
        private static void Row(SheetData data,object[] values)
        {
            var row=new Row(); foreach(object value in values)
            {
                if(value==null) {row.Append(new Cell());continue;}
                if(value is double||value is int)
                {
                    double number=Convert.ToDouble(value,CultureInfo.InvariantCulture); Check.Finite(number); row.Append(new Cell{DataType=CellValues.Number,CellValue=new CellValue(number.ToString("0."+new string('#',340),CultureInfo.InvariantCulture))});
                }
                else
                {
                    string text=Convert.ToString(value,CultureInfo.InvariantCulture); XmlConvert.VerifyXmlChars(text); if(text.Length>32767) throw new ArgumentException("Excel text limit exceeded.");
                    row.Append(new Cell{DataType=CellValues.InlineString,InlineString=new InlineString(new Text(text){Space=SpaceProcessingModeValues.Preserve})});
                }
            }
            data.Append(row);
        }
    }
}
