using Color = System.Drawing.Color;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Navisworks.Api;

namespace PipingTools.Framework
{
    /// <summary>A tool shown inside the docked "Piping Tools" pane.</summary>
    public interface IPageTool : ITool
    {
        PtPage CreatePage();
    }

    /// <summary>Base for docked tools: the ribbon button opens the pane on this tool's page.</summary>
    public abstract class PageToolBase : ToolBase, IPageTool
    {
        public abstract PtPage CreatePage();
        /// <summary>Set by the bundle that owns a dockable pane (keeps Framework free of Ribbon code).</summary>
        public static Action<string> ShowInPane;
        public override void Run() { if (ShowInPane != null) ShowInPane(Id); }
    }

    /// <summary>One look for every docked tool page: header, labelled rows, button bar, status line.</summary>
    public class PtPage : UserControl
    {
        public static readonly Color Accent = Color.FromArgb(0, 92, 151);
        public readonly TableLayoutPanel Body;
        readonly FlowLayoutPanel _buttons;
        readonly Label _status;

        public PtPage(string title, string subtitle)
        {
            Font = new Font("Segoe UI", 9f);
            BackColor = Color.White;
            Dock = DockStyle.Fill;
            var header = new Panel { Dock = DockStyle.Top, Height = 60, BackColor = Accent }; // 60: two-line descriptions were clipped at 50 (button check)
            header.Controls.Add(new Label { Text = subtitle, ForeColor = Color.White, Dock = DockStyle.Fill, Padding = new Padding(10, 0, 6, 4), Font = new Font("Segoe UI", 8.25f), AutoEllipsis = true });
            header.Controls.Add(new Label { Text = title, ForeColor = Color.White, Dock = DockStyle.Top, Height = 24, Padding = new Padding(8, 4, 0, 0), Font = new Font("Segoe UI Semibold", 11f) });
            _status = new Label { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(8, 2, 4, 2), ForeColor = Color.FromArgb(60, 60, 60), BackColor = Color.FromArgb(246, 246, 246), AutoEllipsis = true };
            _buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, 40), FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(6, 6, 6, 0), BackColor = Color.FromArgb(246, 246, 246), WrapContents = true }; // wrap: last buttons (Save sets/Export) were cut off at 570 px
            Body = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8), ColumnCount = 2, AutoScroll = true };
            Body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            Body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(Body);
            Controls.Add(_buttons);
            Controls.Add(_status);
            Controls.Add(header);
        }

        public Button AddButton(string text, Action click, bool primary = false)
        {
            var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(76, 28), FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 0, 6, 6) };
            b.FlatAppearance.BorderColor = Accent;
            if (primary) { b.BackColor = Accent; b.ForeColor = Color.White; b.Font = new Font("Segoe UI Semibold", 9f); }
            b.Click += (s, e) => Guard(text, click);
            _buttons.Controls.Add(b);
            return b;
        }

        /// <summary>Runs an action with wait cursor and turns exceptions into a status message + log.</summary>
        public void Guard(string what, Action a)
        {
            var old = System.Windows.Forms.Cursor.Current;
            try { System.Windows.Forms.Cursor.Current = Cursors.WaitCursor; a(); }
            catch (Exception ex) { PtLog.Error(what, ex); SetStatus("Error: " + ex.Message + "  (log: All Tools > Open log)", true); }
            finally { System.Windows.Forms.Cursor.Current = old; }
        }

        public T AddRow<T>(string label, T ctl, float height = 0) where T : Control
        {
            int r = Body.RowCount++;
            Body.RowStyles.Add(height > 0 ? new RowStyle(SizeType.Absolute, height) : new RowStyle(SizeType.AutoSize));
            Body.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, 0, r);
            ctl.Dock = DockStyle.Fill;
            ctl.Margin = new Padding(0, 2, 0, 2);
            Body.Controls.Add(ctl, 1, r);
            return ctl;
        }

        public void AddNote(string text)
        {
            int r = Body.RowCount++;
            Body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var l = new Label { Text = text, AutoSize = true, MaximumSize = new Size(520, 0), ForeColor = Color.DimGray, Margin = new Padding(0, 4, 0, 4) };
            Body.Controls.Add(l, 0, r);
            Body.SetColumnSpan(l, 2);
        }

        public void SetStatus(string text, bool error = false)
        {
            _status.Text = text;
            _status.ForeColor = error ? Color.Firebrick : Color.FromArgb(40, 40, 40);
        }

        /// <summary>Asks for a save path; remembers the folder per tool.</summary>
        public static string AskSave(string defaultName, string filter = "CSV for Excel (*.csv)|*.csv")
        {
            return PtForm.AskSave(defaultName, filter);
        }

        public void Finished(string msg, string file)
        {
            SetStatus(msg + (file != null ? "  ->  " + file : ""));
            if (file != null && Settings.Get("openAfterExport", "1") == "1")
                try { System.Diagnostics.Process.Start(file); } catch { }
        }
    }

    /// <summary>Shared "Scope" control used by every big tool. WHAT: Current selection (default) / a saved
    /// Selection or Search Set / Whole model (count + confirm; never remembered). LEVEL: selected items only /
    /// down to Pipe-Branch / all child parts. Nothing is read until the tool's Run button calls Items().</summary>
    public sealed class ScopeRow
    {
        public readonly ComboBox Combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        public readonly ComboBox Sets = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        public readonly ComboBox Level = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        public readonly CheckBox Inherit = new CheckBox { Text = "Use pipe/branch value if part has none", Checked = true, AutoSize = true };
        readonly List<SelectionSet> _sets = new List<SelectionSet>();
        readonly int _defaultLevel;

        public ScopeRow(PtPage p, string settingKey, int defaultLevel = 2)
        {
            _defaultLevel = defaultLevel;
            Combo.Items.AddRange(new object[] { "Current selection", "Saved Selection / Search Set", "Whole model" });
            int last; int.TryParse(Settings.Get(settingKey + ".scope2", "0"), out last);
            Combo.SelectedIndex = last == 1 ? 1 : 0;   // Whole model is never restored
            Level.Items.AddRange(new object[] { "Selected items only", "Down to Pipe / Branch", "All child parts" });
            int lv; if (!int.TryParse(Settings.Get(settingKey + ".level", defaultLevel.ToString()), out lv) || lv < 0 || lv > 2) lv = defaultLevel;
            Level.SelectedIndex = lv;
            Inherit.Checked = Settings.Get(settingKey + ".inherit", "1") == "1";
            Sets.Enabled = Combo.SelectedIndex == 1;
            Sets.DropDown += (s, e) => FillSets();     // sets are listed only when the user opens the list
            Combo.SelectedIndexChanged += (s, e) => { Sets.Enabled = Combo.SelectedIndex == 1; if (Sets.Enabled && Sets.Items.Count == 0) FillSets(); Settings.Set(settingKey + ".scope2", Combo.SelectedIndex.ToString()); };
            Level.SelectedIndexChanged += (s, e) => Settings.Set(settingKey + ".level", Level.SelectedIndex.ToString());
            Inherit.CheckedChanged += (s, e) => Settings.Set(settingKey + ".inherit", Inherit.Checked ? "1" : "0");
            p.AddRow("Scope", Combo);
            p.AddRow("Set", Sets);
            p.AddRow("Level", Level);
            p.AddRow("", Inherit);
        }

        void FillSets()
        {
            if (!NwProps.HasModel) return;
            string cur = Sets.SelectedItem as string;
            Sets.Items.Clear(); _sets.Clear();
            Walk(NwProps.Doc.SelectionSets.RootItem, "");
            if (cur != null && Sets.Items.Contains(cur)) Sets.SelectedItem = cur; else if (Sets.Items.Count > 0) Sets.SelectedIndex = 0;
        }
        void Walk(GroupItem g, string prefix)
        {
            foreach (SavedItem si in g.Children)
            {
                var ss = si as SelectionSet;
                if (ss != null) { _sets.Add(ss); Sets.Items.Add(prefix + ss.DisplayName + (ss.HasSearch ? "  (search)" : "")); }
                var sub = si as GroupItem;
                if (sub != null) Walk(sub, prefix + si.DisplayName + " / ");
            }
        }

        public bool SelectionOnly { get { return Combo.SelectedIndex == 0; } }
        public bool WholeModel { get { return Combo.SelectedIndex == 2; } }

        /// <summary>Items in scope at the chosen level; sets the page status and returns null when empty or not confirmed.</summary>
        public List<ModelItem> Items(PtPage page, bool geometryOnly = true)
        {
            if (!NwProps.HasModel) { page.SetStatus("Open a model first.", true); return null; }
            var doc = NwProps.Doc;
            NwProps.ResetCache();
            IEnumerable<ModelItem> baseItems;
            string what;
            if (Combo.SelectedIndex == 0)
            {
                if (doc.CurrentSelection.IsEmpty) { page.SetStatus("Nothing selected - select parts, or choose a saved set / Whole model.", true); return null; }
                baseItems = doc.CurrentSelection.SelectedItems; what = "selection";
            }
            else if (Combo.SelectedIndex == 1)
            {
                if (_sets.Count == 0) FillSets();
                int i = Sets.SelectedIndex;
                if (i < 0 || i >= _sets.Count) { page.SetStatus("Pick a saved set (Sets window) first.", true); return null; }
                var ss = _sets[i];
                var col = ss.HasSearch ? ss.Search.FindAll(doc, false) : ss.ExplicitModelItems;
                baseItems = col; what = "set '" + ss.DisplayName + "'";
            }
            else
            {
                baseItems = doc.Models.RootItems; what = "whole model";
            }
            var list = Expand(baseItems, Level.SelectedIndex, geometryOnly);
            if (list.Count == 0) { page.SetStatus("No items in " + what + " at this level.", true); return null; }
            if (WholeModel && MessageBox.Show("Whole model: " + list.Count.ToString("N0") + " items will be processed.\r\nThis can take a while on a big model. Continue?",
                    "Piping Tools - Scope", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            { page.SetStatus("Cancelled - nothing was run."); return null; }
            return list;
        }

        /// <summary>level 0 = the items themselves, 1 = walk down only until PIPE/BRAN nodes, 2 = all child parts (geometry).</summary>
        public static List<ModelItem> Expand(IEnumerable<ModelItem> items, int level, bool geometryOnly)
        {
            var list = new List<ModelItem>();
            if (level == 0) { list.AddRange(items.Where(x => x != null)); return list; }
            if (level == 1)
            {
                var stack = new Stack<ModelItem>(items.Where(x => x != null));
                while (stack.Count > 0)
                {
                    var m = stack.Pop();
                    string t = Aveva.Val(m, Aveva.Type);
                    if (t == "PIPE" || t == "BRAN") { list.Add(m); continue; }
                    if (t.Length > 0 && t != "SITE" && t != "ZONE" && t != "WORL") continue; // other AVEVA objects: not piping
                    foreach (ModelItem c in m.Children) stack.Push(c);
                }
                return list;
            }
            var seen = new HashSet<ModelItem>();
            foreach (var it in items)
                foreach (var d in it.DescendantsAndSelf)
                    if ((!geometryOnly || d.HasGeometry) && seen.Add(d)) list.Add(d);
            return list;
        }
    }
    /// <summary>Property keys. Opening a page reads NOTHING from the model: a default list is used until the user
    /// opens a property drop-down (then keys are read once from the current selection, or a sample of the model).</summary>
    public static class ModelKeys
    {
        static List<string> _keys;
        static Document _doc;
        static int _modelCount;
        public static readonly string[] Defaults = {
            NwProps.AutoLine, NwProps.AutoBranch, "AVEVA|NAME", "AVEVA|TYPE", "AVEVA|BORE", "AVEVA|:COMPBORE", "AVEVA|HBOR", "AVEVA|DESC",
            "AVEVA|SPRE", "AVEVA|PSPE", "AVEVA|LENG", "AVEVA|AREA", "AVEVA|:PIDNO", "Item|Name", "Item|Type", "Item|Source File Name" };
        public static bool IsScanned { get { var d = NwProps.Doc; return _keys != null && ReferenceEquals(d, _doc) && d != null && d.Models.Count == _modelCount; } }
        public static List<string> Get() { return IsScanned ? _keys : Defaults.ToList(); }
        /// <summary>Only called on a user action (drop-down opened).</summary>
        public static List<string> Scan()
        {
            if (IsScanned) return _keys;
            var d = NwProps.Doc;
            if (!NwProps.HasModel) return Defaults.ToList();
            var items = NwProps.Scope(!d.CurrentSelection.IsEmpty, true);
            var k = NwProps.CollectKeys(items);
            foreach (var x in Defaults) if (!k.Contains(x)) k.Add(x);
            _keys = k; _doc = d; _modelCount = d.Models.Count;
            return _keys;
        }
        public static void Invalidate() { _keys = null; }
    }
}