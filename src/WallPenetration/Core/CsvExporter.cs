using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace WallPenetration.Core
{
    /// <summary>Writes the preview grid to a CSV file that opens directly in Excel.</summary>
    public static class CsvExporter
    {
        public static void Write(string path, IEnumerable<Penetration> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", new[]
            {
                "Include", "Status", "MEP", "MEP Id", "System", "MEP Size", "Insulation", "Wall Category", "Wall Type", "Wall Id",
                "Fire Rating", "Sleeve Size", "Clearance", "Depth", "Level", "Skew (deg)", "Wall Source", "MEP Source",
                "X (ft)", "Y (ft)", "Z (ft)", "Sleeve ID", "Note",
            }));

            foreach (var r in rows)
            {
                var p = r.PointHost;
                sb.AppendLine(string.Join(",", new[]
                {
                    r.Include ? "Yes" : "No", r.Status, r.MepKind, r.MepId, r.SystemName, r.MepSize, r.Insulation,
                    r.WallCategory, r.WallType, r.WallId, r.FireRating, r.SleeveSize, r.Clearance, r.Depth, r.LevelName,
                    r.SkewDeg.ToString("0.#", CultureInfo.InvariantCulture), r.WallSource, r.MepSource,
                    p == null ? "" : p.X.ToString("0.###", CultureInfo.InvariantCulture),
                    p == null ? "" : p.Y.ToString("0.###", CultureInfo.InvariantCulture),
                    p == null ? "" : p.Z.ToString("0.###", CultureInfo.InvariantCulture),
                    r.SleeveId, r.Note,
                }.Select(Escape)));
            }

            // UTF-8 with BOM so Excel shows Ø and ° correctly.
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static string Escape(string s)
        {
            s = s ?? "";
            if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }
}
