# Run log: sandbox-okx-ema-cross.json

Recorded 2026-12-24 00:19 WIB (2026-12-23 17:19 UTC), against commit
`0cc833d` ("Document hackathon claims, eligibility and track awards") plus
this config, on .NET 10.0.405. No credentials were set or used: the OKX data
client reads public endpoints only, and execution is the simulated SANDBOX
venue.

## Command

```bash
dotnet build examples/Bytex.Examples
mkdir -p /tmp/bytex-plugins/examples
cp examples/Bytex.Examples/bin/Debug/net10.0/Bytex.Examples.dll /tmp/bytex-plugins/examples/
timeout -s INT 90 dotnet src/Bytex.Cli/bin/Debug/net10.0/bytex.dll \
  --plugins /tmp/bytex-plugins run \
  --config examples/configs/sandbox-okx-ema-cross.json
```

## What happened

The configuration loaded, both clients and the strategy registered, and the
node started. It then failed to open the OKX public websocket and stopped
after the 30-second connect timeout (exit code 1):

```text
17:18:52.202 info: Bytex.Core.Engines.MarketDataService[0] Registered data client OKX
17:18:52.291 info: Bytex.Core.Engines.OrderCoordinator[0] Registered execution client OKX-SANDBOX for OKX
17:18:52.430 info: Bytex.Core.Trading.ModuleHost[0] Registered strategy EmaCross-001
17:18:52.431 info: Bytex.Live.TradingNode[0] Starting trading node SANDBOX-001 (Sandbox)
17:19:22.476 fail: Bytex.Live.TradingNode[0] Trading node SANDBOX-001 failed to start; disconnecting what had connected
System.Threading.Tasks.TaskCanceledException: A task was canceled.
   at Bytex.Live.Network.WebSocketClient.OpenSocketAsync(...) WebSocketClient.cs:line 122
   at Bytex.Adapters.Okx.OkxDataClient.ConnectAsync(...) OkxDataClient.cs:line 112
   at Bytex.Live.TradingNode.StartAsync(...) TradingNode.cs:line 557
```

So no instrument was loaded, no quote or bar arrived, and no simulated order
was placed in this run. This log does not claim otherwise.

## Why: the environment, measured

The machine this was recorded on reaches the internet only through an HTTP
proxy (`https_proxy` is set). Two probes separate the config from the
environment:

- OKX public REST through the proxy answers, and confirms the instrument in
  the config exists as spelled:
  `GET https://www.okx.com/api/v5/public/instruments?instType=SPOT&instId=BTC-USDT`
  returned HTTP 200 with `"code":"0"` and a `BTC-USDT` spot record
  (`baseCcy: BTC`) in 0.89 s.
- A websocket upgrade to `https://ws.okx.com:8443/ws/v5/public` through the
  same proxy timed out after 15 s with 0 bytes received.

`WebSocketClient.OpenSocketAsync` creates a bare `ClientWebSocket` and sets
no proxy, so the data client dials `wss://ws.okx.com:8443` directly, which a
proxy-only network does not let through. On a machine with direct egress
this step is the one to re-run; everything before it — config load, factory
resolution for `OKX` and `SANDBOX`, strategy registration, node start — is
shown working above.

## Config validation

`tests/Bytex.Cli.Tests/ShippedExampleTests.cs` loads every shipped example
through the same call the CLI makes, and this file is picked up by it
automatically. It could not be executed on the recording machine: vstest
failed to connect to its test host (loopback) at both the default 90-second
and a raised 300-second `VSTEST_CONNECTION_TIMEOUT`, aborting before any
test ran. The build itself succeeded (`Bytex.Cli.Tests` and
`Bytex.Examples` both compiled with 0 errors), and the node run above is the
stronger check that the file deserialises and its factories resolve.
