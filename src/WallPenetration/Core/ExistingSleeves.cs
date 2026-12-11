using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using WallPenetration.Settings;

namespace WallPenetration.Core
{
    /// <summary>Sleeves already in the host model, used to skip duplicates and update on rerun.</summary>
    public class ExistingSleeves
    {
        private readonly SleeveSettings _settings;
        public readonly Dictionary<string, FamilyInstance> ById = new Dictionary<string, FamilyInstance>();
        public readonly List<FamilyInstance> All = new List<FamilyInstance>();

        private ExistingSleeves(SleeveSettings settings) { _settings = settings; }

        public static ExistingSleeves Collect(Document doc, SleeveSettings settings)
        {
            var result = new ExistingSleeves(settings);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { settings.RectFamilyName, settings.RoundFamilyName };

            var instances = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_GenericModel)
                .OfClass(typeof(FamilyInstance))
                .Cast<FamilyInstance>()
                .Where(fi => fi.Symbol != null && names.Contains(fi.Symbol.Family.Name));

            foreach (var fi in instances)
            {
                result.All.Add(fi);
                string id = SharedParams.GetString(fi, SharedParams.SleeveId);
                if (!string.IsNullOrEmpty(id) && !result.ById.ContainsKey(id)) result.ById[id] = fi;
            }
            return result;
        }

        /// <summary>Sets New / Existing / Resize / Move / Manual on each detected row.</summary>
        public void Classify(IEnumerable<Penetration> rows)
        {
            double tolFt = _settings.DuplicateToleranceIn / 12.0;
            foreach (var row in rows)
            {
                if (ById.TryGetValue(row.SleeveId, out var fi))
                {
                    row.ExistingSleeveId = fi.Id;
                    if (row.StatusValue != SleeveStatus.New) continue; // keep Skewed rows as they are

                    bool fiRound = string.Equals(fi.Symbol.Family.Name, _settings.RoundFamilyName, StringComparison.OrdinalIgnoreCase);
                    XYZ pos = (fi.Location as LocationPoint)?.Point;

                    if (fiRound != row.Size.IsRound || pos == null || pos.DistanceTo(row.PointHost) > tolFt)
                    {
                        row.StatusValue = SleeveStatus.Move;
                        row.Note = Join(row.Note, "Penetration moved or changed shape: sleeve will be replaced");
                        row.Include = true;
                    }
                    else if (!SizeMatches(fi, row))
                    {
                        row.StatusValue = SleeveStatus.Resize;
                        row.Note = Join(row.Note, "Was " + CurrentSizeText(fi, fiRound));
                        row.Include = true;
                    }
                    else
                    {
                        row.StatusValue = SleeveStatus.Existing;
                        row.Include = false;
                    }
                    continue;
                }

                if (row.StatusValue != SleeveStatus.New) continue;

                // An untracked sleeve (placed by hand or by another tool) at the same spot.
                var near = All.FirstOrDefault(s =>
                {
                    XYZ p = (s.Location as LocationPoint)?.Point;
                    return p != null && p.DistanceTo(row.PointHost) <= tolFt;
                });
                if (near != null)
                {
                    row.StatusValue = SleeveStatus.Manual;
                    row.ExistingSleeveId = near.Id;
                    row.Include = false;
                    row.Note = Join(row.Note, "A sleeve already sits here (no Sleeve ID)");
                }
            }
        }

        /// <summary>
        /// Tracked sleeves whose duct/pipe or wall is gone. Only meaningful for a whole-model run, and only for
        /// sleeves whose sources were part of this run.
        /// </summary>
        public List<Penetration> FindOrphans(IEnumerable<Penetration> rows, ICollection<string> mepSourceKeys, ICollection<string> wallSourceKeys)
        {
            var found = new HashSet<string>(rows.Select(r => r.SleeveId));
            var orphans = new List<Penetration>();
            foreach (var kv in ById)
            {
                if (found.Contains(kv.Key)) continue;
                if (!ParseSources(kv.Key, out string mepSrc, out string wallSrc)) continue;
                if (!mepSourceKeys.Contains(mepSrc) || !wallSourceKeys.Contains(wallSrc)) continue;

                FamilyInstance fi = kv.Value;
                orphans.Add(new Penetration
                {
                    SleeveId = kv.Key,
                    ExistingSleeveId = fi.Id,
                    PointHost = (fi.Location as LocationPoint)?.Point,
                    StatusValue = SleeveStatus.Orphan,
                    Include = false,
                    LevelName = fi.Host?.Name ?? "",
                    Note = "Duct/pipe or wall no longer found. Was " + SharedParams.GetString(fi, SharedParams.MepSize)
                           + " in " + SharedParams.GetString(fi, SharedParams.WallType)
                           + ". Tick to mark WS_Status = Orphan.",
                });
            }
            return orphans;
        }

        /// <summary>Sleeve ID = "SRC:uid|SRC:uid[#n]" where SRC is HOST or L:linkUid.</summary>
        private static bool ParseSources(string id, out string mepSrc, out string wallSrc)
        {
            mepSrc = wallSrc = null;
            var parts = id.Split('|');
            if (parts.Length != 2) return false;
            string wallPart = parts[1];
            int hash = wallPart.IndexOf('#');
            if (hash >= 0) wallPart = wallPart.Substring(0, hash);
            int a = parts[0].LastIndexOf(':'), b = wallPart.LastIndexOf(':');
            if (a <= 0 || b <= 0) return false;
            mepSrc = parts[0].Substring(0, a);
            wallSrc = wallPart.Substring(0, b);
            return true;
        }

        private bool SizeMatches(FamilyInstance fi, Penetration row)
        {
            const double tolIn = 1.0 / 16.0;
            if (row.Size.IsRound)
                return Near(LengthIn(fi, _settings.ParamDiameter), row.Size.DiameterIn, tolIn)
                    && Near(LengthIn(fi, _settings.ParamDepth), row.DepthIn, tolIn);
            return Near(LengthIn(fi, _settings.ParamWidth), row.Size.WidthIn, tolIn)
                && Near(LengthIn(fi, _settings.ParamHeight), row.Size.HeightIn, tolIn)
                && Near(LengthIn(fi, _settings.ParamDepth), row.DepthIn, tolIn);
        }

        private string CurrentSizeText(FamilyInstance fi, bool round) => round
            ? "Ø" + SleeveSizer.Fmt(LengthIn(fi, _settings.ParamDiameter)) + "\""
            : SleeveSizer.Fmt(LengthIn(fi, _settings.ParamWidth)) + "\"x" + SleeveSizer.Fmt(LengthIn(fi, _settings.ParamHeight)) + "\"";

        private static double LengthIn(Element e, string name)
        {
            Parameter p = e.LookupParameter(name);
            return p != null && p.StorageType == StorageType.Double ? p.AsDouble() * 12.0 : double.NaN;
        }

        private static bool Near(double a, double b, double tol) => !double.IsNaN(a) && Math.Abs(a - b) <= tol;

        internal static string Join(string a, string b) => string.IsNullOrEmpty(a) ? b : a + "; " + b;
    }
}
