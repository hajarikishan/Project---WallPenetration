using System;
using WallPenetration.Core;
using WallPenetration.Settings;
using Xunit;

public class SleeveSizerTests
{
    private static readonly SleeveSettings S = SleeveSettings.CreateDefault();

    [Fact]
    public void Example_18x14_duct_with_1in_insulation_gives_21x17()
    {
        var rule = new ClearanceRule { RectClearanceIn = 1, RoundUpIn = 1 };
        var size = SleeveSizer.Compute(false, 18, 14, 0, 1, rule, S);
        Assert.False(size.IsRound);
        Assert.Equal(21, size.WidthIn, 6);
        Assert.Equal(17, size.HeightIn, 6);
        Assert.Equal("21\"x17\"", size.Text);
    }

    [Fact]
    public void Fabrication_gauge_stays_within_rounding_tolerance()
    {
        // Fab 18x14 with 24 ga sheet metal is about 18.048 x 14.048 outside.
        var rule = new ClearanceRule { RectClearanceIn = 1, RoundUpIn = 1 };
        var size = SleeveSizer.Compute(false, 18.048, 14.048, 0, 1, rule, S);
        Assert.Equal(21, size.WidthIn, 6);
        Assert.Equal(17, size.HeightIn, 6);

        var strict = SleeveSettings.CreateDefault();
        strict.RoundingToleranceIn = 0;
        var strictSize = SleeveSizer.Compute(false, 18.048, 14.048, 0, 1, rule, strict);
        Assert.Equal(22, strictSize.WidthIn, 6);
        Assert.Equal(18, strictSize.HeightIn, 6);
    }

    [Fact]
    public void Default_categories_include_catch_all_other()
    {
        Assert.Contains(SleeveSettings.CreateDefault().WallCategories, c => c.Name == SleeveSettings.OtherCategory);
    }

    [Fact]
    public void Rect_rounds_up_to_increment()
    {
        var rule = new ClearanceRule { RectClearanceIn = 1, RoundUpIn = 2 };
        var size = SleeveSizer.Compute(false, 18, 14, 0, 1, rule, S); // 21x17 -> 22x18
        Assert.Equal(22, size.WidthIn, 6);
        Assert.Equal(18, size.HeightIn, 6);
    }

    [Fact]
    public void Round_pipe_picks_next_standard_size()
    {
        var rule = new ClearanceRule { RoundClearanceIn = 1 };
        // 4" pipe OD 4.5 + 2 x 1" insulation = 6.5, + 1 = 7.5 -> 8
        var size = SleeveSizer.Compute(true, 0, 0, 4.5, 1, rule, S);
        Assert.True(size.IsRound);
        Assert.Equal(8, size.DiameterIn, 6);
    }

    [Fact]
    public void Skewed_crossing_enlarges_width_only()
    {
        var rule = new ClearanceRule { RectClearanceIn = 1, RoundUpIn = 1 };
        double cos45 = Math.Cos(Math.PI / 4);
        var size = SleeveSizer.Compute(false, 18, 14, 0, 1, rule, S, cos45, 1); // 20/0.707 = 28.3 + 1 -> 30
        Assert.Equal(30, size.WidthIn, 6);
        Assert.Equal(17, size.HeightIn, 6);
    }

    [Fact]
    public void Most_specific_rule_wins_and_fire_rating_beats_category()
    {
        var rules = SleeveSettings.CreateDefault().ClearanceRules;
        Assert.Equal(1, SleeveSizer.FindRule(rules, "Stud", 0).RectClearanceIn);
        Assert.Equal(2, SleeveSizer.FindRule(rules, "Stud", 2).RectClearanceIn);
        Assert.Equal(2, SleeveSizer.FindRule(rules, "Concrete", 0).RectClearanceIn);
        Assert.Equal(1, SleeveSizer.FindRule(rules, "Brick", 0).RectClearanceIn); // falls back to * / *
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("None", 0)]
    [InlineData("1 HR", 1)]
    [InlineData("2-Hour", 2)]
    [InlineData("2 hr", 2)]
    [InlineData("60 min", 1)]
    [InlineData("90 Min", 2)]
    [InlineData("3", 3)]
    public void Parses_fire_ratings(string text, int hours)
    {
        Assert.Equal(hours, SleeveSizer.ParseFireRatingHours(text));
    }

    [Fact]
    public void Settings_round_trip_through_json()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ws_test_" + Guid.NewGuid() + ".json");
        Environment.SetEnvironmentVariable("WALLPENETRATION_SETTINGS", path);
        try
        {
            var s = SleeveSettings.CreateDefault();
            s.ClearanceRules[0].RectClearanceIn = 1.5;
            s.UseCableTrays = true;
            s.Save();
            var loaded = SleeveSettings.Load();
            Assert.Equal(1.5, loaded.ClearanceRules[0].RectClearanceIn);
            Assert.True(loaded.UseCableTrays);
            Assert.True(loaded.UseDucts);
            Assert.Equal(s.WallCategories.Count, loaded.WallCategories.Count);
            Assert.Contains("CMU", loaded.WallCategories[0].TypeNameKeywords);
        }
        finally
        {
            Environment.SetEnvironmentVariable("WALLPENETRATION_SETTINGS", null);
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
    }
}
