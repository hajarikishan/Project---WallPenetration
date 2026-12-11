using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace WallPenetration.UI
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _vm;

        public MainWindow(MainViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = vm;
        }

        private void OnSave(object sender, RoutedEventArgs e)
        {
            try
            {
                CommitEdits();
                _vm.ApplyToSettings();
                _vm.Settings.Save();
                MessageBox.Show(this, "Settings saved to\n" + _vm.SettingsPath, "Wall Penetration", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not save settings:\n" + ex.Message, "Wall Penetration", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnDetect(object sender, RoutedEventArgs e)
        {
            CommitEdits();
            string error = _vm.Validate();
            if (error != null)
            {
                MessageBox.Show(this, error, "Wall Penetration", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            _vm.ApplyToSettings();
            DialogResult = true;
        }

        /// <summary>Pushes a half-typed grid cell into the bound object before we read it.</summary>
        private void CommitEdits()
        {
            var focused = System.Windows.Input.Keyboard.FocusedElement as FrameworkElement;
            focused?.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
            foreach (var grid in FindGrids(this))
            {
                grid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true);
            }
        }

        private static System.Collections.Generic.IEnumerable<System.Windows.Controls.DataGrid> FindGrids(DependencyObject root)
        {
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (child is System.Windows.Controls.DataGrid g) yield return g;
                foreach (var inner in FindGrids(child)) yield return inner;
            }
        }
    }

    /// <summary>Enables the level picker only when the scope is "Selected level".</summary>
    public class ScopeIsLevelConverter : IValueConverter
    {
        public static readonly ScopeIsLevelConverter Instance = new ScopeIsLevelConverter();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is int i && i == 2;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            Binding.DoNothing;
    }
}
