using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using WallPenetration.Core;
using WallPenetration.Settings;
using WallPenetration.UI;

namespace WallPenetration.Commands
{
    /// <summary>Dialog -> detection -> preview -> placement -> summary.</summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class PlaceSleevesCommand : IExternalCommand
    {
        /// <summary>True for the clash report: detect and list, never place.</summary>
        protected virtual bool ReportOnly => false;

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIApplication uiapp = data.Application;
            UIDocument uidoc = uiapp.ActiveUIDocument;
            if (uidoc == null) return Result.Cancelled;
            Document doc = uidoc.Document;

            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show("Wall Penetration", "Run this in a project, not in the family editor.");
                return Result.Cancelled;
            }

            try
            {
                SleeveSettings settings = SleeveSettings.Load();

                // 1) Main dialog
                var vm = new MainViewModel(settings, SourceCollector.GetSources(doc), GetLevels(doc)) { ReportOnly = ReportOnly };
                if (ReportOnly) vm.ScopeIndex = (int)DetectionScope.ActiveView; // "clashes in this floor plan" 
                var main = new MainWindow(vm);
                new WindowInteropHelper(main).Owner = uiapp.MainWindowHandle;
                if (main.ShowDialog() != true) return Result.Cancelled;

                try { settings.Save(); } catch { /* read-only shared settings are fine */ }

                // 2) Detection
                DetectionRequest req = vm.BuildRequest(uidoc.ActiveView);
                DetectionResult result = new PenetrationDetector(doc, settings).Run(req);
                List<Penetration> rows = result.Rows;

                // 3) Compare with sleeves already in the model
                var existing = ExistingSleeves.Collect(doc, settings);
                existing.Classify(rows);
                if (req.Scope == DetectionScope.WholeModel && !ReportOnly)
                {
                    var mepKeys = req.Sources.Where(s => s.UseMep).Select(s => s.Key).ToList();
                    var wallKeys = req.Sources.Where(s => s.UseWalls).Select(s => s.Key).ToList();
                    rows.AddRange(existing.FindOrphans(rows, mepKeys, wallKeys));
                }

                if (rows.Count == 0)
                {
                    TaskDialog.Show(vm.WindowTitle,
                        $"No crossings found.\n\nChecked {result.MepCount} MEP runs against {result.WallCount} walls.\n"
                        + "If the wall count is 0, check the wall type keywords and the Walls checkboxes.");
                    return Result.Cancelled;
                }

                rows = rows.OrderBy(r => r.LevelName).ThenBy(r => r.StatusValue).ThenBy(r => r.SystemName).ToList();

                // 4) Preview
                var preview = new PreviewWindow(rows, uidoc, result, ReportOnly);
                new WindowInteropHelper(preview).Owner = uiapp.MainWindowHandle;
                bool place = preview.ShowDialog() == true;
                if (ReportOnly) return Result.Succeeded; // report only: nothing is changed in the model
                if (!place) return Result.Cancelled;

                // 5) Place
                PlaceResult placed = new SleevePlacer(doc, settings).Place(rows);

                // 6) Summary
                ShowSummary(placed);
                if (placed.TouchedIds.Count > 0)
                {
                    try { uidoc.Selection.SetElementIds(placed.TouchedIds.Where(id => doc.GetElement(id) != null).ToList()); }
                    catch { }
                }
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("Wall Penetration", "Something went wrong:\n" + ex);
                return Result.Failed;
            }
        }

        private static List<LevelItem> GetLevels(Document doc)
        {
            var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                .OrderBy(l => l.ProjectElevation).ToList();
            var items = new List<LevelItem>();
            for (int i = 0; i < levels.Count; i++)
            {
                items.Add(new LevelItem
                {
                    Name = levels[i].Name,
                    ZMin = levels[i].ProjectElevation - 1e-3,
                    ZMax = i + 1 < levels.Count ? levels[i + 1].ProjectElevation - 1e-3 : double.MaxValue,
                });
            }
            return items;
        }

        private static void ShowSummary(PlaceResult r)
        {
            var td = new TaskDialog("Wall Penetration")
            {
                MainInstruction = r.Failed == 0 ? "Sleeves done" : $"Sleeves done with {r.Failed} error(s)",
                MainContent = $"Placed: {r.Placed}\nResized: {r.Updated}\nReplaced (moved): {r.Replaced}\n"
                              + $"Marked orphan: {r.Orphaned}\nErrors: {r.Failed}\n\n"
                              + "The changed sleeves are selected. Undo reverts the whole run.",
            };
            if (r.Errors.Count > 0)
                td.ExpandedContent = string.Join("\n", r.Errors.Take(50)) + (r.Errors.Count > 50 ? $"\n... and {r.Errors.Count - 50} more" : "");
            td.Show();
        }
    }

    /// <summary>
    /// Clash report: finds where ducts and pipes (design or fabrication) cross walls in the host or linked models,
    /// by default only in the active floor plan and only near-perpendicular crossings. Lists them; places nothing.
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    [Regeneration(RegenerationOption.Manual)]
    public class ClashReportCommand : PlaceSleevesCommand
    {
        protected override bool ReportOnly => true;
    }
}
