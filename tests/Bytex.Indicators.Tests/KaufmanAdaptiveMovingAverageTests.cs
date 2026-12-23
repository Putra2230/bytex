using Bytex.Core.Model;
using Bytex.Indicators.Tests.Support;

namespace Bytex.Indicators.Tests;

// KAMA (Kaufman): ER = |P_t - P_{t-period}| / sum of |P_{t-i} - P_{t-i-1}| over the period
// (0 when nothing moved), SC = [ER * (fastSC - slowSC) + slowSC]^2 with
// fastSC = 2 / (fastPeriod + 1) and slowSC = 2 / (slowPeriod + 1), and
// KAMA_t = KAMA_{t-1} + SC * (P_t - KAMA_{t-1}), seeded with the first price.
// The hand tables use fastPeriod 1 and slowPeriod 3, so fastSC = 1, slowSC = 1/2 and
// SC = ((ER + 1) / 2)^2, which keeps every expected value a short fraction.
public class KaufmanAdaptiveMovingAverageTests
{
    [Fact]
    public void Values_match_a_hand_computed_table()
    {
        // period 2, prices 10, 12, 11, 13.
        // After 10 and 12 the seed still holds: one move is not a full efficiency ratio.
        // At 11: ER = |11 - 10| / (|12 - 10| + |11 - 12|) = 1/3, SC = (2/3)^2 = 4/9,
        //        KAMA = 10 + 4/9 * (11 - 10) = 94/9.
        // At 13: ER = |13 - 12| / (|11 - 12| + |13 - 11|) = 1/3, SC = 4/9,
        //        KAMA = 94/9 + 4/9 * (13 - 94/9) = 938/81.
        KaufmanAdaptiveMovingAverage kama = new(period: 2, fastPeriod: 1, slowPeriod: 3);

        kama.UpdateRaw(10m);
        kama.UpdateRaw(12m);
        Assert.False(kama.IsInitialized);
        Assert.Equal(10m, kama.Value);
        Assert.Equal(0m, kama.EfficiencyRatio);
        Assert.Equal(0m, kama.SmoothingConstant);

        kama.UpdateRaw(11m);
        Assert.True(kama.IsInitialized);
        Check.Close(1m / 3m, kama.EfficiencyRatio);
        Check.Close(4m / 9m, kama.SmoothingConstant);
        Check.Close(94m / 9m, kama.Value);

        kama.UpdateRaw(13m);
        Check.Close(1m / 3m, kama.EfficiencyRatio);
        Check.Close(4m / 9m, kama.SmoothingConstant);
        Check.Close(938m / 81m, kama.Value);
    }

    [Fact]
    public void A_constant_series_has_no_efficiency_and_never_moves()
    {
        // Nothing moved, so the denominator is 0 and ER is defined as 0; the slow
        // constant applies, SC = (1/2)^2 = 1/4, and the seed is the price itself.
        KaufmanAdaptiveMovingAverage kama = new(period: 3, fastPeriod: 1, slowPeriod: 3);

        for (int i = 0; i < 5; i++)
        {
            kama.UpdateRaw(7m);
        }

        Assert.True(kama.IsInitialized);
        Assert.Equal(0m, kama.EfficiencyRatio);
        Assert.Equal(0.25m, kama.SmoothingConstant);
        Assert.Equal(7m, kama.Value);
    }

    [Theory]
    [InlineData(10, 11, 12, 13, 14)]
    [InlineData(14, 13, 12, 11, 10)]
    public void A_straight_trend_is_fully_efficient_and_followed_at_the_fast_constant(int first, int second, int third, int fourth, int fifth)
    {
        // Every move went one way, so ER = 1 and SC = fastSC^2 = 1: the average lands
        // on the price at the first full window and tracks it from there.
        KaufmanAdaptiveMovingAverage kama = new(period: 3, fastPeriod: 1, slowPeriod: 3);

        foreach (int price in new[] { first, second, third })
        {
            kama.UpdateRaw(price);
        }

        Assert.False(kama.IsInitialized);

        kama.UpdateRaw(fourth);
        Assert.True(kama.IsInitialized);
        Assert.Equal(1m, kama.EfficiencyRatio);
        Assert.Equal(1m, kama.SmoothingConstant);
        Assert.Equal(fourth, kama.Value);

        kama.UpdateRaw(fifth);
        Assert.Equal(1m, kama.EfficiencyRatio);
        Assert.Equal(fifth, kama.Value);
    }

