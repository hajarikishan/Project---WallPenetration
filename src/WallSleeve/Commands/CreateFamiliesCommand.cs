using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using WallSleeve.Core;
using WallSleeve.Settings;

namespace WallSleeve.Commands
{
    /// <summary>
    /// Builds WS_Sleeve_Rect.rfa and WS_Sleeve_Round.rfa from Revit's face-based Generic Model template,
    /// flex-tests them, saves them to the family folder and loads them into the open project.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class CreateFamiliesCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIApplication uiapp = data.Application;
            Document project = uiapp.ActiveUIDocument?.Document;
            SleeveSettings settings = SleeveSettings.Load();

            string template = SleeveFamilyBuilder.FindTemplate(uiapp.Application) ?? AskForTemplate();
            if (template == null) return Result.Cancelled;

            string folder = settings.FamilyFolder;
            var targets = new[] { settings.RectFamilyName, settings.RoundFamilyName }
                .Select(n => Path.Combine(folder, n + ".rfa")).ToList();
            if (targets.Any(File.Exists))
            {
                var ask = new TaskDialog("Sleeve families")
                {
                    MainInstruction = "Replace the existing sleeve families?",
                    MainContent = string.Join("\n", targets.Where(File.Exists)),
                    CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
                    DefaultButton = TaskDialogResult.No,
                };
                if (ask.Show() != TaskDialogResult.Yes) return Result.Cancelled;
            }

            var builder = new SleeveFamilyBuilder(uiapp.Application, settings);
            var report = new List<string> { "Template: " + template, "" };
            bool allOk = true;

            foreach (var build in new Func<FamilyBuildResult>[]
                     {
                         () => builder.BuildRect(template, folder),
                         () => builder.BuildRound(template, folder),
                     })
            {
                FamilyBuildResult r = null;
                try
                {
                    r = build();
                    report.Add($"{r.Name}: {(r.FlexOk ? "OK" : "CHECK")} - saved to {r.Path}");
                    report.AddRange(r.Log.Select(l => "   " + l));

                    if (project != null && !project.IsFamilyDocument && r.FamilyDoc != null)
                    {
                        r.FamilyDoc.LoadFamily(project, new SilentFamilyLoadOptions());
                        report.Add("   Loaded into " + project.Title);
                    }
                    allOk &= r.FlexOk;
                }
                catch (Exception ex)
                {
                    allOk = false;
                    report.Add("FAILED: " + ex.Message);
                }
                finally
                {
                    try { r?.FamilyDoc?.Close(false); } catch { }
                }
                report.Add("");
            }

            var td = new TaskDialog("Sleeve families")
            {
                MainInstruction = allOk ? "Sleeve families created and flex-tested" : "Sleeve families created, but some checks failed",
                MainContent = allOk
                    ? "Both families were saved and loaded. The Wall Sleeves command will use them."
                    : "Open the families and check the items marked FAILED. docs/FAMILY_SPEC.md shows how to fix them by hand.",
                ExpandedContent = string.Join("\n", report),
            };
            td.Show();
            return Result.Succeeded;
        }

        private static string AskForTemplate()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Pick the \"Generic Model face based\" family template",
                Filter = "Family templates (*.rft)|*.rft",
            };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }
    }
}
