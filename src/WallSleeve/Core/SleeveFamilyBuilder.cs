using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using WallSleeve.Settings;
using RevitApp = Autodesk.Revit.ApplicationServices.Application;

namespace WallSleeve.Core
{
    public class FamilyBuildResult
    {
        public string Name;
        public string Path;
        public bool Saved;
        public bool FlexOk;
        public List<string> Log = new List<string>();
        public Document FamilyDoc; // left open so the caller can load it into the project, then close it
    }

    /// <summary>
    /// Builds the two face-based Generic Model sleeve families described in docs/FAMILY_SPEC.md:
    ///   rectangular: Sleeve Width (along wall, family X), Sleeve Height (family Y), Sleeve Depth
    ///   round:       Sleeve Diameter, Sleeve Depth
    /// The solid runs from the host face INTO the host (family -Z), Depth deep.
    /// </summary>
    public class SleeveFamilyBuilder
    {
        private readonly RevitApp _app;
        private readonly SleeveSettings _s;

        // Starting sizes (feet). The add-in overwrites them on every placed sleeve.
        private const double W0 = 12.0 / 12, H0 = 8.0 / 12, D0 = 6.0 / 12, DIA0 = 6.0 / 12, DEPTH0 = 8.0 / 12;

        public SleeveFamilyBuilder(RevitApp app, SleeveSettings settings)
        {
            _app = app;
            _s = settings;
        }

        // ------------------------------------------------------------------ template

        /// <summary>Finds "Generic Model face based.rft" (imperial first, then metric) under Revit's template folder.</summary>
        public static string FindTemplate(RevitApp app)
        {
            var roots = new List<string>();
            string path = app.FamilyTemplatePath;
            if (!string.IsNullOrEmpty(path))
            {
                roots.Add(path);
                string parent = Directory.GetParent(path.TrimEnd('\\', '/'))?.FullName;
                if (parent != null) roots.Add(parent);
            }
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            roots.Add(System.IO.Path.Combine(programData, "Autodesk", "RVT " + app.VersionNumber, "Family Templates"));

            string[] names = { "Generic Model face based.rft", "Metric Generic Model face based.rft" };
            foreach (var name in names)
            {
                foreach (var root in roots.Where(Directory.Exists))
                {
                    try
                    {
                        var hit = Directory.GetFiles(root, name, SearchOption.AllDirectories).FirstOrDefault();
                        if (hit != null) return hit;
                    }
                    catch (UnauthorizedAccessException) { }
                    catch (IOException) { }
                }
            }
            return null;
        }

        // ------------------------------------------------------------------ rectangular