    [Fact]
    public void Alternating_noise_is_inefficient_and_smoothed_at_the_slow_constant()
    {
        // period 4, prices 10, 12, 10, 12, 10, 12, 10: the net move over any four
        // bars is 0 while the path travelled is 8, so ER = 0 and SC = 1/4 throughout.
        // KAMA: 10 + 1/4 * (10 - 10) = 10, then 10 + 1/4 * (12 - 10) = 10.5,
        // then 10.5 + 1/4 * (10 - 10.5) = 10.375 - a swing of 2 in price moves it by 0.5.
        KaufmanAdaptiveMovingAverage kama = new(period: 4, fastPeriod: 1, slowPeriod: 3);

        foreach (decimal price in new[] { 10m, 12m, 10m, 12m, 10m })
        {
            kama.UpdateRaw(price);
        }

        Assert.True(kama.IsInitialized);
        Assert.Equal(0m, kama.EfficiencyRatio);
        Assert.Equal(0.25m, kama.SmoothingConstant);
        Assert.Equal(10m, kama.Value);

        kama.UpdateRaw(12m);
        Assert.Equal(0m, kama.EfficiencyRatio);
        Assert.Equal(10.5m, kama.Value);

        kama.UpdateRaw(10m);
        Assert.Equal(10.375m, kama.Value);
    }

    [Fact]
    public void A_period_of_one_measures_the_single_move()
    {
        KaufmanAdaptiveMovingAverage kama = new(period: 1, fastPeriod: 1, slowPeriod: 3);

        kama.UpdateRaw(10m);
        Assert.False(kama.IsInitialized);

        kama.UpdateRaw(13m);
        Assert.True(kama.IsInitialized);
        Assert.Equal(1m, kama.EfficiencyRatio);
        Assert.Equal(13m, kama.Value);

        kama.UpdateRaw(13m);
        Assert.Equal(0m, kama.EfficiencyRatio);
        Assert.Equal(0.25m, kama.SmoothingConstant);
        Assert.Equal(13m, kama.Value);
    }

    [Theory]
    [InlineData(10, 2, 30)]
    [InlineData(5, 2, 10)]
    [InlineData(3, 1, 3)]
    [InlineData(1, 2, 30)]
    public void It_matches_the_reference_calculation_bar_for_bar(int period, int fastPeriod, int slowPeriod)
    {
        decimal[] closes = Series.Closes;
        (decimal Value, decimal EfficiencyRatio, decimal SmoothingConstant)[] want = Reference(closes, period, fastPeriod, slowPeriod);
        KaufmanAdaptiveMovingAverage kama = new(period, fastPeriod, slowPeriod);

        for (int i = 0; i < closes.Length; i++)
        {
            kama.UpdateRaw(closes[i]);
            Assert.Equal(i >= period, kama.IsInitialized);
            Check.Close(want[i].Value, kama.Value, because: $"value at index {i}");
            Check.Close(want[i].EfficiencyRatio, kama.EfficiencyRatio, because: $"efficiency ratio at index {i}");
            Check.Close(want[i].SmoothingConstant, kama.SmoothingConstant, because: $"smoothing constant at index {i}");
        }
    }

    [Fact]
    public void It_is_initialized_once_period_plus_one_prices_have_arrived()
    {
        KaufmanAdaptiveMovingAverage kama = new();

        for (int i = 0; i < 10; i++)
        {
            kama.UpdateRaw(100m + i);
            Assert.True(kama.HasInputs);
            Assert.False(kama.IsInitialized, $"after {i + 1} inputs");
            Assert.Equal(100m, kama.Value);
        }

        kama.UpdateRaw(110m);

        Assert.True(kama.IsInitialized);
        Assert.Equal(11, kama.Count);
    }

    [Fact]
    public void Reset_clears_the_window_and_a_replay_reproduces_the_first_run()
    {
        decimal[] prices = [10m, 12m, 11m, 13m, 12m, 14m];
        KaufmanAdaptiveMovingAverage kama = new(period: 2, fastPeriod: 1, slowPeriod: 3);
        List<(decimal Value, decimal EfficiencyRatio, decimal SmoothingConstant)> first = [];
        foreach (decimal price in prices)
        {
            kama.UpdateRaw(price);
            first.Add((kama.Value, kama.EfficiencyRatio, kama.SmoothingConstant));
        }

        kama.Reset();

        Assert.False(kama.HasInputs);
        Assert.False(kama.IsInitialized);
        Assert.Equal(0m, kama.Value);
        Assert.Equal(0m, kama.EfficiencyRatio);
        Assert.Equal(0m, kama.SmoothingConstant);
        Assert.Equal(0, kama.Count);

        for (int i = 0; i < prices.Length; i++)
        {
            kama.UpdateRaw(prices[i]);
            Assert.Equal(first[i], (kama.Value, kama.EfficiencyRatio, kama.SmoothingConstant));
        }
    }

