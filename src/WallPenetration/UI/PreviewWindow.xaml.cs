using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Autodesk.Revit.UI;
using WallPenetration.Core;
using RvtXYZ = Autodesk.Revit.DB.XYZ;

namespace WallPenetration.UI
{
    public partial class PreviewWindow : Window
    {
        private readonly List<Penetration> _rows;
        private readonly UIDocument _uidoc;

        public PreviewWindow(List<Penetration> rows, UIDocument uidoc, DetectionResult result, bool reportOnly = false)
        {
            InitializeComponent();
            if (reportOnly)
            {
                Title = "Wall Clashes: " + rows.Count + " MEP / wall crossings (report only, nothing is placed)";
                PlaceButton.Visibility = Visibility.Collapsed;
                TickNewButton.Visibility = Visibility.Collapsed;
                CloseButton.Content = "Close";
                SleeveColumn.Header = "Sleeve needed";
            }
            _rows = rows;
            _uidoc = uidoc;
            RowsGrid.ItemsSource = _rows;

            var counts = _rows.GroupBy(r => r.Status).OrderBy(g => g.Key).Select(g => $"{g.Key}: {g.Count()}");
            SummaryText.Text = $"Checked {result.MepCount} MEP runs against {result.WallCount} walls and found {_rows.Count} crossings. "
                               + string.Join(",  ", counts)
                               + (result.Messages.Count > 0 ? $"\n{result.Messages.Count} warning(s): " + string.Join(" | ", result.Messages.Take(3)) : "");
        }

        private void OnTickAll(object sender, RoutedEventArgs e) => SetAll(r => r.StatusValue != SleeveStatus.Existing && r.StatusValue != SleeveStatus.Manual);
        private void OnUntickAll(object sender, RoutedEventArgs e) => SetAll(r => false);
        private void OnTickNew(object sender, RoutedEventArgs e) => SetAll(r => r.StatusValue == SleeveStatus.New);

        private void SetAll(Func<Penetration, bool> rule)
        {
            foreach (var r in _rows) r.Include = rule(r);
        }

        private void OnExport(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV for Excel (*.csv)|*.csv",
                FileName = "WallPenetrations_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv",
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                CsvExporter.Write(dlg.FileName, _rows);
                MessageBox.Show(this, "Exported " + _rows.Count + " rows to\n" + dlg.FileName, "Wall Penetration");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Export failed:\n" + ex.Message, "Wall Penetration", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnPlace(object sender, RoutedEventArgs e)
        {
            RowsGrid.CommitEdit();
            if (!_rows.Any(r => r.Include))
            {
                MessageBox.Show(this, "Nothing is ticked.", "Wall Penetration");
                return;
            }
            DialogResult = true;
        }

        /// <summary>Zooms the active Revit view to the penetration (works for linked elements too).</summary>
        private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!(RowsGrid.SelectedItem is Penetration row) || row.PointHost == null) return;
            try
            {
                RvtXYZ p = row.PointHost;
                var d = new RvtXYZ(3, 3, 3); // 3 ft around the sleeve
                UIView view = _uidoc.GetOpenUIViews().FirstOrDefault(v => v.ViewId == _uidoc.ActiveView.Id);
                view?.ZoomAndCenterRectangle(p - d, p + d);

                if (row.ExistingSleeveId != null)
                    _uidoc.Selection.SetElementIds(new List<Autodesk.Revit.DB.ElementId> { row.ExistingSleeveId });
                else if (row.Mep != null && row.Mep.Source.IsHost)
                    _uidoc.Selection.SetElementIds(new List<Autodesk.Revit.DB.ElementId> { row.Mep.Element.Id });
            }
            catch
            {
                // Zoom is a convenience; ignore views that cannot zoom (schedules, sheets).
            }
        }
    }
}