        public FamilyBuildResult BuildRect(string template, string folder)
        {
            var r = new FamilyBuildResult { Name = _s.RectFamilyName, Path = System.IO.Path.Combine(folder, _s.RectFamilyName + ".rfa") };
            Document fd = _app.NewFamilyDocument(template) ?? throw new InvalidOperationException("Could not open template " + template);
            r.FamilyDoc = fd;

            FamilyParameter pW, pH, pD;
            Extrusion ext;
            using (var t = new Transaction(fd, "Build rectangular sleeve"))
            {
                t.Start();
                FamilyManager fm = fd.FamilyManager;
                EnsureType(fm);
                pW = AddLength(fm, _s.ParamWidth);
                pH = AddLength(fm, _s.ParamHeight);
                pD = AddLength(fm, _s.ParamDepth);
                fm.Set(pW, W0);
                fm.Set(pH, H0);
                fm.Set(pD, DEPTH0);

                ViewPlan plan = RefLevelPlan(fd);
                OpenViewDepth(plan, r.Log);
                ReferencePlane cLR = CenterPlane(fd, true);
                ReferencePlane cFB = CenterPlane(fd, false);

                // Reference planes, perpendicular to the plan (cut vector Z).
                ReferencePlane left = Plane(fd, plan, new XYZ(-W0 / 2, 2, 0), new XYZ(-W0 / 2, -2, 0), "Sleeve Left");
                ReferencePlane right = Plane(fd, plan, new XYZ(W0 / 2, 2, 0), new XYZ(W0 / 2, -2, 0), "Sleeve Right");
                ReferencePlane bottom = Plane(fd, plan, new XYZ(2, -H0 / 2, 0), new XYZ(-2, -H0 / 2, 0), "Sleeve Bottom");
                ReferencePlane top = Plane(fd, plan, new XYZ(2, H0 / 2, 0), new XYZ(-2, H0 / 2, 0), "Sleeve Top");

                // Box profile on the host face, extruded into the host (sketch plane normal = -Z).
                var p = new[] { new XYZ(-W0 / 2, -H0 / 2, 0), new XYZ(W0 / 2, -H0 / 2, 0), new XYZ(W0 / 2, H0 / 2, 0), new XYZ(-W0 / 2, H0 / 2, 0) };
                var loop = new CurveArray();
                for (int i = 0; i < 4; i++) loop.Append(Line.CreateBound(p[i], p[(i + 1) % 4]));
                ext = MakeExtrusion(fd, loop, DEPTH0);
                fd.Regenerate();

                // Depth: extrusion end follows Sleeve Depth.
                fm.AssociateElementParameterToFamilyParameter(ext.get_Parameter(BuiltInParameter.EXTRUSION_END_PARAM), pD);

                // Lock the four sides to the reference planes.
                Align(fd, plan, left, ext, new XYZ(-1, 0, 0), r.Log);
                Align(fd, plan, right, ext, new XYZ(1, 0, 0), r.Log);
                Align(fd, plan, bottom, ext, new XYZ(0, -1, 0), r.Log);
                Align(fd, plan, top, ext, new XYZ(0, 1, 0), r.Log);

                // Labeled overall dimensions + EQ dimensions keep the sleeve centered on the origin.
                double yDim = H0 / 2 + 0.75, xDim = W0 / 2 + 0.75;
                LabeledDim(fd, plan, left, right, Line.CreateBound(new XYZ(-W0, yDim, 0), new XYZ(W0, yDim, 0)), pW, r.Log);
                EqDim(fd, plan, left, cLR, right, Line.CreateBound(new XYZ(-W0, yDim - 0.35, 0), new XYZ(W0, yDim - 0.35, 0)), r.Log);
                LabeledDim(fd, plan, bottom, top, Line.CreateBound(new XYZ(xDim, -H0, 0), new XYZ(xDim, H0, 0)), pH, r.Log);
                EqDim(fd, plan, bottom, cFB, top, Line.CreateBound(new XYZ(xDim - 0.35, -H0, 0), new XYZ(xDim - 0.35, H0, 0)), r.Log);

                SetDescription(fd, "Rectangular wall sleeve (Wall Sleeves add-in)");
                t.Commit();
            }

            // Flex test: change every parameter, check the solid follows, then undo.
            r.FlexOk = Flex(fd, ext, r.Log, new[]
            {
                (pW, 21.0 / 12, "X", 21.0 / 12),
                (pH, 17.0 / 12, "Y", 17.0 / 12),
                (pD, 12.0 / 12, "Z", 12.0 / 12),
            });

            Save(fd, r);
            return r;
        }

        // ------------------------------------------------------------------ round

        public FamilyBuildResult BuildRound(string template, string folder)
        {
            var r = new FamilyBuildResult { Name = _s.RoundFamilyName, Path = System.IO.Path.Combine(folder, _s.RoundFamilyName + ".rfa") };
            Document fd = _app.NewFamilyDocument(template) ?? throw new InvalidOperationException("Could not open template " + template);
            r.FamilyDoc = fd;

            FamilyParameter pDia, pD;
            Extrusion ext;
            using (var t = new Transaction(fd, "Build round sleeve"))
            {
                t.Start();
                FamilyManager fm = fd.FamilyManager;
                EnsureType(fm);
                pDia = AddLength(fm, _s.ParamDiameter);
                pD = AddLength(fm, _s.ParamDepth);
                fm.Set(pDia, DIA0);
                fm.Set(pD, DEPTH0);

                ViewPlan plan = RefLevelPlan(fd);
                OpenViewDepth(plan, r.Log);

                // Circle as two half arcs, centered on the origin.
                double rad = DIA0 / 2;
                var loop = new CurveArray();
                loop.Append(Arc.Create(XYZ.Zero, rad, 0, Math.PI, XYZ.BasisX, XYZ.BasisY));
                loop.Append(Arc.Create(XYZ.Zero, rad, Math.PI, 2 * Math.PI, XYZ.BasisX, XYZ.BasisY));
                ext = MakeExtrusion(fd, loop, DEPTH0);
                fd.Regenerate();

                fm.AssociateElementParameterToFamilyParameter(ext.get_Parameter(BuiltInParameter.EXTRUSION_END_PARAM), pD);

                // Diameter: label a diameter dimension on the circular edge at the host face.
                LabelDiameter(fd, fm, plan, ext, pDia, r.Log);

                SetDescription(fd, "Round wall sleeve (Wall Sleeves add-in)");
                t.Commit();
            }

            r.FlexOk = Flex(fd, ext, r.Log, new[]
            {
                (pDia, 10.0 / 12, "X", 10.0 / 12),
                (pD, 12.0 / 12, "Z", 12.0 / 12),
            });

            Save(fd, r);
            return r;
        }

