# Squeeze release with regression efficiency

A long-only volatility-compression strategy as a version 2 strategy document
(`strategy.json`). It does not trade breakouts in general: it only arms after
volatility has been compressed for several consecutive bars, and it only buys
the release of that compression when the surrounding trend is measurably
efficient — a clean drift rather than noise.

## Market and timeframe

- Instrument: `bx-market:v2/SIM/BTCUSDT` (simulated spot BTC/USDT)
- Input: 1-minute last-price bars, evaluated at each bar close
- Direction: long only, at most one open position

## The idea

A **squeeze** is Bollinger Bands (20 bars, 2 standard deviations) sitting
entirely inside a Keltner Channel (20 bars, 1.5 × ATR(10)): the upper
Bollinger Band below the upper Keltner band *and* the lower Bollinger Band
above the lower Keltner band. That is the classic compression signature —
realised dispersion has fallen below the average true range.

Compression alone says nothing about direction, and a release alone is often
just noise expanding. So the entry needs all four of these on the same bar:

1. **Expansion**: the close crosses above the upper Bollinger Band.
2. **Recent release**: the squeeze held for at least 5 consecutive bars, ended
   within the last 10 bars, and is no longer on. A breakout with no preceding
   compression, or one long after the compression ended, does not count.
3. **Efficient uptrend**: a 30-bar linear regression has positive slope and
   R² ≥ 0.3, so price has been drifting up in a reasonably straight line
   rather than chopping.
4. **Risk guards**: the post-loss cooldown (30 bars after a losing close) has
   expired, the day's realised loss is under 2% of the free balance, and no
   position is already open.

## Exit and risk

- **Sizing**: `riskPercent` — 0.5% of the balance risked against the stop
  distance, with a ceiling of 25% of the free balance as estimated notional.
  On 1-minute bars the ATR stop is close, so the ceiling is the binding
  constraint in practice; it is there precisely so a near stop cannot stake
  the account.
- **Stop**: 1.5 × ATR(14) below the fill.
- **Target**: 2R (twice the entry-to-stop distance).
- **Trail**: once the trade is 1R in profit, the stop trails 1.5 × ATR behind
  the close and never loosens.
- **Time stop**: 240 bars (4 hours). A release that has not worked by then is
  closed rather than held.
- **Guards**: 30-bar cooldown after a losing close, 2% daily realised-loss
  limit (UTC day), one position maximum, entries only while flat.

All of the numbers above are document parameters with declared min/max ranges
in `strategy.json`; `backtest.json` uses the defaults with no overrides.

## Reproduce the run

Engine commit: `0cc833dadc17d5e616a2109f1c7f184541184ab8`.

The data is the repository's own synthetic sample catalog — no download, no
subscription, nothing to redistribute. `write-sample-catalog` writes the SIM
BTCUSDT instrument (maker/taker fee 0.001 each) and deterministic random-walk
minute bars from `TestData.RandomWalkBars` with its default seed **7**, start
price 50,000 USDT, starting 2025-01-01T00:00:00Z. This run uses 10,000 bars
(2025-01-01T00:01Z to 2025-01-07T22:40Z). Note the generator's drift term is
`(random − 0.48) × price × 0.002`, so the series drifts upward on average;
treat the result as a reproducibility check, not evidence of an edge.

From the repository root:

```sh
dotnet run --project examples/Bytex.Examples -- write-sample-catalog ./catalog 10000
dotnet run --project src/Bytex.Cli -- documents validate --document examples/community/putra2230-squeeze-efficiency/strategy.json --catalog ./catalog
dotnet run --project src/Bytex.Cli -- backtest --config examples/community/putra2230-squeeze-efficiency/backtest.json --output ./reports
```

The validator reports `valid (0 warnings)`. The backtest writes
`reports/putra2230-squeeze-efficiency/result.json`; the submitted
`result.json` is that file. (`./catalog` and `./reports` are generated
locally and are not part of the submission.) Starting balance is
100,000 USDT with no starting BTC; fees and fills are the simulated venue's
defaults for the sample instrument.

## Reported figures (USDT unless stated)

| Figure | Value |
| --- | --- |
| Bars / iterations | 10,000 |
| Orders | 117 |
| Fills (`fills.csv` rows in the report) | 105 |
| Positions | 39 (38 closed, 1 still open at the end) |
| Win rate (closed) | 28.9% (11 winners, 27 losers) |
| Starting balance | 100,000 USDT |
| Ending USDT balance | 73,815.86761554 USDT, plus 0.356308 BTC still held |
| Total PnL | −1,537.36380826 USDT (−1.54%) |
| Realised / unrealised PnL | −1,558.80998678 / +21.44617852 USDT |
| Commissions | 1,912.54838466 USDT |
| Max drawdown | 1,689.0163379 USDT (1.69%) |
| Profit factor | 0.30 |

The ending USDT balance is not the account value on its own: the last
position was still open, so 0.356308 BTC sits beside it. Account value is
starting balance plus total PnL: 98,462.63619174 USDT equivalent.

## Honest assessment

This loses money on the sample data, and it loses despite the generator's
upward drift. Commissions (1,912.55 USDT) exceed the gross loss: 39 positions
averaging about 16 minutes each, sized at the 25%-of-balance ceiling, pay
roughly 49 USDT of fees per round trip against a 1.5 × ATR(14) stop that sits
inside 1-minute noise. Buying the close that crosses the upper band also buys
a local extreme, and on a random walk that mean-reverts more often than it
continues; the 2R target is reached rarely (average winner 60.73 USDT,
average loser −81.56 USDT).

The shipped parameter defaults were chosen before the run and were not fitted
to this dataset. Two slower parameterisations were probed afterwards on the
same data and also lost (band period 40 / trend 90: 10 positions, −0.77%;
band period 60 / trend 120: 3 positions, −0.25%), so the defaults were kept
as designed rather than swapped for the least-bad variant. Anyone taking this
further should test on real data, on a timeframe where an ATR stop is not
inside the noise, and against the fee drag first.

Rerunning the exact commands above reproduces every figure in the table; the
only fields that change between runs are the run timestamps and elapsed time
in `result.json`.
