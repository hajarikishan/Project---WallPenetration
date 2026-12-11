using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using WallPenetration.Settings;

namespace WallPenetration.Core
{
    public enum DetectionScope { WholeModel = 0, ActiveView = 1, Level = 2 }

    public class DetectionRequest
    {
        public List<SourceModel> Sources = new List<SourceModel>();
        public HashSet<string> WallCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool Ducts, Pipes, CableTrays, Conduits;
        public DetectionScope Scope;
        public View ActiveView;
        public double LevelZMin = double.MinValue, LevelZMax = double.MaxValue; // host coordinates, feet

        /// <summary>Keep only crossings within this many degrees of square to the wall (plan angle).</summary>
        public bool PerpendicularOnly;
        public double PerpendicularToleranceDeg = 5;
    }

    public class DetectionResult
    {
        public List<Penetration> Rows = new List<Penetration>();
        public int WallCount, MepCount;
        public List<string> Messages = new List<string>();
    }

    /// <summary>Finds every place a duct/pipe/tray/conduit crosses a selected wall, in host or linked models.</summary>
    public class PenetrationDetector
    {
        private readonly Document _host;
        private readonly SleeveSettings _settings;
        private readonly List<Level> _levels;

        public PenetrationDetector(Document host, SleeveSettings settings)
        {
            _host = host;
            _settings = settings;
            _levels = new FilteredElementCollector(host).OfClass(typeof(Level)).Cast<Level>()
                .OrderBy(l => l.ProjectElevation).ToList();
        }

        public DetectionResult Run(DetectionRequest req)
        {
            var result = new DetectionResult();
            var classifier = new WallClassifier(_settings.WallCategories);
            var opt = GeometryUtil.WallGeometryOptions();

            // 1) Walls
            var walls = new List<WallInfo>();
            foreach (var src in req.Sources.Where(s => s.UseWalls && s.IsLoaded))
            {
                foreach (Wall w in new FilteredElementCollector(src.Doc).OfClass(typeof(Wall)).WhereElementIsNotElementType().Cast<Wall>())
                {
                    string cat = classifier.Classify(w);
                    if (cat == null || !req.WallCategories.Contains(cat)) continue;
                    var info = BuildWall(w, src, cat);
                    if (info != null) walls.Add(info);
                }
            }
            result.WallCount = walls.Count;

            // 2) MEP
            var meps = new List<MepInfo>();
            foreach (var src in req.Sources.Where(s => s.UseMep && s.IsLoaded))
            {
                foreach (var e in CollectMep(src, req, result))
                {
                    MepInfo info = null;
                    try
                    {
                        info = e is FabricationPart fp ? BuildFab(fp, src) : e is MEPCurve m ? BuildMep(m, src) : null;
                    }
                    catch (Exception ex)
                    {
                        result.Messages.Add($"Skipped element {e.Id.Value}: {ex.Message}");
                    }
                    if (info == null) continue;
                    double maxIn = Math.Max(info.IsRound ? info.DiameterIn : Math.Max(info.WidthIn, info.HeightIn), 0);
                    if (maxIn < _settings.MinMepSizeIn) continue;
                    meps.Add(info);
                }
            }
            result.MepCount = meps.Count;

            // 3) Intersections, box test first
            var scio = new SolidCurveIntersectionOptions { ResultType = SolidCurveIntersectionMode.CurveSegmentsInside };
            foreach (var mep in meps)
            {
                foreach (var wall in walls)
                {
                    if (!GeometryUtil.BoxesOverlap(mep.Min, mep.Max, wall.Min, wall.Max, 0.1)) continue;
                    try
                    {
                        FindCrossings(mep, wall, opt, scio, req, result.Rows);
                    }
                    catch (Exception ex)
                    {
                        result.Messages.Add($"{mep.Kind} {mep.Element.Id.Value} x wall {wall.Wall.Id.Value}: {ex.Message}");
                    }
                }
            }
            return result;
        }

        // ---------------- walls ----------------

        private WallInfo BuildWall(Wall w, SourceModel src, string category)
        {
            if (!GeometryUtil.HostBox(w.get_BoundingBox(null), src.Transform, out var min, out var max)) return null;
            WallType type = w.WallType;
            string rating = GeometryUtil.ParamString(type, BuiltInParameter.FIRE_RATING);
            if (string.IsNullOrWhiteSpace(rating))
                rating = GeometryUtil.ParamString(w, BuiltInParameter.FIRE_RATING); // some firms put it on the instance
            return new WallInfo
            {
                Wall = w,
                Source = src,
                Category = category,
                TypeName = type?.Name ?? "",
                FireRatingText = rating,
                FireRatingHours = SleeveSizer.ParseFireRatingHours(rating),
                ThicknessFt = w.Width,
                Min = min,
                Max = max,
            };
        }