        private void LabelDiameter(Document fd, FamilyManager fm, ViewPlan plan, Extrusion ext, FamilyParameter pDia, List<string> log)
        {
            Reference arcRef = CircularEdgeAtFace(ext);
            if (arcRef == null)
            {
                log.Add("Could not find the circular edge to dimension.");
                return;
            }

            // Try a labeled diameter dimension first; fall back to a radius driven by a formula.
            try
            {
                Dimension dim = fd.FamilyCreate.NewDiameterDimension(plan, arcRef, new XYZ(DIA0, DIA0, 0));
                dim.FamilyLabel = pDia;
                log.Add("Diameter dimension labeled.");
                return;
            }
            catch (Exception ex)
            {
                log.Add("Diameter label not accepted (" + ex.Message + "), trying a radius.");
            }

            try
            {
                FamilyParameter pR = AddLength(fm, "Sleeve Radius");
                fm.SetFormula(pR, _s.ParamDiameter + " / 2");
                Dimension dim = fd.FamilyCreate.NewRadialDimension(plan, arcRef, new XYZ(DIA0, 0, 0));
                dim.FamilyLabel = pR;
                log.Add("Radius dimension labeled (Sleeve Radius = Sleeve Diameter / 2).");
            }
            catch (Exception ex)
            {
                log.Add("Radius label failed too: " + ex.Message);
            }
        }

        // ------------------------------------------------------------------ helpers

        private static void EnsureType(FamilyManager fm)
        {
            if (fm.CurrentType == null) fm.NewType("Standard");
        }

        private static FamilyParameter AddLength(FamilyManager fm, string name)
        {
            FamilyParameter existing = fm.get_Parameter(name);
            if (existing != null) return existing;
            return fm.AddParameter(name, GroupTypeId.Geometry, SpecTypeId.Length, true); // instance
        }

        private static ViewPlan RefLevelPlan(Document fd)
        {
            var plans = new FilteredElementCollector(fd).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                .Where(v => !v.IsTemplate).ToList();
            return plans.FirstOrDefault(v => v.Name.IndexOf("Ref", StringComparison.OrdinalIgnoreCase) >= 0)
                   ?? plans.FirstOrDefault()
                   ?? throw new InvalidOperationException("The template has no floor plan view.");
        }

        /// <summary>The sleeve sits below the Ref. Level, inside the host, so the plan must see below it.</summary>
        private static void OpenViewDepth(ViewPlan plan, List<string> log)
        {
            try
            {
                PlanViewRange vr = plan.GetViewRange();
                vr.SetOffset(PlanViewPlane.BottomClipPlane, -10);
                vr.SetOffset(PlanViewPlane.ViewDepthPlane, -10);
                plan.SetViewRange(vr);
            }
            catch (Exception ex)
            {
                log.Add("View range not changed: " + ex.Message);
            }
        }

        private static ReferencePlane CenterPlane(Document fd, bool leftRight)
        {
            string key = leftRight ? "Left/Right" : "Front/Back";
            var planes = new FilteredElementCollector(fd).OfClass(typeof(ReferencePlane)).Cast<ReferencePlane>().ToList();
            var byName = planes.FirstOrDefault(p => p.Name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0);
            if (byName != null) return byName;

            // Fallback: the plane through the origin whose normal is X (left/right) or Y (front/back).
            XYZ n = leftRight ? XYZ.BasisX : XYZ.BasisY;
            return planes.FirstOrDefault(p => Math.Abs(Math.Abs(p.Normal.DotProduct(n)) - 1) < 1e-6 && p.GetPlane().Origin.DotProduct(n) is double d && Math.Abs(d) < 1e-6)
                   ?? throw new InvalidOperationException("Center (" + key + ") reference plane not found in the template.");
        }

        private static ReferencePlane Plane(Document fd, View plan, XYZ bubble, XYZ free, string name)
        {
            ReferencePlane rp = fd.FamilyCreate.NewReferencePlane(bubble, free, XYZ.BasisZ, plan);
            rp.Name = name;
            return rp;
        }

        private static Extrusion MakeExtrusion(Document fd, CurveArray loop, double depth)
        {
            var profile = new CurveArrArray();
            profile.Append(loop);
            // Normal -Z: a positive extrusion end goes into the host.
            SketchPlane sp = SketchPlane.Create(fd, Autodesk.Revit.DB.Plane.CreateByNormalAndOrigin(-XYZ.BasisZ, XYZ.Zero));
            Extrusion ext = fd.FamilyCreate.NewExtrusion(true, profile, sp, depth);
            ext.StartOffset = 0;
            ext.EndOffset = depth;
            return ext;
        }

        private static IEnumerable<PlanarFace> PlanarFaces(Extrusion ext)
        {
            var opt = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true };
            GeometryElement ge = ext.get_Geometry(opt);
            if (ge == null) yield break;
            foreach (GeometryObject o in ge)
            {
                if (!(o is Solid s)) continue;
                foreach (Face f in s.Faces)
                    if (f is PlanarFace pf) yield return pf;
            }
        }

