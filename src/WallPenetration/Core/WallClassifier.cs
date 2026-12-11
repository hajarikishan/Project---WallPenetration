using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using WallPenetration.Settings;

namespace WallPenetration.Core
{
    /// <summary>Sorts walls into the categories of the rules table (CMU, Concrete, Stud...).</summary>
    public class WallClassifier
    {
        private readonly List<WallCategoryRule> _rules;
        private readonly Dictionary<string, string> _cache = new Dictionary<string, string>();

        public WallClassifier(IEnumerable<WallCategoryRule> rules)
        {
            _rules = rules.Where(r => r != null && !string.IsNullOrWhiteSpace(r.Name)).ToList();
        }

        /// <returns>The category name, or null when no rule matches (or the wall is a curtain wall).</returns>
        public string Classify(Wall wall)
        {
            WallType type = wall.WallType;
            if (type == null || type.Kind == WallKind.Curtain) return null;

            // Cache per document + type, since many walls share a type.
            string cacheKey = wall.Document.PathName + "|" + type.Id.Value;
            if (_cache.TryGetValue(cacheKey, out var cached)) return cached;

            string typeText = type.Name + " " + type.FamilyName + " "
                              + GeometryUtil.ParamString(type, BuiltInParameter.ALL_MODEL_DESCRIPTION) + " "
                              + GeometryUtil.ParamString(type, BuiltInParameter.ALL_MODEL_TYPE_COMMENTS);
            List<string> materials = LayerMaterialNames(wall.Document, type);

            string result = null;

            // 1) Type name keywords, in rule order.
            foreach (var r in _rules)
                if (ContainsAny(typeText, r.TypeNameKeywords)) { result = r.Name; break; }

            // 2) Material keywords: structural layer first, then all layers.
            if (result == null)
            {
                foreach (var r in _rules)
                    if (materials.Any(m => ContainsAny(m, r.MaterialKeywords))) { result = r.Name; break; }
            }

            // 3) Catch-all, so a clash report never silently drops walls with unusual names.
            if (result == null)
            {
                var other = _rules.FirstOrDefault(r => string.Equals(r.Name, SleeveSettings.OtherCategory, StringComparison.OrdinalIgnoreCase));
                if (other != null) result = other.Name;
            }

            _cache[cacheKey] = result;
            return result;
        }

        private static List<string> LayerMaterialNames(Document doc, WallType type)
        {
            var names = new List<string>();
            CompoundStructure cs = type.GetCompoundStructure();
            if (cs == null) return names;

            int structural = cs.StructuralMaterialIndex;
            IList<CompoundStructureLayer> layers = cs.GetLayers();
            if (structural >= 0 && structural < layers.Count)
                AddMaterial(doc, layers[structural].MaterialId, names);

            // Thickest layer next, then the rest.
            foreach (var layer in layers.OrderByDescending(l => l.Width))
                AddMaterial(doc, layer.MaterialId, names);
            return names;
        }

        private static void AddMaterial(Document doc, ElementId id, List<string> names)
        {
            if (id == null || id == ElementId.InvalidElementId) return;
            if (doc.GetElement(id) is Material m && !names.Contains(m.Name)) names.Add(m.Name);
        }

        private static bool ContainsAny(string text, IEnumerable<string> keys)
        {
            if (string.IsNullOrEmpty(text) || keys == null) return false;
            foreach (var k in keys)
                if (!string.IsNullOrWhiteSpace(k) && text.IndexOf(k.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }
    }
}
