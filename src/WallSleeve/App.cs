using System;
using System.Reflection;
using Autodesk.Revit.UI;

namespace WallSleeve
{
    /// <summary>Adds the "Wall Sleeves" button to a "MEP Tools" ribbon tab.</summary>
    public class App : IExternalApplication
    {
        public const string TabName = "MEP Tools";

        public Result OnStartup(UIControlledApplication app)
        {
            try { app.CreateRibbonTab(TabName); }
            catch { /* tab already created by another tool of ours */ }

            RibbonPanel panel = app.CreateRibbonPanel(TabName, "Sleeves");
            string path = Assembly.GetExecutingAssembly().Location;

            var clashes = new PushButtonData("WallClashes", "Find\nClashes", path, typeof(Commands.ClashReportCommand).FullName)
            {
                ToolTip = "List where ducts and pipes (incl. fabrication) cross walls in linked or host models. Report only: nothing is placed.",
                LongDescription = "Defaults to the active floor plan and to perpendicular crossings. Filter by wall type (CMU, Concrete, Stud...). "
                                  + "Double-click a row to zoom to it; export the list to Excel.",
                LargeImage = Icons.Sleeve(32),
                Image = Icons.Sleeve(16),
            };
            panel.AddItem(clashes);

            var button = new PushButtonData("WallSleeves", "Wall\nSleeves", path, typeof(Commands.WallSleeveCommand).FullName)
            {
                ToolTip = "Find where ducts, pipes, cable trays and conduits cross walls (host or linked) and place sized sleeves.",
                LongDescription = "Sleeve = MEP size + 2 x insulation + clearance by wall type and fire rating. "
                                  + "Rerun after model changes to resize, move and flag orphan sleeves.",
                LargeImage = Icons.Sleeve(32),
                Image = Icons.Sleeve(16),
            };
            panel.AddItem(button);
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication app) => Result.Succeeded;
    }
}
