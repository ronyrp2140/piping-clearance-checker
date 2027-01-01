using Autodesk.Navisworks.Api.Plugins;
using PipingTools.Framework;

namespace PipingTools.Ribbon
{
    /// <summary>The "Piping Tools" ribbon tab. Each [Command] id == an ITool.Id.
    /// Layout lives in en-US\PipingTools.xaml. To add a button see ADDING_A_PLUGIN.md.</summary>
    [Plugin("PipingTools", "RKSH", DisplayName = "Piping Review", ToolTip = "Piping Review ribbon tab")]
    [RibbonLayout("PipingTools.xaml")]
    [RibbonTab("ID_PipingToolsTab", DisplayName = "Piping Review")]
    [Command("PT_PropExport", DisplayName = "Property Export", Icon = "icons\\export_16.png", LargeIcon = "icons\\export_32.png", ToolTip = "Export chosen properties to CSV for Excel")]
    [Command("PT_ModelCheck", DisplayName = "Model Check", Icon = "icons\\check_16.png", LargeIcon = "icons\\check_32.png", ToolTip = "Find parts with missing Line No / Spec / Size")]
    [Command("PT_ClashExport", DisplayName = "Clash Export", Icon = "icons\\clash_16.png", LargeIcon = "icons\\clash_32.png", ToolTip = "Clash results to CSV grouped by line number (Manage only)")]
    [Command("PT_ColourBy", DisplayName = "Colour by Property", Icon = "icons\\colour_16.png", LargeIcon = "icons\\colour_32.png", ToolTip = "Colour each line/spec/service differently")]
    [Command("PT_ResetColours", DisplayName = "Reset Colours", Icon = "icons\\reset_16.png", LargeIcon = "icons\\reset_32.png", ToolTip = "Remove colour overrides")]
    [Command("PT_Launcher", DisplayName = "All Tools", Icon = "icons\\all_16.png", LargeIcon = "icons\\all_32.png", ToolTip = "List every tool with help; open the log")]
    [Command("PT_LineBrowser", DisplayName = "Line Browser", Icon = "icons\\lines_16.png", LargeIcon = "icons\\lines_32.png", ToolTip = "All lines with part counts; select / isolate / zoom / save sets")]
    [Command("PT_LineCompare", DisplayName = "Line List Compare", Icon = "icons\\compare_16.png", LargeIcon = "icons\\compare_32.png", ToolTip = "Line list (Excel paste / CSV) vs model: missing, extra, spec mismatch")]
    [Command("PT_SpecBore", DisplayName = "Spec / Bore Check", Icon = "icons\\spec_16.png", LargeIcon = "icons\\spec_32.png", ToolTip = "Lines with more than one spec, parts without spec, bores")]
    [Command("PT_ClashViews", DisplayName = "Clash Viewpoints", Icon = "icons\\clashvp_16.png", LargeIcon = "icons\\clashvp_32.png", ToolTip = "Saved viewpoint per clash, folders per line (Manage only)")]
    [Command("PT_Pane", DisplayName = "Tools Pane", Icon = "icons\\pane_16.png", LargeIcon = "icons\\pane_32.png", ToolTip = "Open the dockable Piping Tools pane")]
    public sealed class PipingRibbon : CommandHandlerPlugin
    {
        public override int ExecuteCommand(string name, params string[] parameters)
        {
            if (!Licence.Allowed("PipingReview")) return 0;
            ToolRegistry.Run(name);
            return 0;
        }

        public override CommandState CanExecuteCommand(string name)
        {
            var t = ToolRegistry.Find(name);
            return new CommandState(t != null && t.IsAvailable);
        }

        public override bool TryShowCommandHelp(string name) { return false; }
    }
}
