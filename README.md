# Event Ledger

A two-service system that ingests financial transaction events, tolerates out-of-order and duplicate delivery, and stays operable when its downstream dependency is unhealthy.

## Architecture

```
Client ──HTTP──▶ Event Gateway (public) ──REST──▶ Account Service (internal)
                  in-memory DB                      in-memory DB
```

- **Event Gateway** (`src/EventGateway`) is the public entry point. It validates incoming events, enforces idempotency, stores every event it receives (regardless of whether the downstream call succeeds), and forwards valid transactions to the Account Service. It never shares a database or process with the Account Service.
- **Account Service** (`src/AccountService`) owns account state. It applies transactions, is idempotent on `eventId` itself (so a Gateway retry can never double-apply a transaction), and computes balances as a pure sum over its transaction history — which makes balance correctness independent of arrival order by construction.

Both services are ASP.NET Core minimal-API apps (.NET 10) with their own EF Core **InMemory** database — no shared state, no shared process.

## Design decisions worth knowing about

- **Idempotency**: both services key on `eventId` with a unique index, and check-before-insert with a fallback catch on `DbUpdateException` for races. A duplicate submission returns the original record (`200 OK`, `isDuplicate: true`) rather than erroring or reprocessing.
- **Out-of-order tolerance**: `GET /events?account=` sorts by `eventTimestamp`, not arrival/insertion order. Balance is `sum(CREDIT) - sum(DEBIT)` over all applied transactions — a commutative sum, so it's correct regardless of the order transactions arrive in.
- **Resiliency pattern — Circuit Breaker** (chosen over retry): the Gateway's calls to the Account Service go through a Polly pipeline (`Microsoft.Extensions.Http.Resilience`) with a 2-second timeout and a circuit breaker (opens after ≥4 requests with a ≥50% failure rate in a 10s window; stays open 15s). I deliberately left out automatic retries: retrying a financial transaction call risks amplifying load on an already-struggling dependency, and while idempotency makes retries *safe*, it doesn't make them *free* — a breaker that fails fast protects the Gateway's own latency and the Account Service's recovery time better than a retry loop would. Note: the circuit breaker must be the **outer** strategy wrapping the timeout (not the other way around) — otherwise it only ever observes a raw cancellation instead of the `TimeoutRejectedException` it needs to count as a failure. Got this wrong on the first pass; it's called out in `Program.cs` and verified by `CircuitBreakerOpensAfterRepeatedFailuresAndRejectsFast`.
- **Graceful degradation**: when the Account Service is down, `POST /events` still stores the event locally (status `Failed`) and returns `503`. `GET /events/{id}`, `GET /events?account=`, and `/health` never depend on the Account Service and keep working.
- **Tracing**: OpenTelemetry (`AddAspNetCoreInstrumentation` + `AddHttpClientInstrumentation`) generates and propagates a W3C `traceparent` header automatically via .NET's built-in HTTP instrumentation — no manual header plumbing. Both services enrich their Serilog JSON logs with the active `TraceId`/`SpanId`, so a single client request is traceable end-to-end across both services' logs.
- **Metrics**: each service exposes a custom counter and latency histogram (business-level: transactions/events by outcome) via `System.Diagnostics.Metrics`, scraped at `GET /metrics` in Prometheus format.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download) (developed against `10.0.301`)
- Docker + Docker Compose, if running via container (optional — see manual instructions below)

## Running locally (manual, no Docker)

From the repo root:

```bash
# Terminal 1 — Account Service
dotnet run --project src/AccountService --urls http://localhost:5551

# Terminal 2 — Event Gateway
dotnet run --project src/EventGateway --urls http://localhost:5552
```

The Gateway's `appsettings.json` already points `AccountService:BaseUrl` at `http://localhost:5551`, so no extra config is needed for local runs.

Verify both are up:

```bash
curl http://localhost:5551/health
curl http://localhost:5552/health
```

## Running via Docker Compose

```bash
docker compose up --build
```

This builds both services (multi-stage Dockerfiles) and starts them with the Gateway waiting on the Account Service's health check. Ports match the manual setup: Account Service on `5551`, Gateway on `5552`.

> **Note:** Docker wasn't available in the environment this was built in, so the Compose setup has been reviewed carefully but not build-verified end-to-end. If it doesn't come up cleanly, the manual instructions above are the fallback.

## Trying it out

```bash
# Submit an event
curl -X POST http://localhost:5552/events \
  -H "Content-Type: application/json" \
  -d '{"eventId":"evt-001","accountId":"acct-123","type":"CREDIT","amount":150.00,"currency":"USD","eventTimestamp":"2026-05-15T14:02:11Z"}'

# Same eventId again — idempotent, returns the original with 200 instead of 201
curl -X POST http://localhost:5552/events -H "Content-Type: application/json" -d '{...same body...}'

# List an account's events, chronologically
curl "http://localhost:5552/events?account=acct-123"

# Balance (proxied through the Gateway)
curl http://localhost:5552/accounts/acct-123/balance

# Metrics (Prometheus format)
curl http://localhost:5551/metrics
curl http://localhost:5552/metrics
```

## Running the tests

```bash
dotnet test
```

27 tests across two projects:

- **`tests/AccountService.Tests`** (10): balance math (credit/debit, net, order-independence), idempotency, validation, 404s, account details, health.
- **`tests/EventGateway.Tests`** (17): validation/idempotency/chronological-ordering against a faked Account Service; resiliency behavior with the Account Service simulated as down (graceful degradation, circuit breaker actually tripping open); ambient trace context at the outbound call boundary; and a full integration suite that wires a real Gateway to a real Account Service in-process (via `TestServer`, not mocks) to prove the end-to-end flow, including out-of-order and duplicate handling against the real downstream service.

Each service's own DB is isolated per test (a fresh EF Core InMemory database per test factory instance) so tests don't leak state into each other.

