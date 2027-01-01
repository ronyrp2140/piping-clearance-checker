using System.Reflection;
using System.Windows.Forms;
using Autodesk.Navisworks.Api.Plugins;
using NwApp=Autodesk.Navisworks.Api.Application;
[assembly: AssemblyVersion(ClearanceChecker.Core.Product.Version)]
[assembly: AssemblyFileVersion(ClearanceChecker.Core.Product.Version)]
[assembly: AssemblyTitle("Clearance Checker")]
[assembly: AssemblyProduct("RKSH Piping Tools - Clearance Checker")]
namespace ClearanceChecker.RKSH
{
    [Plugin("ClearanceCheckerRibbon","RKSH",DisplayName="Clearance Checker")]
    [RibbonLayout("ClearanceChecker.xaml")]
    [RibbonTab("ID_PipingToolsTab",DisplayName="Piping Review")]
    [Command("CC_Show",DisplayName="Clearance Checker",Icon="icons\\clearance_16.png",LargeIcon="icons\\clearance_32.png",ToolTip="Rule-based piping minimum clearance checks")]
    public sealed class ClearanceRibbon : CommandHandlerPlugin
    {
        public override int ExecuteCommand(string name,params string[] parameters) {ClearancePane.Show();return 0;}
        public override CommandState CanExecuteCommand(string name) => new CommandState(true);
    }
    [Plugin("ClearanceCheckerPane","RKSH",DisplayName="Clearance Checker",Options=PluginOptions.SupportsControls)]
    [DockPanePlugin(1100,760,MinimumWidth=800,MinimumHeight=620,AutoScroll=false)]
    public sealed class ClearancePane : DockPanePlugin
    {
        public override Control CreateControlPane() => new CheckerControl{Dock=DockStyle.Fill};
        public override void DestroyControlPane(Control pane) {pane?.Dispose();}
        public static void Show() {var record=NwApp.Plugins.FindPlugin("ClearanceCheckerPane.RKSH");var pane=(record?.LoadedPlugin??record?.LoadPlugin()) as DockPanePlugin;if(pane!=null){pane.Visible=true;pane.ActivatePane();}}
    }
    [Plugin("ShowClearanceChecker","RKSH",DisplayName="Clearance Checker")]
    [AddInPlugin(AddInLocation.AddIn)]
    public sealed class ShowClearance : AddInPlugin {public override int Execute(params string[] parameters){ClearancePane.Show();return 0;}}
}
