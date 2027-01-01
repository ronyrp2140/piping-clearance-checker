using Cursor = System.Windows.Forms.Cursor;
using Cursors = System.Windows.Forms.Cursors;
using View = System.Windows.Forms.View;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Navisworks.Api;
using PipingTools.Framework;
using NwColor = Autodesk.Navisworks.Api.Color;

namespace PipingTools.Tools
{
    public sealed class ColourByPropertyTool : PageToolBase
    {
        public override string Id { get { return "PT_ColourBy"; } }
        public override string Title { get { return "Colour by Property"; } }
        public override string Group { get { return "Visual"; } }
        public override string Description { get { return "Give each value of a property (Line No, Spec, Service...) its own colour; writes a legend CSV. Use Reset Colours to undo."; } }

        static readonly int[][] Palette =
        {
            new[]{230,25,75}, new[]{60,180,75}, new[]{255,225,25}, new[]{0,130,200}, new[]{245,130,48}, new[]{145,30,180},
            new[]{70,240,240}, new[]{240,50,230}, new[]{210,245,60}, new[]{250,190,212}, new[]{0,128,128}, new[]{220,190,255},
            new[]{170,110,40}, new[]{255,250,200}, new[]{128,0,0}, new[]{170,255,195}, new[]{128,128,0}, new[]{255,215,180},
            new[]{0,0,128}, new[]{128,128,128}
        };

        public static List<string[]> Apply(IList<ModelItem> items, string key, bool inherit, bool greyBlank, Dictionary<string, List<ModelItem>> groupsOut = null)
        {
            var groups = new Dictionary<string, ModelItemCollection>(StringComparer.OrdinalIgnoreCase);
            using (var pr = new PtProgress("Piping Tools - Colour by Property", items.Count))
            foreach (var it in items)
            {
                if (!pr.Step()) return new List<string[]>();
                string v = NwProps.Value(it, key, inherit);
                ModelItemCollection c;
                if (!groups.TryGetValue(v, out c)) groups[v] = c = new ModelItemCollection();
                c.Add(it);
            }
            var legend = new List<string[]>();
            if (groupsOut != null) groupsOut.Clear();
            int i = 0;
            var models = NwProps.Doc.Models;
            foreach (var kv in groups.OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                int[] rgb;
                if (kv.Key.Length == 0) { if (!greyBlank) continue; rgb = new[] { 90, 90, 90 }; }
                else
                {
                    rgb = Palette[i % Palette.Length];
                    if (i >= Palette.Length) rgb = rgb.Select(x => (x + 40 * (i / Palette.Length)) % 256).ToArray();
                    i++;
                }
                models.OverridePermanentColor(kv.Value, new NwColor(rgb[0] / 255.0, rgb[1] / 255.0, rgb[2] / 255.0));
                legend.Add(new[] { kv.Key.Length == 0 ? "(blank)" : kv.Key, kv.Value.Count.ToString(), "RGB " + rgb[0] + "," + rgb[1] + "," + rgb[2] });
                if (groupsOut != null) groupsOut[kv.Key] = kv.Value.ToList();
            }
            return legend;
        }

