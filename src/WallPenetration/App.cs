using System.Reflection;
using Autodesk.Revit.UI;

namespace WallPenetration
{
    /// <summary>
    /// Entry point Revit loads at startup (named in WallPenetration.addin).
    /// Adds a "MEP Tools" tab with a "Wall Penetration" panel and two buttons.
    /// </summary>
    public class App : IExternalApplication
    {
        public const string TabName = "MEP Tools";
        public const string PanelName = "Wall Penetration";

        public Result OnStartup(UIControlledApplication app)
        {
            try { app.CreateRibbonTab(TabName); }
            catch { /* the tab already exists */ }

            RibbonPanel panel = app.CreateRibbonPanel(TabName, PanelName);
            string dll = Assembly.GetExecutingAssembly().Location;

            panel.AddItem(new PushButtonData("FindClashes", "Find\nClashes", dll, typeof(Commands.ClashReportCommand).FullName)
            {
                ToolTip = "List where ducts and pipes (including MEP Fabrication) cross walls in linked or host models. Report only: nothing is placed.",
                LongDescription = "Defaults to the active view and to perpendicular crossings. Filter by wall type (CMU, Concrete, Stud...). "
                                  + "Double-click a row to zoom to it. Export the list to Excel.",
                LargeImage = Icons.Sleeve(32),
                Image = Icons.Sleeve(16),
            });

            panel.AddItem(new PushButtonData("PlaceSleeves", "Place\nSleeves", dll, typeof(Commands.PlaceSleevesCommand).FullName)
            {
                ToolTip = "Find wall penetrations and place sized sleeves (face-based families on host or linked walls).",
                LongDescription = "Sleeve = MEP size + 2 x insulation + clearance by wall type and fire rating. "
                                  + "Rerun after model changes to resize, move and flag orphan sleeves.",
                LargeImage = Icons.Sleeve(32),
                Image = Icons.Sleeve(16),
            });

            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication app) => Result.Succeeded;
    }
}
