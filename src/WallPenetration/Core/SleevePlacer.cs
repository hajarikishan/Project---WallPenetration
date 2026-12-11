using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using WallPenetration.Settings;

namespace WallPenetration.Core
{
    public class PlaceResult
    {
        public int Placed, Updated, Replaced, Orphaned, Failed;
        public List<string> Errors = new List<string>();
        public List<ElementId> TouchedIds = new List<ElementId>();
    }

    /// <summary>Places, resizes, replaces or flags sleeves in one transaction (one Undo step).</summary>
    public class SleevePlacer
    {
        private readonly Document _doc;
        private readonly SleeveSettings _s;
        private FamilySymbol _rect, _round;

        public SleevePlacer(Document doc, SleeveSettings settings)
        {
            _doc = doc;
            _s = settings;
        }

        public PlaceResult Place(IEnumerable<Penetration> rows)
        {
            var result = new PlaceResult();
            var todo = rows.Where(r => r.Include).ToList();
            if (todo.Count == 0) return result;

            using (var t = new Transaction(_doc, "Place wall sleeves"))
            {
                var fho = t.GetFailureHandlingOptions();
                fho.SetFailuresPreprocessor(new WarningSwallower());
                t.SetFailureHandlingOptions(fho);
                t.Start();

                SharedParams.Ensure(_doc, _doc.Application);

                foreach (var row in todo)
                {
                    try
                    {
                        switch (row.StatusValue)
                        {
                            case SleeveStatus.New:
                                result.TouchedIds.Add(Create(row, "Placed").Id);
                                result.Placed++;
                                break;

                            case SleeveStatus.Resize:
                            {
                                var fi = (FamilyInstance)_doc.GetElement(row.ExistingSleeveId);
                                ApplySize(fi, row);
                                WriteData(fi, row, "Updated");
                                result.TouchedIds.Add(fi.Id);
                                result.Updated++;
                                break;
                            }

                            case SleeveStatus.Move:
                                if (row.ExistingSleeveId != null && _doc.GetElement(row.ExistingSleeveId) != null)
                                    _doc.Delete(row.ExistingSleeveId);
                                result.TouchedIds.Add(Create(row, "Updated").Id);
                                result.Replaced++;
                                break;

                            case SleeveStatus.Orphan:
                            {
                                Element e = _doc.GetElement(row.ExistingSleeveId);
                                if (e != null)
                                {
                                    SharedParams.SetString(e, SharedParams.Status, "Orphan");
                                    result.TouchedIds.Add(e.Id);
                                    result.Orphaned++;
                                }
                                break;
                            }

                            case SleeveStatus.Skewed:
                                // The user ticked a skewed row on purpose: place it like a new one.
                                if (row.FaceRef == null || row.Size == null)
                                    throw new InvalidOperationException("No wall face found, cannot place.");
                                result.TouchedIds.Add(Create(row, "Placed").Id);
                                result.Placed++;
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        result.Failed++;
                        result.Errors.Add($"{row.MepKind} {row.MepId} in {row.WallType}: {ex.Message}");
                    }
                }

                t.Commit();
            }
            return result;
        }

        private FamilyInstance Create(Penetration row, string status)
        {
            FamilySymbol symbol = row.Size.IsRound ? Round() : Rect();
            if (!symbol.IsActive) symbol.Activate();

            WallInfo wall = row.WallInfo;
            Reference faceRef = wall.Source.IsHost ? row.FaceRef : row.FaceRef.CreateLinkReference(wall.Source.Link);

            // Family X axis runs horizontally along the wall face, so "Width" is along the wall.
            XYZ refDir = XYZ.BasisZ.CrossProduct(row.FaceNormalHost);
            if (refDir.GetLength() < 1e-6) refDir = XYZ.BasisX;
            refDir = refDir.Normalize();

            FamilyInstance fi = _doc.Create.NewFamilyInstance(faceRef, row.PointHost, refDir, symbol);
            ApplySize(fi, row);
            WriteData(fi, row, status);
            return fi;
        }

        private void ApplySize(FamilyInstance fi, Penetration row)
        {
            if (row.Size.IsRound)
            {
                SetLength(fi, _s.ParamDiameter, row.Size.DiameterIn);
            }
            else
            {
                SetLength(fi, _s.ParamWidth, row.Size.WidthIn);
                SetLength(fi, _s.ParamHeight, row.Size.HeightIn);
            }
            SetLength(fi, _s.ParamDepth, row.DepthIn);
        }

        private static void SetLength(Element e, string name, double inches)
        {
            Parameter p = e.LookupParameter(name);
            if (p == null)
                throw new InvalidOperationException($"Sleeve family has no instance parameter \"{name}\" (see docs/FAMILY_SPEC.md).");
            if (p.IsReadOnly)
                throw new InvalidOperationException($"Parameter \"{name}\" is read-only: make it an instance parameter without a formula.");
            p.Set(inches / 12.0);
        }

        private static void WriteData(FamilyInstance fi, Penetration row, string status)
        {
            var mep = row.Mep;
            var wall = row.WallInfo;
            SharedParams.SetString(fi, SharedParams.SleeveId, row.SleeveId);
            SharedParams.SetString(fi, SharedParams.SystemName, mep?.SystemName);
            SharedParams.SetString(fi, SharedParams.MepSize, mep == null ? "" : mep.Kind + " " + mep.SizeText);
            SharedParams.SetString(fi, SharedParams.Insulation, row.Insulation);
            SharedParams.SetString(fi, SharedParams.WallCategory, wall?.Category);
            SharedParams.SetString(fi, SharedParams.WallType, wall?.TypeName);
            SharedParams.SetString(fi, SharedParams.FireRating, string.IsNullOrWhiteSpace(wall?.FireRatingText) ? row.FireRating : wall.FireRatingText);
            SharedParams.SetString(fi, SharedParams.Clearance, row.Clearance);
            SharedParams.SetString(fi, SharedParams.SourceLink, "Wall: " + row.WallSource + " / MEP: " + row.MepSource);
            SharedParams.SetString(fi, SharedParams.Status, status);
        }

        private FamilySymbol Rect() => _rect ?? (_rect = GetSymbol(_s.RectFamilyName));
        private FamilySymbol Round() => _round ?? (_round = GetSymbol(_s.RoundFamilyName));

        /// <summary>Finds the family in the project, or loads it from the family folder.</summary>
        private FamilySymbol GetSymbol(string familyName)
        {
            FamilySymbol sym = FindSymbol(familyName);
            if (sym != null) return sym;

            string path = Path.Combine(_s.FamilyFolder ?? "", familyName + ".rfa");
            if (!File.Exists(path))
                throw new InvalidOperationException($"Family \"{familyName}\" is not loaded and was not found at {path}.");

            if (!_doc.LoadFamily(path, new SilentFamilyLoadOptions(), out Family fam) || fam == null)
            {
                sym = FindSymbol(familyName);
                if (sym != null) return sym;
                throw new InvalidOperationException("Could not load " + path);
            }
            ElementId first = fam.GetFamilySymbolIds().FirstOrDefault();
            return first == null ? null : (FamilySymbol)_doc.GetElement(first);
        }

        private FamilySymbol FindSymbol(string familyName) =>
            new FilteredElementCollector(_doc)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .FirstOrDefault(s => string.Equals(s.Family.Name, familyName, StringComparison.OrdinalIgnoreCase));
    }

    internal class SilentFamilyLoadOptions : IFamilyLoadOptions
    {
        public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues)
        {
            overwriteParameterValues = false;
            return true;
        }

        public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
        {
            source = FamilySource.Family;
            overwriteParameterValues = false;
            return true;
        }
    }

    /// <summary>Drops warnings (e.g. "instances overlap") so a large run is not interrupted.</summary>
    internal class WarningSwallower : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor fa)
        {
            foreach (FailureMessageAccessor f in fa.GetFailureMessages())
                if (f.GetSeverity() == FailureSeverity.Warning) fa.DeleteWarning(f);
            return FailureProcessingResult.Continue;
        }
    }
}