        public override PtPage CreatePage()
        {
            var pg = new PtPage(Title, "Each value gets its own colour (e.g. every line number). Reset Colours undoes it.");
            var scope = new ScopeRow(pg, "colour");
            var keys = ModelKeys.Get();
            var prop = pg.AddRow("Colour by", new PropCombo(keys, Settings.Get("colour.key", Guess.LineNo(keys))));
            var grey = pg.AddRow("", new CheckBox { Text = "Paint parts with no value dark grey", Checked = true, AutoSize = true });
            var leg = pg.AddRow("", new CheckBox { Text = "Save legend CSV", Checked = Settings.Get("colour.legend", "0") == "1", AutoSize = true });
            var list = pg.AddRow("Legend", new ListView { View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable }, 260);
            list.Columns.Add("Value", 200); list.Columns.Add("Parts", 60);
            pg.AddNote("Tip: click a legend row to select those parts.");
            var groups = new Dictionary<string, List<ModelItem>>();
            list.SelectedIndexChanged += (s, e) =>
            {
                if (list.SelectedItems.Count == 0) return;
                List<ModelItem> g;
                if (groups.TryGetValue((string)list.SelectedItems[0].Tag, out g)) { NwProps.Select(g); pg.SetStatus(g.Count + " parts selected."); }
            };
            pg.AddButton("Apply colours", () =>
            {
                if (prop.Key.Length == 0) { pg.SetStatus("Choose a property.", true); return; }
                var items = scope.Items(pg);
                if (items == null) return;
                Settings.Set("colour.key", prop.Key); Settings.Set("colour.legend", leg.Checked ? "1" : "0");
                var legend = Apply(items, prop.Key, scope.Inherit.Checked, grey.Checked, groups);
                list.BeginUpdate(); list.Items.Clear();
                foreach (var x in legend)
                {
                    var rgb = x[2].Substring(4).Split(',').Select(int.Parse).ToArray();
                    var li = new ListViewItem(new[] { x[0], x[1] }) { Tag = x[0] == "(blank)" ? "" : x[0], BackColor = System.Drawing.Color.FromArgb(rgb[0], rgb[1], rgb[2]) };
                    if (rgb[0] * 0.3 + rgb[1] * 0.59 + rgb[2] * 0.11 < 120) li.ForeColor = System.Drawing.Color.White;
                    list.Items.Add(li);
                }
                list.EndUpdate();
                string path = null;
                if (leg.Checked)
                {
                    path = PtPage.AskSave("ColourLegend_" + PtForm.SafeName(prop.Key.Replace("*Piping|", "")) + ".csv");
                    if (path != null) Csv.Write(path, new[] { prop.Key.Replace("*Piping|", "").Replace("|", " : "), "Items", "Colour" }, legend.Select(x => (IList<string>)x));
                }
                pg.Finished(legend.Count + " colours applied to " + items.Count + " parts.", path);
            }, true);
            pg.AddButton("Reset colours", () => { NwProps.Doc.Models.ResetAllPermanentMaterials(); list.Items.Clear(); pg.SetStatus("Colours reset."); });
            return pg;
        }
    }

    public sealed class ResetColoursTool : ToolBase
    {
        public override string Id { get { return "PT_ResetColours"; } }
        public override string Title { get { return "Reset Colours"; } }
        public override string Group { get { return "Visual"; } }
        public override string Description { get { return "Remove all colour/transparency overrides."; } }
        public override void Run()
        {
            if (!PtForm.NeedModel()) return;
            NwProps.Doc.Models.ResetAllPermanentMaterials();
        }
    }

    public sealed class PaneTool : ToolBase
    {
        public override string Id { get { return "PT_Pane"; } }
        public override string Title { get { return "Tools Pane"; } }
        public override string Group { get { return "Help"; } }
        public override string Description { get { return "Open the dockable Piping Review pane (all tools in one window)."; } }
        public override void Run() { Ribbon.PipingPane.ShowTool(null); }
    }

    public sealed class ToolLauncherTool : ToolBase
    {
        public override string Id { get { return "PT_Launcher"; } }
        public override string Title { get { return "All Tools"; } }
        public override string Group { get { return "Help"; } }
        public override string Description { get { return "List of every Piping Review tool with a description; double-click to run."; } }
        public override void Run()
        {
            using (var f = new PtForm("All Tools", "Every Piping Review tool. Double-click a row to run it.", 720, 520))
            {
                var lv = new ListView { View = View.Details, FullRowSelect = true, HideSelection = false };
                lv.Columns.Add("Group", 110); lv.Columns.Add("Tool", 150); lv.Columns.Add("What it does", 420);
                foreach (var t in ToolRegistry.All.OrderBy(x => x.Group).ThenBy(x => x.Title))
                {
                    var li = new ListViewItem(new[] { t.Group, t.Title + (t.IsAvailable ? "" : " (not available)"), t.Description }) { Tag = t, ToolTipText = t.Description };
                    if (!t.IsAvailable) li.ForeColor = System.Drawing.Color.Gray;
                    lv.Items.Add(li);
                }
                f.AddRow("", lv, 360);
                // full width: the empty label column left a 150 px gap (button check 17-Oct)
                f.Body.SetCellPosition(lv, new TableLayoutPanelCellPosition(0, f.Body.GetRow(lv))); f.Body.SetColumnSpan(lv, 2);
                lv.Columns[0].Width = 90; lv.Columns[1].Width = 140; lv.Columns[2].Width = 440; lv.ShowItemToolTips = true;
                lv.DoubleClick += (s, e) => { if (lv.SelectedItems.Count == 1) { var t = (ITool)lv.SelectedItems[0].Tag; f.Close(); ToolRegistry.Run(t.Id); } };
                f.AddButton("Close", (s, e) => f.Close());
                f.AddButton("Open log", (s, e) => { try { System.Diagnostics.Process.Start(PtLog.FilePath); } catch { } });
                f.ShowDialog();
            }
        }
    }
}
