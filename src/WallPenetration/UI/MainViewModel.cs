using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using WallPenetration.Core;
using WallPenetration.Settings;

namespace WallPenetration.UI
{
    public class LevelItem
    {
        public string Name { get; set; }
        public double ZMin { get; set; }
        public double ZMax { get; set; }
        public override string ToString() => Name;
    }

    /// <summary>Everything the main dialog edits. Plain properties are enough: only the dialog changes them.</summary>
    public class MainViewModel
    {
        public SleeveSettings Settings { get; }
        public ObservableCollection<SourceModel> Sources { get; }
        public ObservableCollection<WallCategoryRule> WallCategories { get; }
        public ObservableCollection<ClearanceRule> ClearanceRules { get; }
        public List<LevelItem> Levels { get; }
        public List<string> ScopeOptions { get; } = new List<string> { "Whole model", "Active view", "Selected level" };

        public bool Ducts { get; set; }
        public bool Pipes { get; set; }
        public bool CableTrays { get; set; }
        public bool Conduits { get; set; }
        public int ScopeIndex { get; set; }
        public LevelItem SelectedLevel { get; set; }

        public bool RoundSleeveForRoundMep { get => Settings.RoundSleeveForRoundMep; set => Settings.RoundSleeveForRoundMep = value; }
        public bool CorrectForSkew { get => Settings.CorrectForSkew; set => Settings.CorrectForSkew = value; }
        public double ExtraDepthIn { get => Settings.ExtraDepthIn; set => Settings.ExtraDepthIn = value; }
        public double MinMepSizeIn { get => Settings.MinMepSizeIn; set => Settings.MinMepSizeIn = value; }
        public string RectFamilyName { get => Settings.RectFamilyName; set => Settings.RectFamilyName = value; }
        public string RoundFamilyName { get => Settings.RoundFamilyName; set => Settings.RoundFamilyName = value; }
        public string FamilyFolder { get => Settings.FamilyFolder; set => Settings.FamilyFolder = value; }

        public bool PerpendicularOnly { get => Settings.PerpendicularOnly; set => Settings.PerpendicularOnly = value; }
        public double PerpendicularToleranceDeg { get => Settings.PerpendicularToleranceDeg; set => Settings.PerpendicularToleranceDeg = value; }
        public double RoundingToleranceIn { get => Settings.RoundingToleranceIn; set => Settings.RoundingToleranceIn = value; }

        /// <summary>True for the clash report: nothing is placed, so the family settings are hidden.</summary>
        public bool ReportOnly { get; set; }
        public string RunButtonText => ReportOnly ? "Find clashes" : "Detect penetrations";
        public string WindowTitle => ReportOnly ? "Wall Clashes: MEP vs walls (report only)" : "Wall Penetration";
        public System.Windows.Visibility PlacementVisibility => ReportOnly ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;

        public string SettingsPath => SleeveSettings.FilePath;

        public MainViewModel(SleeveSettings settings, IEnumerable<SourceModel> sources, List<LevelItem> levels)
        {
            Settings = settings;
            Sources = new ObservableCollection<SourceModel>(sources);
            WallCategories = new ObservableCollection<WallCategoryRule>(settings.WallCategories);
            ClearanceRules = new ObservableCollection<ClearanceRule>(settings.ClearanceRules);
            Levels = levels;
            SelectedLevel = levels.FirstOrDefault();

            Ducts = settings.UseDucts;
            Pipes = settings.UsePipes;
            CableTrays = settings.UseCableTrays;
            Conduits = settings.UseConduits;
            ScopeIndex = settings.ScopeIndex;
        }

        /// <summary>Copies the dialog state back into the settings object.</summary>
        public void ApplyToSettings()
        {
            Settings.WallCategories = WallCategories.Where(c => c != null && !string.IsNullOrWhiteSpace(c.Name)).ToList();
            Settings.ClearanceRules = ClearanceRules.Where(r => r != null).ToList();
            Settings.UseDucts = Ducts;
            Settings.UsePipes = Pipes;
            Settings.UseCableTrays = CableTrays;
            Settings.UseConduits = Conduits;
            Settings.ScopeIndex = ScopeIndex;
        }

        public DetectionRequest BuildRequest(Autodesk.Revit.DB.View activeView)
        {
            var req = new DetectionRequest
            {
                Sources = Sources.Where(s => s.IsLoaded && (s.UseWalls || s.UseMep)).ToList(),
                Ducts = Ducts,
                Pipes = Pipes,
                CableTrays = CableTrays,
                Conduits = Conduits,
                Scope = (DetectionScope)ScopeIndex,
                ActiveView = activeView,
                PerpendicularOnly = PerpendicularOnly,
                PerpendicularToleranceDeg = PerpendicularToleranceDeg,
            };
            foreach (var c in WallCategories.Where(c => c.Enabled && !string.IsNullOrWhiteSpace(c.Name)))
                req.WallCategories.Add(c.Name);
            if (req.Scope == DetectionScope.Level && SelectedLevel != null)
            {
                req.LevelZMin = SelectedLevel.ZMin;
                req.LevelZMax = SelectedLevel.ZMax;
            }
            return req;
        }

        /// <summary>Returns an error message, or null when the choices can run.</summary>
        public string Validate()
        {
            if (!Sources.Any(s => s.IsLoaded && s.UseWalls)) return "Tick at least one model to take walls from.";
            if (!Sources.Any(s => s.IsLoaded && s.UseMep)) return "Tick at least one model to take ducts and pipes from.";
            if (!(Ducts || Pipes || CableTrays || Conduits)) return "Tick at least one element type.";
            if (!WallCategories.Any(c => c.Enabled)) return "Tick at least one wall type.";
            if (ScopeIndex == (int)DetectionScope.Level && SelectedLevel == null) return "Pick a level.";
            return null;
        }
    }
}