        // ---------------- MEP ----------------

        private IEnumerable<Element> CollectMep(SourceModel src, DetectionRequest req, DetectionResult result)
        {
            var cats = new List<BuiltInCategory>();
            if (req.Ducts) { cats.Add(BuiltInCategory.OST_DuctCurves); cats.Add(BuiltInCategory.OST_FabricationDuctwork); }
            if (req.Pipes) { cats.Add(BuiltInCategory.OST_PipeCurves); cats.Add(BuiltInCategory.OST_FabricationPipework); }
            if (req.CableTrays) cats.Add(BuiltInCategory.OST_CableTray);
            if (req.Conduits) cats.Add(BuiltInCategory.OST_Conduit);
            if (cats.Count == 0) return Enumerable.Empty<Element>();

            FilteredElementCollector col = null;
            if (req.Scope == DetectionScope.ActiveView && req.ActiveView != null)
            {
                try
                {
                    col = src.IsHost
                        ? new FilteredElementCollector(_host, req.ActiveView.Id)
                        : new FilteredElementCollector(_host, req.ActiveView.Id, src.Link.Id); // link elements visible in a host view (Revit 2024+)
                }
                catch (Exception ex)
                {
                    result.Messages.Add($"Active-view filter not available for {src.Name} ({ex.Message}); used the whole model.");
                }
            }
            if (col == null) col = new FilteredElementCollector(src.Doc);

            return col.WherePasses(new ElementMulticategoryFilter(cats))
                      .WhereElementIsNotElementType()
                      .Where(e => e is MEPCurve || (e is FabricationPart fp && IsFabStraight(fp)))
                      .ToList();
        }

