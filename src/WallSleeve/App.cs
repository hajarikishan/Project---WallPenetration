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

            var button = new PushButtonData("WallSleeves", "Wall\nSleeves", path, typeof(Commands.WallSleeveCommand).FullName)
            {
                ToolTip = "Find where ducts, pipes, cable trays and conduits cross walls (host or linked) and place sized sleeves.",
                LongDescription = "Sleeve = MEP size + 2 x insulation + clearance by wall type and fire rating. "
                                  + "Rerun after model changes to resize, move and flag orphan sleeves.",
                LargeImage = Icons.Sleeve(32),
                Image = Icons.Sleeve(16),
            };
            panel.AddItem(button);

            var families = new PushButtonData("SleeveFamilies", "Sleeve\nFamilies", path, typeof(Commands.CreateFamiliesCommand).FullName)
            {
                ToolTip = "Build the round and rectangular sleeve families, flex-test them, save them and load them into this project.",
                LargeImage = Icons.Sleeve(32),
                Image = Icons.Sleeve(16),
            };
            panel.AddItem(families);
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication app) => Result.Succeeded;
    }
}
