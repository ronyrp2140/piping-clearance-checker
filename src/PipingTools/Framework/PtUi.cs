using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PipingTools.Framework
{
    /// <summary>Product name for window titles / message boxes, from the DLL's AssemblyProduct (Piping Review, Piping Sets & Tags ...).</summary>
    public static class PtUi
    {
        static string _p;
        public static string Product { get { if (_p == null) { var a = (System.Reflection.AssemblyProductAttribute)System.Attribute.GetCustomAttribute(typeof(PtUi).Assembly, typeof(System.Reflection.AssemblyProductAttribute)); _p = a != null ? a.Product : "Piping"; } return _p; } }
    }
    /// <summary>One look for every Piping Tools window: Segoe UI, blue header, padded layout.</summary>
    public class PtForm : Form
    {
        public static readonly Color Accent = Color.FromArgb(0, 92, 151);
        public readonly TableLayoutPanel Body;
        protected readonly FlowLayoutPanel Buttons;

        public PtForm(string title, string subtitle, int w = 560, int h = 480)
        {
            Text = PtUi.Product + " - " + title;
            Font = new Font("Segoe UI", 9f);
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(w, h);
            MinimumSize = new Size(420, 300);
            ShowInTaskbar = false;
            BackColor = Color.White;

            var header = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = Accent };
            header.Controls.Add(new Label { Text = subtitle, ForeColor = Color.White, Dock = DockStyle.Bottom, Height = 20, Padding = new Padding(12, 0, 0, 0), Font = new Font("Segoe UI", 8.5f) });
            header.Controls.Add(new Label { Text = title, ForeColor = Color.White, Dock = DockStyle.Top, Height = 30, Padding = new Padding(10, 6, 0, 0), Font = new Font("Segoe UI Semibold", 12f) });

            Buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8), BackColor = Color.FromArgb(242, 242, 242) };
            Body = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, AutoScroll = true };
            Body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            Body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(Body);
            Controls.Add(Buttons);
            Controls.Add(header);
        }

        public Button AddButton(string text, EventHandler click, bool primary = false)
        {
            var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(90, 28), FlatStyle = FlatStyle.System };
            b.Click += click;
            Buttons.Controls.Add(b);
            if (primary) AcceptButton = b;
            return b;
        }

        public T AddRow<T>(string label, T ctl, float height = 0) where T : Control
        {
            int r = Body.RowCount++;
            Body.RowStyles.Add(height > 0 ? new RowStyle(SizeType.Absolute, height) : new RowStyle(SizeType.AutoSize));
            Body.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 6, 0) }, 0, r);
            ctl.Dock = DockStyle.Fill;
            Body.Controls.Add(ctl, 1, r);
            return ctl;
        }

        public static bool NeedModel()
        {
            if (NwProps.HasModel) return true;
            MessageBox.Show("Open a model first.", PtUi.Product, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        /// <summary>Warns and returns false when the scope has no parts.</summary>
        public static bool HasItems(System.Collections.Generic.ICollection<Autodesk.Navisworks.Api.ModelItem> items, bool selectionScope)
        {
            if (items.Count > 0) return true;
            MessageBox.Show(selectionScope ? "Nothing is selected. Select parts in the model or choose 'Whole model'." : "No parts with geometry found in this model.", "Piping Tools", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        public static string AskSave(string defaultName, string filter = "CSV for Excel (*.csv)|*.csv")
        {
            using (var d = new SaveFileDialog { FileName = defaultName, Filter = filter, InitialDirectory = Settings.Get("lastDir", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)) })
            {
                if (d.ShowDialog() != DialogResult.OK) return null;
                Settings.Set("lastDir", System.IO.Path.GetDirectoryName(d.FileName));
                return d.FileName;
            }
        }

        public static void Done(string msg, string file)
        {
            if (file == null) { MessageBox.Show(msg, PtUi.Product); return; }
            if (MessageBox.Show(msg + "\n\nOpen the file now?", PtUi.Product, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                try { System.Diagnostics.Process.Start(file); } catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        public static string SafeName(string s)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }
    }

    /// <summary>Searchable property picker: combo with all "Category|Property" keys.</summary>
    public class PropCombo : ComboBox
    {
        public PropCombo(IEnumerable<string> keys, string preferred)
        {
            DropDownStyle = ComboBoxStyle.DropDown;
            AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            AutoCompleteSource = AutoCompleteSource.ListItems;
            Items.Add("");
            foreach (var k in keys) Items.Add(k);
            Text = preferred ?? "";
            DropDown += (s, e) =>
            {   // read the model's property names only when the user asks for the list
                if (ModelKeys.IsScanned) return;
                Cursor.Current = Cursors.WaitCursor;
                string cur = Text;
                foreach (var k in ModelKeys.Scan()) if (!Items.Contains(k)) Items.Add(k);
                Text = cur;
            };
        }
        public string Key { get { return (Text ?? "").Trim(); } }
    }

    /// <summary>Checked list with a filter box, used to pick many properties.</summary>
    public class PropChecklist : UserControl
    {
        readonly TextBox _filter = new TextBox { Dock = DockStyle.Top };
        readonly CheckedListBox _list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
        readonly List<string> _all;
        readonly HashSet<string> _checked;

        public PropChecklist(IEnumerable<string> keys, IEnumerable<string> preChecked)
        {
            _all = keys.ToList();
            _checked = new HashSet<string>(preChecked ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 30 };
            var all = new LinkLabel { Text = "Tick shown", AutoSize = true, Margin = new Padding(0, 6, 12, 0) };
            var none = new LinkLabel { Text = "Untick all", AutoSize = true, Margin = new Padding(0, 6, 12, 0) };
            all.Click += (s, e) => { for (int i = 0; i < _list.Items.Count; i++) { _list.SetItemChecked(i, true); _checked.Add((string)_list.Items[i]); } };
            none.Click += (s, e) => { _checked.Clear(); Refill(); };
            bar.Controls.Add(all); bar.Controls.Add(none);
            Controls.Add(_list); Controls.Add(bar); Controls.Add(_filter);
            _filter.TextChanged += (s, e) => Refill();
            _list.ItemCheck += (s, e) => { var k = (string)_list.Items[e.Index]; if (e.NewValue == CheckState.Checked) _checked.Add(k); else _checked.Remove(k); };
            try { _filter.GetType().GetProperty("PlaceholderText"); } catch { }
            Refill();
        }

        void Refill()
        {
            string f = _filter.Text.Trim();
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var k in _all)
                if (f.Length == 0 || k.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0)
                    _list.Items.Add(k, _checked.Contains(k));
            _list.EndUpdate();
        }

        public List<string> Checked { get { return _all.Where(k => _checked.Contains(k)).ToList(); } }
    }
}
