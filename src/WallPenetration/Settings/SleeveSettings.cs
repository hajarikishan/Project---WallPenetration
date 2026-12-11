using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace WallPenetration.Settings
{
    /// <summary>Maps wall types to a sleeve category (CMU, Concrete, Stud, ...).</summary>
    [DataContract]
    public class WallCategoryRule
    {
        /// <summary>Category name shown as a checkbox, e.g. "CMU".</summary>
        [DataMember(Order = 1)] public string Name { get; set; }

        /// <summary>Tick state of the checkbox.</summary>
        [DataMember(Order = 2)] public bool Enabled { get; set; } = true;

        /// <summary>Case-insensitive text matched against the wall type and family name.</summary>
        [DataMember(Order = 3)] public List<string> TypeNameKeywords { get; set; } = new List<string>();

        /// <summary>Case-insensitive text matched against the wall's layer material names.</summary>
        [DataMember(Order = 4)] public List<string> MaterialKeywords { get; set; } = new List<string>();

        public string KeywordsText
        {
            get => string.Join(", ", TypeNameKeywords ?? new List<string>());
            set => TypeNameKeywords = SplitList(value);
        }

        public string MaterialKeywordsText
        {
            get => string.Join(", ", MaterialKeywords ?? new List<string>());
            set => MaterialKeywords = SplitList(value);
        }

        internal static List<string> SplitList(string text)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return list;
            foreach (var part in text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var t = part.Trim();
                if (t.Length > 0) list.Add(t);
            }
            return list;
        }
    }

    /// <summary>
    /// Clearance for a wall category and fire rating.
    /// Sleeve = MEP size + 2 x insulation + clearance, then rounded up.
    /// The clearance is the TOTAL added to each dimension (1" means 1/2" each side).
    /// </summary>
    [DataContract]
    public class ClearanceRule
    {
        /// <summary>Wall category name, or "*" for any category.</summary>
        [DataMember(Order = 1)] public string WallCategory { get; set; } = "*";

        /// <summary>"*" any rating, "0" unrated, "1", "2", "3", "4" = hours.</summary>
        [DataMember(Order = 2)] public string FireRating { get; set; } = "*";

        /// <summary>Total clearance added to width and height of a rectangular sleeve (inches).</summary>
        [DataMember(Order = 3)] public double RectClearanceIn { get; set; } = 1.0;

        /// <summary>Total clearance added to the diameter of a round sleeve (inches).</summary>
        [DataMember(Order = 4)] public double RoundClearanceIn { get; set; } = 1.0;

        /// <summary>Rectangular sleeve sizes round up to this increment (inches). 0 = no rounding.</summary>
        [DataMember(Order = 5)] public double RoundUpIn { get; set; } = 1.0;

        /// <summary>Free text written to the sleeve, e.g. "UL W-L-1001 firestop".</summary>
        [DataMember(Order = 6)] public string Note { get; set; } = "";
    }

    [DataContract]
    public class SleeveSettings
    {
        [DataMember(Order = 1)] public int SchemaVersion { get; set; } = 2;

        [DataMember(Order = 2)] public List<WallCategoryRule> WallCategories { get; set; }
        [DataMember(Order = 3)] public List<ClearanceRule> ClearanceRules { get; set; }

        /// <summary>Round sleeves are picked from this list (inches); above the list, round up to 2".</summary>
        [DataMember(Order = 4)] public List<double> StandardRoundSizesIn { get; set; }

        // Families
        [DataMember(Order = 10)] public string RectFamilyName { get; set; }
        [DataMember(Order = 11)] public string RoundFamilyName { get; set; }
        [DataMember(Order = 12)] public string FamilyFolder { get; set; }
        [DataMember(Order = 13)] public string ParamWidth { get; set; }
        [DataMember(Order = 14)] public string ParamHeight { get; set; }
        [DataMember(Order = 15)] public string ParamDiameter { get; set; }
        [DataMember(Order = 16)] public string ParamDepth { get; set; }

        // Behaviour
        [DataMember(Order = 20)] public bool RoundSleeveForRoundMep { get; set; }
        [DataMember(Order = 21)] public double MinMepSizeIn { get; set; }
        [DataMember(Order = 22)] public double ExtraDepthIn { get; set; }
        [DataMember(Order = 23)] public double MaxSkewDeg { get; set; }
        [DataMember(Order = 24)] public double DuplicateToleranceIn { get; set; }
        [DataMember(Order = 25)] public bool CorrectForSkew { get; set; }

        /// <summary>
        /// A size less than this much over a rounding step rounds down (inches). Fabrication outside sizes include
        /// the sheet-metal gauge (18x14 is about 18.05x14.05); 1/8" keeps them on the same sleeve as design duct.
        /// </summary>
        [DataMember(Order = 26)] public double RoundingToleranceIn { get; set; }

        /// <summary>Clash report / detection: keep only crossings near square to the wall.</summary>
        [DataMember(Order = 27)] public bool PerpendicularOnly { get; set; }
        [DataMember(Order = 28)] public double PerpendicularToleranceDeg { get; set; }

        // Last-used dialog choices
        [DataMember(Order = 30)] public bool UseDucts { get; set; }
        [DataMember(Order = 31)] public bool UsePipes { get; set; }
        [DataMember(Order = 32)] public bool UseCableTrays { get; set; }
        [DataMember(Order = 33)] public bool UseConduits { get; set; }
        [DataMember(Order = 34)] public int ScopeIndex { get; set; }

        /// <summary>Catch-all category for walls no keyword matches (curtain walls are always skipped).</summary>
        public const string OtherCategory = "Other";

        public static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WallPenetration");

        /// <summary>Set WALLPENETRATION_SETTINGS to share one rules file across a team (e.g. a network path).</summary>
        public static string FilePath
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("WALLPENETRATION_SETTINGS");
                return string.IsNullOrWhiteSpace(env) ? Path.Combine(Folder, "settings.json") : env;
            }
        }

        public static SleeveSettings CreateDefault()
        {
            var s = new SleeveSettings
            {
                RoundSleeveForRoundMep = true,
                CorrectForSkew = true,
                UseDucts = true,
                UsePipes = true,
                RoundingToleranceIn = 0.125,
                PerpendicularOnly = true,
                PerpendicularToleranceDeg = 5,
            };
            s.FillMissing();
            return s;
        }

        /// <summary>DataContract serialization skips constructors, so defaults are applied here.</summary>
        public void FillMissing()
        {
            if (WallCategories == null || WallCategories.Count == 0)
            {
                WallCategories = new List<WallCategoryRule>
                {
                    Cat("CMU", new[] { "CMU", "Masonry", "Block" }, new[] { "CMU", "Masonry", "Concrete Masonry" }),
                    Cat("Concrete", new[] { "Concrete", "Conc", "CIP", "Precast" }, new[] { "Concrete" }),
                    Cat("Shaft", new[] { "Shaft", "Shaftwall" }, new string[0]),
                    Cat("Stud", new[] { "Stud", "Gyp", "GWB", "Partition", "Mtl" }, new[] { "Gypsum", "Metal Stud", "Wood Stud" }),
                    Cat("Brick", new[] { "Brick" }, new[] { "Brick" }),
                    Cat(OtherCategory, new string[0], new string[0]),
                };
            }
            if (ClearanceRules == null || ClearanceRules.Count == 0)
            {
                ClearanceRules = new List<ClearanceRule>
                {
                    new ClearanceRule { WallCategory = "*",        FireRating = "*", RectClearanceIn = 1, RoundClearanceIn = 1, RoundUpIn = 1 },
                    new ClearanceRule { WallCategory = "Stud",     FireRating = "0", RectClearanceIn = 1, RoundClearanceIn = 1, RoundUpIn = 1 },
                    new ClearanceRule { WallCategory = "CMU",      FireRating = "*", RectClearanceIn = 1, RoundClearanceIn = 1, RoundUpIn = 1 },
                    new ClearanceRule { WallCategory = "Concrete", FireRating = "*", RectClearanceIn = 2, RoundClearanceIn = 2, RoundUpIn = 1 },
                    new ClearanceRule { WallCategory = "*",        FireRating = "1", RectClearanceIn = 2, RoundClearanceIn = 2, RoundUpIn = 1, Note = "1 hr firestop" },
                    new ClearanceRule { WallCategory = "*",        FireRating = "2", RectClearanceIn = 2, RoundClearanceIn = 2, RoundUpIn = 1, Note = "2 hr firestop" },
                };
            }
            if (StandardRoundSizesIn == null || StandardRoundSizesIn.Count == 0)
                StandardRoundSizesIn = new List<double> { 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24, 26, 28, 30, 32, 36 };

            if (string.IsNullOrWhiteSpace(RectFamilyName)) RectFamilyName = "WS_Sleeve_Rect";
            if (string.IsNullOrWhiteSpace(RoundFamilyName)) RoundFamilyName = "WS_Sleeve_Round";
            if (string.IsNullOrWhiteSpace(FamilyFolder)) FamilyFolder = Path.Combine(Folder, "Families");
            if (string.IsNullOrWhiteSpace(ParamWidth)) ParamWidth = "Sleeve Width";
            if (string.IsNullOrWhiteSpace(ParamHeight)) ParamHeight = "Sleeve Height";
            if (string.IsNullOrWhiteSpace(ParamDiameter)) ParamDiameter = "Sleeve Diameter";
            if (string.IsNullOrWhiteSpace(ParamDepth)) ParamDepth = "Sleeve Depth";

            if (SchemaVersion < 1)
            {
                // First load of a file written before these fields existed.
                RoundSleeveForRoundMep = true;
                CorrectForSkew = true;
                UseDucts = true;
                UsePipes = true;
                SchemaVersion = 1;
            }
            if (SchemaVersion < 2)
            {
                // Fields added in schema 2.
                RoundingToleranceIn = 0.125;
                PerpendicularOnly = true;
                PerpendicularToleranceDeg = 5;
                if (!WallCategories.Exists(c => c != null && string.Equals(c.Name, OtherCategory, StringComparison.OrdinalIgnoreCase)))
                    WallCategories.Add(Cat(OtherCategory, new string[0], new string[0]));
                SchemaVersion = 2;
            }
            if (PerpendicularToleranceDeg <= 0) PerpendicularToleranceDeg = 5;
            if (MaxSkewDeg <= 0) MaxSkewDeg = 60;
            if (DuplicateToleranceIn <= 0) DuplicateToleranceIn = 2;
        }

        private static WallCategoryRule Cat(string name, string[] keys, string[] mats) =>
            new WallCategoryRule { Name = name, Enabled = true, TypeNameKeywords = new List<string>(keys), MaterialKeywords = new List<string>(mats) };

        // ---------- load / save ----------

        public static SleeveSettings Load()
        {
            try
            {
                var path = FilePath;
                if (File.Exists(path))
                {
                    using (var fs = File.OpenRead(path))
                    {
                        var ser = new DataContractJsonSerializer(typeof(SleeveSettings));
                        var s = (SleeveSettings)ser.ReadObject(fs);
                        s.FillMissing();
                        return s;
                    }
                }
            }
            catch
            {
                // A broken file falls back to defaults; Save() will overwrite it only when the user saves.
            }

            return CreateDefault();
        }

        public void Save()
        {
            var path = FilePath;
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using (var fs = File.Create(path))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, true, true, "  "))
            {
                var ser = new DataContractJsonSerializer(typeof(SleeveSettings));
                ser.WriteObject(writer, this);
                writer.Flush();
            }
        }
    }
}