    [Theory]
    [InlineData(0, 2, 30, "period")]
    [InlineData(-1, 2, 30, "period")]
    [InlineData(10, 0, 30, "fastPeriod")]
    [InlineData(10, -2, 30, "fastPeriod")]
    [InlineData(10, 2, 2, "slowPeriod")]
    [InlineData(10, 5, 2, "slowPeriod")]
    [InlineData(10, 2, 0, "slowPeriod")]
    public void Periods_that_cannot_adapt_are_rejected_under_their_own_name(int period, int fastPeriod, int slowPeriod, string parameter)
    {
        ArgumentOutOfRangeException error = Assert.Throws<ArgumentOutOfRangeException>(
            () => new KaufmanAdaptiveMovingAverage(period, fastPeriod, slowPeriod));

        Assert.Equal(parameter, error.ParamName);
    }

    [Fact]
    public void The_factory_builds_it_by_name_with_the_conventional_defaults()
    {
        BuiltinIndicatorFactory factory = new();

        KaufmanAdaptiveMovingAverage kama = Assert.IsType<KaufmanAdaptiveMovingAverage>(
            factory.Create("KAMA", new Dictionary<string, string>()));

        Assert.Equal("KAMA(10)", kama.Name);
        Assert.Equal(10, kama.Period);
        Assert.Equal(2, kama.FastPeriod);
        Assert.Equal(30, kama.SlowPeriod);
        Assert.Equal(PriceType.Last, kama.PriceType);
    }

    [Fact]
    public void The_factory_passes_period_fast_slow_and_price_type_through()
    {
        BuiltinIndicatorFactory factory = new();
        Dictionary<string, string> parameters = new(StringComparer.Ordinal)
        {
            ["period"] = "5",
            ["fast"] = "3",
            ["slow"] = "20",
            ["priceType"] = "Mid",
        };

        KaufmanAdaptiveMovingAverage kama = Assert.IsType<KaufmanAdaptiveMovingAverage>(factory.Create("kama", parameters));

        Assert.Equal("KAMA(5)", kama.Name);
        Assert.Equal(5, kama.Period);
        Assert.Equal(3, kama.FastPeriod);
        Assert.Equal(20, kama.SlowPeriod);
        Assert.Equal(PriceType.Mid, kama.PriceType);
    }

    [Fact]
    public void The_factory_surfaces_the_constructor_validation()
    {
        BuiltinIndicatorFactory factory = new();
        Dictionary<string, string> parameters = new(StringComparer.Ordinal) { ["fast"] = "30", ["slow"] = "2" };

        Assert.Throws<ArgumentOutOfRangeException>(() => factory.Create("KAMA", parameters));
    }

    /// <summary>
    /// Kaufman's formula written out plainly over the whole series: the seed holds until the
    /// first full window, then each bar's ratio is measured from the prices themselves.
    /// </summary>
    private static (decimal Value, decimal EfficiencyRatio, decimal SmoothingConstant)[] Reference(
        IReadOnlyList<decimal> prices, int period, int fastPeriod, int slowPeriod)
    {
        decimal fastConstant = 2m / (fastPeriod + 1m);
        decimal slowConstant = 2m / (slowPeriod + 1m);
        (decimal, decimal, decimal)[] result = new (decimal, decimal, decimal)[prices.Count];
        decimal kama = prices[0];

        for (int i = 0; i < prices.Count; i++)
        {
            if (i < period)
            {
                result[i] = (kama, 0m, 0m);
                continue;
            }

            decimal volatility = 0m;
            for (int j = i - period + 1; j <= i; j++)
            {
                volatility += Math.Abs(prices[j] - prices[j - 1]);
            }

            decimal efficiencyRatio = volatility == 0m ? 0m : Math.Abs(prices[i] - prices[i - period]) / volatility;
            decimal scaled = efficiencyRatio * (fastConstant - slowConstant) + slowConstant;
            decimal smoothingConstant = scaled * scaled;
            kama += smoothingConstant * (prices[i] - kama);
            result[i] = (kama, efficiencyRatio, smoothingConstant);
        }

        return result;
    }
}