        private static MepInfo BuildMep(MEPCurve m, SourceModel src)
        {
            if (!(m.Location is LocationCurve lc) || !(lc.Curve is Line line)) return null;
            var hostLine = line.CreateTransformed(src.Transform) as Line;
            if (hostLine == null) return null;

            var bic = (BuiltInCategory)(int)m.Category.Id.Value;
            var info = new MepInfo { Element = m, Source = src, HostLine = hostLine };

            Connector conn = FirstConnector(m.ConnectorManager);
            ConnectorProfileType shape = ConnectorProfileType.Invalid;
            try { if (conn != null) shape = conn.Shape; } catch { }
            try { if (conn != null) info.WidthAxisHost = src.Transform.OfVector(conn.CoordinateSystem.BasisX); } catch { }

            const double inPerFt = 12.0;
            switch (bic)
            {
                case BuiltInCategory.OST_PipeCurves:
                    info.Kind = "Pipe";
                    info.IsRound = true;
                    info.DiameterIn = GeometryUtil.ParamDouble(m, BuiltInParameter.RBS_PIPE_OUTER_DIAMETER) * inPerFt;
                    if (info.DiameterIn <= 0) info.DiameterIn = GeometryUtil.ParamDouble(m, BuiltInParameter.RBS_PIPE_DIAMETER_PARAM) * inPerFt;
                    info.SizeText = GeometryUtil.ParamString(m, BuiltInParameter.RBS_PIPE_DIAMETER_PARAM) + " (OD " + SleeveSizer.Fmt(info.DiameterIn) + "\")";
                    break;

                case BuiltInCategory.OST_Conduit:
                    info.Kind = "Conduit";
                    info.IsRound = true;
                    info.DiameterIn = GeometryUtil.ParamDouble(m, BuiltInParameter.RBS_CONDUIT_OUTER_DIAM_PARAM) * inPerFt;
                    if (info.DiameterIn <= 0) info.DiameterIn = GeometryUtil.ParamDouble(m, BuiltInParameter.RBS_CONDUIT_DIAMETER_PARAM) * inPerFt;
                    info.SizeText = "Ø" + SleeveSizer.Fmt(info.DiameterIn) + "\" OD";
                    break;

                case BuiltInCategory.OST_CableTray:
                    info.Kind = "Cable Tray";
                    info.WidthIn = GeometryUtil.ParamDouble(m, BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM) * inPerFt;
                    info.HeightIn = GeometryUtil.ParamDouble(m, BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM) * inPerFt;
                    info.SizeText = SleeveSizer.Fmt(info.WidthIn) + "x" + SleeveSizer.Fmt(info.HeightIn);
                    break;

                default: // ducts
                    info.Kind = "Duct";
                    double dia = GeometryUtil.ParamDouble(m, BuiltInParameter.RBS_CURVE_DIAMETER_PARAM) * inPerFt;
                    info.IsRound = shape == ConnectorProfileType.Round || (shape == ConnectorProfileType.Invalid && dia > 0);
                    if (info.IsRound)
                    {
                        info.DiameterIn = dia;
                        info.SizeText = "Ø" + SleeveSizer.Fmt(dia);
                    }
                    else
                    {
                        info.WidthIn = GeometryUtil.ParamDouble(m, BuiltInParameter.RBS_CURVE_WIDTH_PARAM) * inPerFt;
                        info.HeightIn = GeometryUtil.ParamDouble(m, BuiltInParameter.RBS_CURVE_HEIGHT_PARAM) * inPerFt;
                        info.SizeText = SleeveSizer.Fmt(info.WidthIn) + "x" + SleeveSizer.Fmt(info.HeightIn)
                                        + (shape == ConnectorProfileType.Oval ? " oval" : "");
                    }
                    break;
            }

            if (bic == BuiltInCategory.OST_DuctCurves || bic == BuiltInCategory.OST_PipeCurves)
            {
                info.InsulationIn = InsulationThicknessFt(m) * inPerFt;
                info.SystemName = GeometryUtil.ParamString(m, BuiltInParameter.RBS_SYSTEM_NAME_PARAM);
            }
            else
            {
                info.SystemName = GeometryUtil.ParamString(m, BuiltInParameter.RBS_CTC_SERVICE_TYPE);
            }

            double halfFt = (Math.Max(info.DiameterIn, Math.Max(info.WidthIn, info.HeightIn)) / 2 + info.InsulationIn) / inPerFt;
            XYZ a = hostLine.GetEndPoint(0), b = hostLine.GetEndPoint(1);
            info.Min = new XYZ(Math.Min(a.X, b.X) - halfFt, Math.Min(a.Y, b.Y) - halfFt, Math.Min(a.Z, b.Z) - halfFt);
            info.Max = new XYZ(Math.Max(a.X, b.X) + halfFt, Math.Max(a.Y, b.Y) + halfFt, Math.Max(a.Z, b.Z) + halfFt);
            return info;
        }

        // ---------------- MEP Fabrication parts ----------------

        private static bool IsFabStraight(FabricationPart fp)
        {
            try { return fp.IsAStraight() && !fp.IsAHanger(); }
            catch { return false; }
        }

