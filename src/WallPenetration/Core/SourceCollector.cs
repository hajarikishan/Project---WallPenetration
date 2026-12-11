using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace WallPenetration.Core
{
    /// <summary>Finds the host model and every link instance, and suggests which supply walls or MEP.</summary>
    public static class SourceCollector
    {
        private static readonly string[] WallHints = { "ARCH", "ARC", "STR", "STRUCT", "-A-", "_A_", "-S-", "_S_" };
        private static readonly string[] MepHints = { "MECH", "MEP", "PLMB", "PLUMB", "HVAC", "ELEC", "FP", "FIRE", "-M-", "_M_", "-P-", "_P_", "-E-", "_E_" };

        public static List<SourceModel> GetSources(Document host)
        {
            var list = new List<SourceModel>
            {
                new SourceModel
                {
                    Key = "HOST",
                    Name = "Host model: " + host.Title,
                    Doc = host,
                    Transform = Transform.Identity,
                    UseWalls = true,
                    UseMep = true,
                }
            };

            var links = new FilteredElementCollector(host)
                .OfClass(typeof(RevitLinkInstance))
                .Cast<RevitLinkInstance>()
                .OrderBy(l => l.Name);

            foreach (var link in links)
            {
                Document ld = link.GetLinkDocument(); // null when unloaded
                string name = link.Name;
                string upper = name.ToUpperInvariant();
                list.Add(new SourceModel
                {
                    Key = "L:" + link.UniqueId,
                    Name = name,
                    Doc = ld,
                    Link = link,
                    Transform = link.GetTotalTransform(),
                    UseWalls = ld != null && WallHints.Any(h => upper.IndexOf(h, StringComparison.Ordinal) >= 0),
                    UseMep = ld != null && MepHints.Any(h => upper.IndexOf(h, StringComparison.Ordinal) >= 0),
                });
            }
            return list;
        }
    }
}
