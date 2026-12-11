using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Autodesk.Revit.DB;
using RevitApp = Autodesk.Revit.ApplicationServices.Application;

namespace WallPenetration.Core
{
    /// <summary>
    /// Shared parameters written to every sleeve, bound to Generic Models as instance parameters.
    /// GUIDs are fixed (deploy/WallPenetration_SharedParameters.txt) so tags and schedules work across projects.
    /// </summary>
    public static class SharedParams
    {
        public const string SleeveId = "WS_SleeveId";
        public const string SystemName = "WS_System";
        public const string MepSize = "WS_MepSize";
        public const string Insulation = "WS_Insulation";
        public const string WallCategory = "WS_WallCategory";
        public const string WallType = "WS_WallType";
        public const string FireRating = "WS_FireRating";
        public const string Clearance = "WS_Clearance";
        public const string SourceLink = "WS_SourceLink";
        public const string Status = "WS_Status";

        public static readonly string[] All =
            { SleeveId, SystemName, MepSize, Insulation, WallCategory, WallType, FireRating, Clearance, SourceLink, Status };

        public const string FileName = "WallPenetration_SharedParameters.txt";

        /// <summary>Binds any missing parameter. Call inside an open transaction.</summary>
        public static void Ensure(Document doc, RevitApp app)
        {
            var missing = new List<string>(All);
            var it = doc.ParameterBindings.ForwardIterator();
            while (it.MoveNext())
            {
                if (it.Key is Definition d) missing.Remove(d.Name);
            }
            if (missing.Count == 0) return;

            string file = SharedParamFilePath();
            string original = app.SharedParametersFilename;
            try
            {
                app.SharedParametersFilename = file;
                DefinitionFile defFile = app.OpenSharedParameterFile()
                    ?? throw new InvalidOperationException("Could not open the shared parameter file: " + file);
                DefinitionGroup group = defFile.Groups.get_Item("WallPenetration")
                    ?? throw new InvalidOperationException("Group 'WallPenetration' is missing from " + file);

                CategorySet cats = app.Create.NewCategorySet();
                cats.Insert(Category.GetCategory(doc, BuiltInCategory.OST_GenericModel));
                InstanceBinding binding = app.Create.NewInstanceBinding(cats);

                foreach (var name in missing)
                {
                    Definition def = group.Definitions.get_Item(name);
                    if (def == null) continue;
                    doc.ParameterBindings.Insert(def, binding, GroupTypeId.Data);
                }
            }
            finally
            {
                if (!string.IsNullOrEmpty(original)) app.SharedParametersFilename = original;
            }
        }

        /// <summary>Uses the file next to the add-in; copies it to AppData if the add-in folder is read-only.</summary>
        private static string SharedParamFilePath()
        {
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
            string local = Path.Combine(dir, FileName);
            if (File.Exists(local)) return local;

            string fallback = Path.Combine(Settings.SleeveSettings.Folder, FileName);
            if (!File.Exists(fallback))
                throw new FileNotFoundException("Shared parameter file not found next to the add-in or in " + fallback, FileName);
            return fallback;
        }

        public static void SetString(Element e, string name, string value)
        {
            Parameter p = e.LookupParameter(name);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.String) p.Set(value ?? "");
        }

        public static string GetString(Element e, string name)
        {
            Parameter p = e.LookupParameter(name);
            return p != null && p.StorageType == StorageType.String ? (p.AsString() ?? "") : "";
        }
    }
}
