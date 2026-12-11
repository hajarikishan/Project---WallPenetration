using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WallPenetration.Settings;

namespace WallPenetration.Core
{
    /// <summary>Sleeve size result, in inches.</summary>
    public class SleeveSize
    {
        public bool IsRound;
        public double WidthIn;     // rectangular: along the wall
        public double HeightIn;    // rectangular: vertical
        public double DiameterIn;  // round
        public double ClearanceIn;
        public ClearanceRule Rule;

        public string Text => IsRound
            ? "Ø" + SleeveSizer.Fmt(DiameterIn) + "\""
            : SleeveSizer.Fmt(WidthIn) + "\"x" + SleeveSizer.Fmt(HeightIn) + "\"";
    }

    /// <summary>
    /// Pure sizing logic (no Revit API), so it can be unit tested.
    /// Sleeve = MEP size + 2 x insulation + clearance, then rounded up.
    /// Example: 18x14 duct + 1" insulation = 20x16, + 1" clearance = 21x17.
    /// </summary>
    public static class SleeveSizer
    {
        /// <summary>Most specific rule wins: category+rating, category+any, any+rating, any+any.</summary>
        public static ClearanceRule FindRule(IEnumerable<ClearanceRule> rules, string wallCategory, int fireRatingHours)
        {
            ClearanceRule best = null;
            int bestScore = -1;
            string rating = fireRatingHours.ToString(CultureInfo.InvariantCulture);

            foreach (var r in rules ?? Enumerable.Empty<ClearanceRule>())
            {
                if (r == null) continue;
                bool anyCat = IsAny(r.WallCategory);
                bool anyRating = IsAny(r.FireRating);
                bool catOk = anyCat || string.Equals(r.WallCategory.Trim(), wallCategory ?? "", StringComparison.OrdinalIgnoreCase);
                bool ratingOk = anyRating || string.Equals(r.FireRating.Trim(), rating, StringComparison.OrdinalIgnoreCase);
                if (!catOk || !ratingOk) continue;

                // A fire-rating match outranks a category match: rated walls need their firestop clearance.
                int score = (anyRating ? 0 : 2) + (anyCat ? 0 : 1);
                if (score > bestScore)
                {
                    best = r;
                    bestScore = score;
                }
            }
            return best ?? new ClearanceRule();
        }

        private static bool IsAny(string s) => string.IsNullOrWhiteSpace(s) || s.Trim() == "*";

        /// <param name="mepWidthIn">Rectangular MEP width along the wall (inches).</param>
        /// <param name="mepHeightIn">Rectangular MEP height (inches).</param>
        /// <param name="mepDiameterIn">Round MEP outside diameter (inches).</param>
        /// <param name="insulationIn">Insulation thickness, one side (inches).</param>
        /// <param name="cosHorizontal">Cosine of the plan angle between MEP and wall normal (1 = square).</param>
        /// <param name="cosVertical">Cosine of the MEP slope (1 = level).</param>
        public static SleeveSize Compute(bool mepIsRound, double mepWidthIn, double mepHeightIn, double mepDiameterIn,
            double insulationIn, ClearanceRule rule, SleeveSettings settings, double cosHorizontal = 1, double cosVertical = 1)
        {
            if (rule == null) rule = new ClearanceRule();
            double ins = Math.Max(0, insulationIn);
            double cosH = settings.CorrectForSkew ? ClampCos(cosHorizontal) : 1;
            double cosV = settings.CorrectForSkew ? ClampCos(cosVertical) : 1;

            if (mepIsRound && settings.RoundSleeveForRoundMep)
            {
                double od = mepDiameterIn + 2 * ins;
                od /= Math.Min(cosH, cosV); // a skewed pipe cuts a longer ellipse
                double need = od + rule.RoundClearanceIn;
                return new SleeveSize
                {
                    IsRound = true,
                    DiameterIn = NextStandard(need, settings.StandardRoundSizesIn, settings.RoundingToleranceIn),
                    ClearanceIn = rule.RoundClearanceIn,
                    Rule = rule,
                };
            }

            double w = mepIsRound ? mepDiameterIn : mepWidthIn;
            double h = mepIsRound ? mepDiameterIn : mepHeightIn;
            w = (w + 2 * ins) / cosH;
            h = (h + 2 * ins) / cosV;
            return new SleeveSize
            {
                IsRound = false,
                WidthIn = RoundUp(w + rule.RectClearanceIn, rule.RoundUpIn, settings.RoundingToleranceIn),
                HeightIn = RoundUp(h + rule.RectClearanceIn, rule.RoundUpIn, settings.RoundingToleranceIn),
                ClearanceIn = rule.RectClearanceIn,
                Rule = rule,
            };
        }

        private static double ClampCos(double c)
        {
            c = Math.Abs(c);
            if (c > 1) c = 1;
            if (c < 0.1) c = 0.1; // never blow up a near-parallel run; it is flagged separately
            return c;
        }

        /// <param name="tolerance">A value at most this far above a step rounds down to that step.</param>
        public static double RoundUp(double value, double increment, double tolerance = 0)
        {
            if (increment <= 0) return Math.Round(value, 3);
            double tol = Math.Max(0, Math.Min(tolerance, increment / 2));
            return Math.Ceiling((value - tol) / increment - 1e-6) * increment;
        }

        public static double NextStandard(double value, IList<double> sizes, double tolerance = 0)
        {
            double tol = Math.Max(0, tolerance);
            if (sizes != null)
            {
                foreach (var s in sizes.OrderBy(x => x))
                    if (s >= value - tol - 1e-6) return s;
            }
            return RoundUp(value, 2.0, tol);
        }

        /// <summary>Parses "1 HR", "2-Hour", "60 min", "1", "" into whole hours (0 = unrated).</summary>
        public static int ParseFireRatingHours(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            var t = text.Trim().ToLowerInvariant();
            if (t.StartsWith("non") || t == "-" || t == "n/a" || t == "na") return 0;

            int i = 0;
            while (i < t.Length && !char.IsDigit(t[i]) && t[i] != '.') i++;
            int j = i;
            while (j < t.Length && (char.IsDigit(t[j]) || t[j] == '.')) j++;
            if (j <= i) return 0;

            if (!double.TryParse(t.Substring(i, j - i), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return 0;
            if (t.IndexOf("min", StringComparison.Ordinal) >= 0) n /= 60.0;
            return (int)Math.Ceiling(n - 1e-6);
        }

        public static string Fmt(double inches)
        {
            double r = Math.Round(inches * 8) / 8; // nearest 1/8"
            return r.ToString(Math.Abs(r - Math.Round(r)) < 1e-9 ? "0" : "0.###", CultureInfo.InvariantCulture);
        }
    }
}
