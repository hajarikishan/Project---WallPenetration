using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace WallPenetration.Core
{
    public static class GeometryUtil
    {
        public const double FtPerIn = 1.0 / 12.0;

        public static Options WallGeometryOptions() => new Options
        {
            ComputeReferences = true,   // needed to host face-based sleeves on the face
            DetailLevel = ViewDetailLevel.Fine,
            IncludeNonVisibleObjects = false,
        };

        public static List<Solid> GetSolids(Element e, Options opt)
        {
            var list = new List<Solid>();
            GeometryElement ge = e.get_Geometry(opt);
            if (ge == null) return list;
            foreach (GeometryObject o in ge)
            {
                if (o is Solid s && s.Volume > 1e-9)
                {
                    list.Add(s);
                }
                else if (o is GeometryInstance gi)
                {
                    foreach (GeometryObject o2 in gi.GetInstanceGeometry())
                        if (o2 is Solid s2 && s2.Volume > 1e-9) list.Add(s2);
                }
            }
            return list;
        }

        /// <summary>Axis-aligned box in host coordinates around an element's box in its own document.</summary>
        public static bool HostBox(BoundingBoxXYZ bb, Transform toHost, out XYZ min, out XYZ max)
        {
            min = max = null;
            if (bb == null) return false;
            Transform t = toHost.Multiply(bb.Transform);
            double x0 = double.MaxValue, y0 = double.MaxValue, z0 = double.MaxValue;
            double x1 = double.MinValue, y1 = double.MinValue, z1 = double.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var p = new XYZ((i & 1) == 0 ? bb.Min.X : bb.Max.X,
                                (i & 2) == 0 ? bb.Min.Y : bb.Max.Y,
                                (i & 4) == 0 ? bb.Min.Z : bb.Max.Z);
                p = t.OfPoint(p);
                x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); z0 = Math.Min(z0, p.Z);
                x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); z1 = Math.Max(z1, p.Z);
            }
            min = new XYZ(x0, y0, z0);
            max = new XYZ(x1, y1, z1);
            return true;
        }

        public static bool BoxesOverlap(XYZ aMin, XYZ aMax, XYZ bMin, XYZ bMax, double tol)
        {
            return aMin.X - tol <= bMax.X && aMax.X + tol >= bMin.X
                && aMin.Y - tol <= bMax.Y && aMax.Y + tol >= bMin.Y
                && aMin.Z - tol <= bMax.Z && aMax.Z + tol >= bMin.Z;
        }

        public static string ParamString(Element e, BuiltInParameter bip)
        {
            Parameter p = e?.get_Parameter(bip);
            if (p == null || !p.HasValue) return "";
            return p.StorageType == StorageType.String ? (p.AsString() ?? "") : (p.AsValueString() ?? "");
        }

        public static double ParamDouble(Element e, BuiltInParameter bip)
        {
            Parameter p = e?.get_Parameter(bip);
            return p != null && p.HasValue && p.StorageType == StorageType.Double ? p.AsDouble() : 0;
        }
    }
}