        /// <summary>
        /// Fabrication straight: centerline between its two end connectors, outside size from the _OUT
        /// parameters (or _IN + 2 x material/double-wall thickness), insulation from the part itself.
        /// </summary>
        private static MepInfo BuildFab(FabricationPart fp, SourceModel src)
        {
            var ends = new List<Connector>();
            foreach (Connector c in fp.ConnectorManager.Connectors)
                if (c.ConnectorType == ConnectorType.End) ends.Add(c);
            if (ends.Count < 2) return null;
            XYZ a0 = ends[0].Origin, b0 = ends[1].Origin;
            if (a0.DistanceTo(b0) < 1e-3) return null;
            var hostLine = Line.CreateBound(src.Transform.OfPoint(a0), src.Transform.OfPoint(b0));

            const double inPerFt = 12.0;
            bool isPipe = fp.Category != null && fp.Category.Id.Value == (long)BuiltInCategory.OST_FabricationPipework;
            ConnectorProfileType shape = ConnectorProfileType.Invalid;
            try { shape = ends[0].Shape; } catch { }

            var info = new MepInfo { Element = fp, Source = src, HostLine = hostLine, Kind = isPipe ? "Fab Pipe" : "Fab Duct" };
            try { info.WidthAxisHost = src.Transform.OfVector(ends[0].CoordinateSystem.BasisX); } catch { }

            double wall = GeometryUtil.ParamDouble(fp, BuiltInParameter.FABRICATION_PART_MATERIAL_THICKNESS);
            try { wall += fp.DoubleWallMaterialThickness; } catch { }

            double dOut = GeometryUtil.ParamDouble(fp, BuiltInParameter.FABRICATION_PART_DIAMETER_OUT);
            double dIn = GeometryUtil.ParamDouble(fp, BuiltInParameter.FABRICATION_PART_DIAMETER_IN);
            info.IsRound = isPipe || shape == ConnectorProfileType.Round || (shape == ConnectorProfileType.Invalid && (dOut > 0 || dIn > 0));

            if (info.IsRound)
            {
                double d = dOut > 0 ? dOut : (dIn > 0 ? dIn + 2 * wall : 0);
                info.DiameterIn = d * inPerFt;
            }
            else
            {
                double wOut = GeometryUtil.ParamDouble(fp, BuiltInParameter.FABRICATION_PART_WIDTH_OUT);
                double hOut = GeometryUtil.ParamDouble(fp, BuiltInParameter.FABRICATION_PART_DEPTH_OUT);
                if (wOut <= 0) wOut = GeometryUtil.ParamDouble(fp, BuiltInParameter.FABRICATION_PART_WIDTH_IN) + 2 * wall;
                if (hOut <= 0) hOut = GeometryUtil.ParamDouble(fp, BuiltInParameter.FABRICATION_PART_DEPTH_IN) + 2 * wall;
                info.WidthIn = wOut * inPerFt;
                info.HeightIn = hOut * inPerFt;
            }

            try { if (fp.HasInsulation) info.InsulationIn = fp.InsulationThickness * inPerFt; } catch { }
            try { info.SystemName = fp.ServiceName; } catch { }

            string size = null;
            try { size = fp.OverallSize; } catch { }
            if (string.IsNullOrWhiteSpace(size))
                size = info.IsRound ? "Ø" + SleeveSizer.Fmt(info.DiameterIn) : SleeveSizer.Fmt(info.WidthIn) + "x" + SleeveSizer.Fmt(info.HeightIn);
            info.SizeText = size + (info.IsRound
                ? " (OD " + SleeveSizer.Fmt(info.DiameterIn) + "\")"
                : " (out " + SleeveSizer.Fmt(info.WidthIn) + "x" + SleeveSizer.Fmt(info.HeightIn) + ")");

            double halfFt = (Math.Max(info.DiameterIn, Math.Max(info.WidthIn, info.HeightIn)) / 2 + info.InsulationIn) / inPerFt;
            XYZ a = hostLine.GetEndPoint(0), b = hostLine.GetEndPoint(1);
            info.Min = new XYZ(Math.Min(a.X, b.X) - halfFt, Math.Min(a.Y, b.Y) - halfFt, Math.Min(a.Z, b.Z) - halfFt);
            info.Max = new XYZ(Math.Max(a.X, b.X) + halfFt, Math.Max(a.Y, b.Y) + halfFt, Math.Max(a.Z, b.Z) + halfFt);
            return info;
        }

        private static Connector FirstConnector(ConnectorManager cm)
        {
            try
            {
                foreach (Connector c in cm.Connectors)
                    if (c.ConnectorType == ConnectorType.End) return c;
            }
            catch { }
            return null;
        }

        private static double InsulationThicknessFt(MEPCurve m)
        {
            double t = 0;
            try
            {
                foreach (ElementId id in InsulationLiningBase.GetInsulationIds(m.Document, m.Id))
                    if (m.Document.GetElement(id) is InsulationLiningBase ins) t = Math.Max(t, ins.Thickness);
            }
            catch { }
            return t;
        }

        // ---------------- intersection ----------------

        private void FindCrossings(MepInfo mep, WallInfo wall, Options opt, SolidCurveIntersectionOptions scio,
            DetectionRequest req, List<Penetration> rows)
        {
            Transform toWallDoc = wall.Source.Transform.Inverse;
            var lineInWallDoc = mep.HostLine.CreateTransformed(toWallDoc) as Line;
            if (lineInWallDoc == null) return;

            int index = 0;
            foreach (Solid solid in wall.Solids(opt))
            {
                SolidCurveIntersection sci = solid.IntersectWithCurve(lineInWallDoc, scio);
                if (sci == null) continue;
                for (int k = 0; k < sci.SegmentCount; k++)
                {
                    Curve seg = sci.GetCurveSegment(k);
                    if (seg.Length < 1e-3) continue;

                    var row = BuildRow(mep, wall, solid, seg, index, req);
                    index++;
                    if (row == null) continue;

                    if (req.Scope == DetectionScope.Level &&
                        (row.PointHost.Z < req.LevelZMin || row.PointHost.Z >= req.LevelZMax)) continue;

                    rows.Add(row);
                }
            }
        }