        private static void Align(Document fd, View plan, ReferencePlane rp, Extrusion ext, XYZ normal, List<string> log)
        {
            PlanarFace face = PlanarFaces(ext).FirstOrDefault(f => f.FaceNormal.IsAlmostEqualTo(normal));
            if (face == null)
            {
                log.Add("No face found to lock to " + rp.Name);
                return;
            }
            try
            {
                Dimension a = fd.FamilyCreate.NewAlignment(plan, rp.GetReference(), face.Reference);
                a.IsLocked = true;
            }
            catch (Exception ex)
            {
                log.Add("Could not lock " + rp.Name + ": " + ex.Message);
            }
        }

        private static void LabeledDim(Document fd, View plan, ReferencePlane a, ReferencePlane b, Line line, FamilyParameter label, List<string> log)
        {
            try
            {
                var refs = new ReferenceArray();
                refs.Append(a.GetReference());
                refs.Append(b.GetReference());
                Dimension d = fd.FamilyCreate.NewDimension(plan, line, refs);
                d.FamilyLabel = label;
            }
            catch (Exception ex)
            {
                log.Add("Could not label " + label.Definition.Name + ": " + ex.Message);
            }
        }

        private static void EqDim(Document fd, View plan, ReferencePlane a, ReferencePlane center, ReferencePlane b, Line line, List<string> log)
        {
            try
            {
                var refs = new ReferenceArray();
                refs.Append(a.GetReference());
                refs.Append(center.GetReference());
                refs.Append(b.GetReference());
                Dimension d = fd.FamilyCreate.NewDimension(plan, line, refs);
                d.AreSegmentsEqual = true;
            }
            catch (Exception ex)
            {
                log.Add("Could not add EQ dimension: " + ex.Message);
            }
        }

        /// <summary>Circular edge of the face that sits on the host face (z = 0).</summary>
        private static Reference CircularEdgeAtFace(Extrusion ext)
        {
            foreach (PlanarFace f in PlanarFaces(ext))
            {
                if (Math.Abs(f.Origin.Z) > 1e-6 || Math.Abs(Math.Abs(f.FaceNormal.Z) - 1) > 1e-6) continue;
                foreach (EdgeArray loop in f.EdgeLoops)
                    foreach (Edge e in loop)
                        if (e.AsCurve() is Arc && e.Reference != null) return e.Reference;
            }
            return null;
        }

        private static void SetDescription(Document fd, string text)
        {
            try
            {
                Parameter p = fd.OwnerFamily.get_Parameter(BuiltInParameter.ALL_MODEL_DESCRIPTION);
                if (p != null && !p.IsReadOnly) p.Set(text);
            }
            catch { }
        }

        /// <summary>
        /// Sets each parameter to a test value, regenerates, and checks the solid's extent on the given axis.
        /// Everything is rolled back, so the saved family keeps its start sizes.
        /// </summary>
        private static bool Flex(Document fd, Extrusion ext, List<string> log,
            IEnumerable<(FamilyParameter p, double value, string axis, double expected)> tests)
        {
            bool ok = true;
            using (var t = new Transaction(fd, "Flex test"))
            {
                t.Start();
                FamilyManager fm = fd.FamilyManager;
                foreach (var test in tests)
                {
                    string name = test.p.Definition.Name;
                    try
                    {
                        fm.Set(test.p, test.value);
                        fd.Regenerate();
                        BoundingBoxXYZ bb = ext.get_BoundingBox(null);
                        double size = test.axis == "X" ? bb.Max.X - bb.Min.X : test.axis == "Y" ? bb.Max.Y - bb.Min.Y : bb.Max.Z - bb.Min.Z;
                        double centre = test.axis == "X" ? (bb.Max.X + bb.Min.X) / 2 : test.axis == "Y" ? (bb.Max.Y + bb.Min.Y) / 2 : 0;
                        bool intoHost = bb.Max.Z <= 1e-4;
                        bool pass = Math.Abs(size - test.expected) < 1e-3 && Math.Abs(centre) < 1e-3 && intoHost;
                        log.Add($"Flex {name} = {test.value * 12:0.##}\": " + (pass ? "OK" : $"FAILED (got {size * 12:0.##}\", centre {centre * 12:0.##}\", top {bb.Max.Z * 12:0.##}\")"));
                        ok &= pass;
                    }
                    catch (Exception ex)
                    {
                        log.Add($"Flex {name}: FAILED ({ex.Message})");
                        ok = false;
                    }
                }
                t.RollBack();
            }
            return ok;
        }

        private static void Save(Document fd, FamilyBuildResult r)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(r.Path));
            fd.SaveAs(r.Path, new SaveAsOptions { OverwriteExistingFile = true });
            r.Saved = true;
        }
    }
}
