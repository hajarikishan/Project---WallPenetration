using System.Collections.Generic;
using System.ComponentModel;
using Autodesk.Revit.DB;

namespace WallPenetration.Core
{
    /// <summary>The host model or one link instance, with its link-to-host transform.</summary>
    public class SourceModel
    {
        public string Key { get; set; }            // "HOST" or "L:" + link instance UniqueId (stable)
        public string Name { get; set; }           // shown in the dialog and written to the sleeve
        public Document Doc { get; set; }
        public RevitLinkInstance Link { get; set; } // null for the host model
        public Transform Transform { get; set; }    // source -> host coordinates
        public bool IsHost => Link == null;
        public bool IsLoaded => Doc != null;
        public bool UseWalls { get; set; }
        public bool UseMep { get; set; }
        public string Status => IsLoaded ? (IsHost ? "Host" : "Loaded") : "Not loaded";
    }

    public class WallInfo
    {
        public Wall Wall;
        public SourceModel Source;
        public string Category;      // CMU, Concrete, Stud...
        public string TypeName;
        public string FireRatingText;
        public int FireRatingHours;
        public double ThicknessFt;
        public XYZ Min, Max;         // host-coordinate bounding box
        public XYZ NormalHost;       // horizontal, unit
        private List<Solid> _solids;

        public List<Solid> Solids(Options opt)
        {
            if (_solids == null) _solids = GeometryUtil.GetSolids(Wall, opt);
            return _solids;
        }

        public string Key => Source.Key + ":" + Wall.UniqueId;
    }

    public class MepInfo
    {
        public Element Element;      // MEPCurve or FabricationPart (straight)
        public SourceModel Source;
        public string Kind;          // Duct, Pipe, Cable Tray, Conduit, Fab Duct, Fab Pipe
        public bool IsRound;
        public double WidthIn, HeightIn, DiameterIn; // outside sizes
        public double InsulationIn;
        public string SystemName;
        public string SizeText;
        public Line HostLine;        // centerline in host coordinates
        public XYZ Min, Max;         // host bounding box incl. insulation
        public XYZ WidthAxisHost;    // rectangular: direction of the "Width" side

        public string Key => Source.Key + ":" + Element.UniqueId;
    }

    public enum SleeveStatus
    {
        New,       // no sleeve yet: place one
        Existing,  // a sleeve with this ID already matches: nothing to do
        Resize,    // sleeve exists but its size changed: update parameters
        Move,      // sleeve exists but the penetration moved: replace it
        Manual,    // an untracked sleeve already sits here: skip
        Skewed,    // MEP crosses at a steep angle or runs inside the wall: review
        Orphan,    // tracked sleeve whose penetration no longer exists
    }

    /// <summary>One row in the preview grid.</summary>
    public class Penetration : INotifyPropertyChanged
    {
        public MepInfo Mep;
        public WallInfo WallInfo;
        public string SleeveId;          // stable key: mep|wall[#n]
        public XYZ PointHost;            // where the MEP centerline meets the wall face
        public XYZ FaceNormalHost;       // outward normal of that face
        public Reference FaceRef;        // reference in the wall's own document
        public SleeveSize Size;
        public double DepthIn;
        public double SkewDeg { get; set; }
        public string LevelName { get; set; }
        public ElementId ExistingSleeveId;
        public string WallId => WallInfo == null ? "" : WallInfo.Wall.Id.Value.ToString();

        private bool _include;
        public bool Include
        {
            get => _include;
            set { _include = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Include))); }
        }

        public SleeveStatus StatusValue { get; set; }
        public string Note { get; set; } = "";

        // ----- grid columns -----
        public string Status => StatusValue.ToString();
        public string MepKind => Mep?.Kind ?? "";
        public string MepId => Mep == null ? "" : Mep.Element.Id.Value.ToString();
        public string SystemName => Mep?.SystemName ?? "";
        public string MepSize => Mep?.SizeText ?? "";
        public string Insulation => Mep == null || Mep.InsulationIn <= 0 ? "" : SleeveSizer.Fmt(Mep.InsulationIn) + "\"";
        public string WallCategory => WallInfo?.Category ?? "";
        public string WallType => WallInfo?.TypeName ?? "";
        public string FireRating => WallInfo == null ? "" : (WallInfo.FireRatingHours == 0 ? "None" : WallInfo.FireRatingHours + " hr");
        public string SleeveSize => Size?.Text ?? "";
        public string Clearance => Size == null ? "" : SleeveSizer.Fmt(Size.ClearanceIn) + "\"";
        public string Depth => DepthIn <= 0 ? "" : SleeveSizer.Fmt(DepthIn) + "\"";
        public string WallSource => WallInfo?.Source?.Name ?? "";
        public string MepSource => Mep?.Source?.Name ?? "";

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