        private Penetration BuildRow(MepInfo mep, WallInfo wall, Solid solid, Curve seg, int index, DetectionRequest req)
        {
            XYZ a = seg.GetEndPoint(0), b = seg.GetEndPoint(1);
            Face face = FindVerticalFaceAt(solid, a, out XYZ normal);
            XYZ entry = a;
            if (face == null)
            {
                face = FindVerticalFaceAt(solid, b, out normal);
                entry = b;
            }

            var row = new Penetration
            {
                Mep = mep,
                WallInfo = wall,
                SleeveId = mep.Key + "|" + wall.Key + (index > 0 ? "#" + index : ""),
                PointHost = wall.Source.Transform.OfPoint(entry),
            };
            row.LevelName = LevelNameAt(row.PointHost.Z);

            XYZ dir = mep.HostLine.Direction;
            var dirH = new XYZ(dir.X, dir.Y, 0);
            if (dirH.GetLength() < 1e-6) return null; // vertical riser: runs parallel to a vertical wall

            if (face == null)
            {
                row.StatusValue = SleeveStatus.Skewed;
                row.Note = "No wall face at the crossing (MEP may end inside the wall or hit a wall end)";
                row.Include = false;
                return row;
            }

            row.FaceRef = face.Reference;
            row.FaceNormalHost = wall.Source.Transform.OfVector(normal).Normalize();
            var nH = new XYZ(row.FaceNormalHost.X, row.FaceNormalHost.Y, 0).Normalize();

            double cosH = Math.Abs(dirH.Normalize().DotProduct(nH));
            double cosV = dirH.GetLength();
            row.SkewDeg = Math.Acos(Math.Min(1, cosH)) * 180 / Math.PI;
            if (req.PerpendicularOnly && row.SkewDeg > req.PerpendicularToleranceDeg) return null;

            // Wall width axis: for a rectangular MEP turned on its side, swap width/height.
            double w = mep.WidthIn, h = mep.HeightIn;
            if (!mep.IsRound && mep.WidthAxisHost != null && Math.Abs(mep.WidthAxisHost.Normalize().Z) > 0.7)
            {
                w = mep.HeightIn;
                h = mep.WidthIn;
            }

            ClearanceRule rule = SleeveSizer.FindRule(_settings.ClearanceRules, wall.Category, wall.FireRatingHours);
            row.Size = SleeveSizer.Compute(mep.IsRound, w, h, mep.DiameterIn, mep.InsulationIn, rule, _settings, cosH, cosV);
            row.DepthIn = wall.ThicknessFt * 12.0 + _settings.ExtraDepthIn;

            row.StatusValue = SleeveStatus.New;
            row.Include = true;

            var notes = new List<string>();
            if (!string.IsNullOrWhiteSpace(rule.Note)) notes.Add(rule.Note);
            if (row.SkewDeg > _settings.MaxSkewDeg)
            {
                row.StatusValue = SleeveStatus.Skewed;
                row.Include = false;
                notes.Add($"Crosses at {row.SkewDeg:0}° from square: check");
            }
            else if (row.SkewDeg > 1)
            {
                notes.Add($"Skewed {row.SkewDeg:0}°: sleeve enlarged");
            }
            if (seg.Length < 0.5 * wall.ThicknessFt) notes.Add("MEP ends inside the wall");
            row.Note = string.Join("; ", notes);
            return row;
        }

        /// <summary>Vertical face of the wall solid that contains the point (wall's own coordinates).</summary>
        private static Face FindVerticalFaceAt(Solid solid, XYZ p, out XYZ normal)
        {
            normal = null;
            Face best = null;
            double bestDist = 0.01; // ft
            foreach (Face f in solid.Faces)
            {
                IntersectionResult r = f.Project(p);
                if (r == null || r.Distance > bestDist) continue;
                XYZ n = f.ComputeNormal(r.UVPoint);
                if (Math.Abs(n.Z) > 0.3) continue; // top/bottom faces
                best = f;
                bestDist = r.Distance;
                normal = n;
            }
            return best;
        }

        private string LevelNameAt(double z)
        {
            Level found = null;
            foreach (var l in _levels)
            {
                if (l.ProjectElevation <= z + 1e-3) found = l;
                else break;
            }
            return found?.Name ?? (_levels.Count > 0 ? _levels[0].Name : "");
        }
    }
}
