using Color = System.Drawing.Color;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Navisworks.Api.Plugins;
using PipingTools.Framework;
using NwApp = Autodesk.Navisworks.Api.Application;

namespace PipingTools.Ribbon
{
    /// <summary>The single dockable "Piping Tools" window. Left: tool list by group. Right: the tool page.</summary>
    [Plugin("PipingToolsPane", "RKSH", DisplayName = "Piping Review", ToolTip = "Piping Review work pane", Options = PluginOptions.SupportsControls)]
    [DockPanePlugin(560, 620, AutoScroll = false, MinimumWidth = 420, MinimumHeight = 360)]
    public sealed class PipingPane : DockPanePlugin
    {
        public const string PluginId = "PipingToolsPane.RKSH";
        internal static PaneHost Current;
        static string _pending;

        public override Control CreateControlPane()
        {
            var h = new PaneHost();
            h.Size = new Size(560, 620);
            h.CreateControl();
            Current = h;
            if (_pending != null) { h.Show(_pending); _pending = null; }
            return h;
        }

        public override void DestroyControlPane(Control pane)
        {
            if (ReferenceEquals(Current, pane)) Current = null;
            if (pane != null) pane.Dispose();
        }

        public static void ShowTool(string id)
        {
            PluginRecord rec = NwApp.Plugins.FindPlugin(PluginId);
            if (rec == null) { MessageBox.Show("Piping Tools pane is not loaded."); return; }
            var pane = (rec.LoadedPlugin ?? rec.LoadPlugin()) as DockPanePlugin;
            if (pane == null) return;
            if (Current == null) _pending = id;
            pane.Visible = true;
            pane.ActivatePane();
            if (Current != null && !string.IsNullOrEmpty(id)) Current.Show(id);
        }
    }

    internal sealed class PaneHost : UserControl
    {
        readonly TreeView _tree = new TreeView { Dock = DockStyle.Fill, HideSelection = false, FullRowSelect = true, ShowLines = false, BorderStyle = BorderStyle.None, ItemHeight = 22 };
        readonly Panel _host = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        readonly Dictionary<string, PtPage> _pages = new Dictionary<string, PtPage>();
        bool _syncing;

        void FitParent(object s, EventArgs e) { if (Parent != null && Parent.ClientSize.Width > 50) { Location = Point.Empty; Size = Parent.ClientSize; } }

        public PaneHost()
        {
            Font = new Font("Segoe UI", 9f);
            Dock = DockStyle.Fill;
            // Navisworks hosts the pane in a parent that ignores Dock: follow the parent size ourselves (UI check 16-Oct: pane stuck at ~110x130 px)
            ParentChanged += (s, e) => { if (Parent != null) { Parent.Resize -= FitParent; Parent.Resize += FitParent; FitParent(null, null); } };
            var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, SplitterWidth = 4 };
            split.Panel1MinSize = 120;
            var reload = new Button { Text = "Reload model properties", Dock = DockStyle.Bottom, Height = 30, AutoEllipsis = true, FlatStyle = FlatStyle.Flat };
            reload.Click += (s, e) => { ModelKeys.Invalidate(); ClearPages(); ShowSelected(); };
            var hdr = new Label { Text = "PIPING REVIEW", Dock = DockStyle.Top, Height = 26, Padding = new Padding(8, 6, 0, 0), BackColor = PtPage.Accent, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 9f) };
            split.Panel1.Controls.Add(_tree);
            split.Panel1.Controls.Add(reload);
            split.Panel1.Controls.Add(hdr);
            split.Panel2.Controls.Add(_host);
            Controls.Add(split);
            HandleCreated += (s, e) => { try { split.SplitterDistance = 150; } catch { } };

            foreach (var g in ToolRegistry.All.OfType<IPageTool>().GroupBy(t => t.Group).OrderBy(g => GroupOrder(g.Key)))
            {
                var gn = _tree.Nodes.Add(g.Key);
                gn.NodeFont = new Font("Segoe UI Semibold", 9f);
                foreach (var t in g.OrderBy(x => x.Title)) gn.Nodes.Add(new TreeNode(t.Title) { Tag = t, ToolTipText = t.Description });
            }
            _tree.ShowNodeToolTips = true;
            _tree.ExpandAll();
            _tree.AfterSelect += (s, e) => { if (!_syncing) ShowSelected(); };
            NwApp.ActiveDocumentChanged += OnDocChanged;
            Disposed += (s, e) => NwApp.ActiveDocumentChanged -= OnDocChanged;
        }

        static int GroupOrder(string g)
        {
            var order = new[] { "Line List", "Search & Sets", "Properties", "Quantities", "Checks", "Clash", "Visual", "Review", "Help" };
            int i = Array.IndexOf(order, g);
            return i < 0 ? 99 : i;
        }

        void OnDocChanged(object s, EventArgs e) { ModelKeys.Invalidate(); ClearPages(); ShowSelected(); }

        void ClearPages()
        {
            _host.Controls.Clear();
            foreach (var p in _pages.Values) p.Dispose();
            _pages.Clear();
        }

        void ShowSelected()
        {
            var t = _tree.SelectedNode == null ? null : _tree.SelectedNode.Tag as IPageTool;
            if (t != null) ShowPage(t);
        }

        public void Show(string id)
        {
            foreach (TreeNode g in _tree.Nodes)
                foreach (TreeNode n in g.Nodes)
                    if (n.Tag is ITool && ((ITool)n.Tag).Id == id)
                    {
                        _syncing = true; _tree.SelectedNode = n; _syncing = false;
                        ShowPage((IPageTool)n.Tag);
                        return;
                    }
        }

        void ShowPage(IPageTool t)
        {
            PtPage p;
            if (!_pages.TryGetValue(t.Id, out p))
            {
                var old = Cursor.Current;
                Cursor.Current = Cursors.WaitCursor;
                try { p = t.CreatePage(); }
                catch (Exception ex)
                {
                    PtLog.Error("CreatePage " + t.Id, ex);
                    p = new PtPage(t.Title, "Could not open this tool.");
                    p.SetStatus("Error: " + ex.Message, true);
                }
                finally { Cursor.Current = old; }
                if (!NwProps.HasModel) p.SetStatus("Open a model, then click 'Reload model properties'.");
                _pages[t.Id] = p;
            }
            _host.Controls.Clear();
            _host.Controls.Add(p);
            PtLog.Write("Page " + t.Id);
        }
    }
}

