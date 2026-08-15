# Carseer — Vehicle Explorer

Look up vehicle types and models by make and year, backed by NHTSA's public vPIC API.

Pick a make → enter a model year → pick a vehicle type → see the matching models, each step unlocking the
next. An ASP.NET Core API proxies three NHTSA endpoints (the browser never calls NHTSA directly), adding
Redis caching, retry/timeout handling, and consistent error responses. The frontend is Angular
(standalone components, signals, zoneless).

## Run it

**Prerequisites:** .NET 10 SDK · Node.js LTS + npm · Docker (for Redis and the container path)

### One command — API + UI on a single origin

```bash
docker compose up --build     # → http://localhost:8080
```

This is the full stack: the image builds the Angular app into `wwwroot` and serves it alongside the API,
and compose brings its own Redis. No separate frontend deployment, no CORS to configure.

Same result without Docker — `dotnet publish` builds the client and folds it into `wwwroot`
([`Carseer.Api.csproj`](src/Carseer.Api/Carseer.Api.csproj)):

```bash
dotnet publish src/Carseer.Api -c Release -o out
dotnet out/Carseer.Api.dll        # → http://localhost:5000
```

### Dev loop — two processes, hot reload on both sides

```bash
docker run -d --rm --name carseer-redis -p 6379:6379 redis:7-alpine   # once; leave running
dotnet run --project src/Carseer.Api                                  # API  → :5158
cd client && npm install && npm start                                 # UI   → :4200 (proxies /api)
```

Open http://localhost:4200. Redis is optional here — without it every request just falls through to
NHTSA uncached (see [Caching](#caching)).

## Environments

Development, Staging, and Production, switched the idiomatic way for each stack — `ASPNETCORE_ENVIRONMENT`
+ layered `appsettings.{Environment}.json` on the backend, Angular `fileReplacements` on the frontend.

> **You are on `dev` — this branch defaults to Development.** A bare `dotnet run`, `dotnet publish`,
> `docker build`, `docker compose up`, `ng serve`, or `ng build` here gives a Development backend and a
> development Angular bundle, with no flags. The `stage` and `prod` branches hold the same code with
> Staging / Production defaults. Every environment stays reachable from any branch via the explicit
> flags below.

|                        | Development                  | Staging                                    | Production                                  |
| ---------------------- | ---------------------------- | ------------------------------------------ | ------------------------------------------- |
| **Backend**            | `dotnet run` → :5158         | `dotnet run --launch-profile Staging` → :5159 | `--launch-profile Production` → :5160, or just deploy (default when unset) |
| **Backend config**     | `appsettings.Development.json` | `appsettings.Staging.json`               | `appsettings.json` (the base file *is* production) |
| **Swagger (`/swagger`)** | ✅                         | ✅ (useful for QA)                          | ❌ excluded entirely                        |
| **Rate limiting**      | ❌ off (dev loop untouched)   | ✅ on, production values                    | ✅ on                                       |
| **Frontend serve**     | `ng serve`                   | `ng serve --configuration staging`         | `ng serve --configuration production`       |
| **Frontend build**     | —                            | `npm run build:staging`                    | `ng build` (default)                        |
| **Unified publish**    | —                            | `dotnet publish -p:ClientBuildConfiguration=staging` | `dotnet publish` (default)        |
| **Frontend config**    | `environment.ts`             | `environment.staging.ts`                   | `environment.production.ts`                 |

Swagger is gated on `!IsProduction()` rather than `IsDevelopment()` specifically so Staging keeps it —
covered by [`SwaggerVisibilityTests`](tests/Carseer.Api.Tests/SwaggerVisibilityTests.cs).

### In Docker — two switches, easy to get wrong

The backend's `ASPNETCORE_ENVIRONMENT` is read at **container start**; the Angular environment is baked in
at **image build time**. So `docker run -e ASPNETCORE_ENVIRONMENT=Staging` flips the backend only and
silently leaves a Production frontend bundle in `wwwroot`. Set both together:

```bash
docker build --build-arg CLIENT_CONFIG=staging --build-arg ASPNET_ENV=Staging -t carseer:staging .
# or
CLIENT_CONFIG=staging ASPNETCORE_ENVIRONMENT=Staging docker compose up --build
```

`ASPNETCORE_ENVIRONMENT` stays overridable at run time on top of any image; the frontend bundle changes
only by rebuilding. Plain `docker run` brings no Redis — pass `-e Redis__ConnectionString=<host>:<port>`,
or use compose, which wires it automatically.

## Caching

Redis is the **only** application cache — no in-memory fallback layered on top.
`CachingNhtsaVehicleDataProvider` decorates `NhtsaApiClient` behind the same `INhtsaVehicleDataProvider`
interface Application already depends on, so nothing above Infrastructure knows Redis exists.

**Keys and TTLs** — namespaced under `carseer:nhtsa:` in case the instance is ever shared:

| Cached value              | Key                                                              | TTL |
| ------------------------- | ---------------------------------------------------------------- | --- |
| All makes                 | `carseer:nhtsa:makes`                                            | 24h |
| Vehicle types per make    | `carseer:nhtsa:types:{makeId}`                                   | 24h |
| Models per make/year/type | `carseer:nhtsa:models:{makeId}:{year}:{vehicleType, lowercased}` | 12h |

**Stampede protection** — a miss doesn't just call NHTSA; it first tries a Redis lock
(`SET carseer:nhtsa:lock:{key} … NX PX 10000`). The winner fetches and populates; everyone else polls the
*cache* (not NHTSA) until it's populated or a wait timeout elapses, falling back to a direct fetch only as
a last resort. The lock is released by a Lua script that checks the caller's token first, so a slow
requester can't delete a lock that already expired and was reacquired by someone else. This is genuinely
distributed, not a per-process semaphore — proven by racing two independent provider instances against the
same Redis in
[`CachingNhtsaVehicleDataProviderTests`](tests/Carseer.Infrastructure.Tests/CachingNhtsaVehicleDataProviderTests.cs).

**Bounded memory** — Redis runs with `maxmemory 64mb` / `allkeys-lru` and persistence off
(`--save "" --appendonly no`) in [`docker-compose.yml`](docker-compose.yml). Every cached value is
trivially re-fetchable from NHTSA, so eviction is fine and there's nothing worth the disk I/O or the risk
of restoring stale data after a restart. It's also internal-only — no `ports:` mapping, reachable just as
`redis:6379` on the compose network.

**Graceful fallback** — every Redis operation is wrapped so a `RedisException` degrades to "treat as a
miss" / "skip caching" with a logged warning. If Redis is down the app still serves correct data, just
uncached and unprotected until it's back.

**HTTP layer** — each action also sets `Cache-Control` on its 200 responses, matching its tier, so
browsers and intermediaries can skip the round trip entirely. Headers only: ASP.NET Core's
response-caching *middleware* is deliberately not enabled, since its backing store is in-memory and would
contradict "Redis is the only application cache."

| Endpoint                                | Params                        | Cache-Control                 | Rate limit |
| --------------------------------------- | ----------------------------- | ----------------------------- | ---------- |
| `GET /api/makes`                        | —                             | `public, max-age=86400` (24h) | 60/min |
| `GET /api/makes/{makeId}/vehicle-types` | `makeId` (route)              | `public, max-age=86400` (24h) | 60/min |
| `GET /api/models`                       | `makeId`, `year`, `vehicleType` | `public, max-age=43200` (12h) | 20/min |

## Rate limiting & attack detection

The limits above are uneven on purpose, because the endpoints are not equally expensive to attack.
`/api/makes` resolves to one cache key that is always warm — flooding it costs a Redis read. `/api/models`
builds its key from caller-supplied `makeId`/`year`/`vehicleType`, so its cardinality is effectively
unbounded and an attacker walking that space gets a **cache miss every time**. Each miss is a live call to
NHTSA — an unauthenticated third party with no SLA that can rate-limit or block this deployment's egress
IP — and each one inserts into a cache capped at `64mb`/`allkeys-lru`, evicting entries real users need.
The stampede lock is no defence: it coalesces concurrent requests for the *same* key, and every key in
that attack is different.

**Counters live in Redis**, not in process memory, so the limit holds across instances and survives a
redeploy — the same reasoning that made the stampede lock distributed. The increment and the window's
expiry are one Lua script
([`RedisRateLimiter`](src/Carseer.Infrastructure/RateLimiting/RedisRateLimiter.cs)): as two calls, a
connection drop between them leaves a counter with **no TTL**, which never resets and locks that client
out permanently.

**Rejections return `429`** with the same ProblemDetails shape as every other error, plus `Retry-After`
derived from the window's real remaining TTL. Only `/api` is limited — 429-ing `index.html` or a JS chunk
would break the page for someone who just reloaded.

**Clients are identified by connection IP**, and `X-Forwarded-For` is deliberately ignored: nothing
proxies this app (see [`aws-deployment.md`](docs/aws-deployment.md)), so the header is entirely
caller-controlled and honouring it would let an attacker mint a fresh identity per request. IPv6 is
bucketed by `/64`, since one subscriber is routinely handed a whole prefix to rotate through. If an ALB
ever lands in front, the fix is `UseForwardedHeaders` with `KnownProxies` pinned — not blanket trust.

**Detection is a second tier.** One 429 is a user clicking too fast; a client that keeps hitting the wall
is not. Rejections are counted per client in their own 5-minute window, and crossing the threshold logs
one `Critical` "probable attack" entry — once per incident, not once per request, because otherwise the
attack floods the very logs meant to expose it. Both tiers also emit metrics
(`carseer.ratelimit.rejected`, `carseer.ratelimit.attacks_detected`) for any OTel/Prometheus exporter.

**If Redis is down the limiter fails open** — allowing traffic, matching the cache's degradation rule. A
Redis outage already costs the cache; it must not also become a total outage by rejecting everyone.

## Configuration

| Variable                       | Default                                           | Purpose                                     |
| ------------------------------ | ------------------------------------------------- | ------------------------------------------- |
| `ASPNETCORE_ENVIRONMENT`       | `Production` (set in the image)                   | Development / Staging / Production          |
| `ASPNETCORE_URLS`              | `http://+:8080` (set in the image)                | Kestrel listen address                      |
| `NhtsaApi__BaseUrl`            | `https://vpic.nhtsa.dot.gov/api/vehicles/`        | NHTSA vPIC base address                     |
| `NhtsaApi__TimeoutSeconds`     | `5`                                               | Per-attempt HTTP timeout                    |
| `Redis__ConnectionString`      | `localhost:6379` (`redis:6379` in compose)        | Cache endpoint                              |
| `NhtsaCache__ReferenceDataTtl` | `1.00:00:00` (24h)                                | Makes / vehicle-types TTL                   |
| `NhtsaCache__ModelsTtl`        | `12:00:00`                                        | Models TTL                                  |
| `RateLimiting__Enabled`        | `true` (`false` in Development)                   | Master switch for the limiter               |
| `RateLimiting__General__PermitLimit` | `60`                                        | Requests/window for the cheap endpoints     |
| `RateLimiting__Expensive__PermitLimit` | `20`                                      | Requests/window for `/api/models`           |
| `RateLimiting__Detection__RejectionThreshold` | `20`                               | Rejections in the detection window before an attack is reported |

No secrets needed — vPIC requires no API key, and Redis has no auth (it's never reachable from outside the
compose network).

> **TimeSpan values are easy to get wrong.** `"24:00:00"` is not 24 hours — `hh` in `[d.]hh:mm:ss` must be
> 0–23, so an out-of-range value silently reinterprets the string as 24 **days**. Write 24h as
> `"1.00:00:00"`. This bit the real `appsettings.json`;
> [`NhtsaCacheConfigurationTests`](tests/Carseer.Api.Tests/NhtsaCacheConfigurationTests.cs) now binds the
> actual config file and asserts the resulting durations.

## Architecture

Clean Architecture, with the dependency direction enforced by project references rather than convention:

```
Carseer.Domain           Entities + NhtsaDataUnavailableException. Zero dependencies.
Carseer.Application      Interfaces, DTOs, VehicleCatalogService, model-year validation.
Carseer.Infrastructure   NhtsaApiClient, CachingNhtsaVehicleDataProvider (Redis),
                         resilience via Microsoft.Extensions.Http.Resilience.
Carseer.Api              Composition root: controllers, global exception handling,
                         Swagger, serves the built Angular app.
```

Api references Infrastructure only to call its `AddInfrastructure()` DI extension — controllers depend on
Application's interfaces, never on concrete types. No CQRS, MediatR, Repository, or database: none are
implied by Clean Architecture, and none are justified by three read-only endpoints with no persistence.

## Testing

```bash
dotnet test              # Application unit tests, Infrastructure caching tests (needs Docker), Api integration tests
cd client && npm test    # Vitest component tests
```

`Carseer.Infrastructure.Tests` spins up a real `redis:7-alpine` container via Testcontainers instead of
mocking `IDatabase` — Redis's actual TTL, eviction, and locking behavior is the thing under test. Those
tests prove per-key scoping (including case-only differences), that the stored TTLs are what Redis
actually reports, that ten concurrent requests for a cold key trigger exactly one NHTSA call both within
and across provider instances, and that the app still returns correct data with Redis unreachable. The
rate limiter is tested the same way — including that two independent limiter instances share one
allowance, that the window's TTL is stamped atomically with the counter, and that an unreachable Redis
fails open. Its HTTP contract (429 shape, `Retry-After`, which policy each route gets, `/api`-only scope)
is covered separately in `Carseer.Api.Tests` against a stubbed limiter, so those tests don't need Docker
and don't have to flood the server to reach a limit. CI ([`ci.yml`](.github/workflows/ci.yml)) runs on
`ubuntu-latest`, which ships with Docker.

## Notes & decisions

- **Vehicle types are fetched by make alone** — NHTSA's `GetVehicleTypesForMakeId` isn't
  year-parameterized. The UI still gates that step on a valid year, matching the described flow.
- **Model years below 1900 or >1 year in the future are rejected** client- and server-side. NHTSA data is
  reliable from roughly 1995 on; earlier valid years return an empty result, not an error.
- **`Count: 0` from NHTSA is a normal empty result**, not an error. Loading, empty, and error states are
  handled explicitly at every step, and changing a make or year cancels the in-flight request for the
  previous selection and clears everything downstream.
- **Redis over in-memory** wasn't forced by multi-instance deployment — it buys genuinely distributed
  stampede protection, bounded memory, and a cache that survives a redeploy. The rate limiter reuses it
  for the same reason.
- **Custom rate-limiting middleware over `AddRateLimiter`.** The framework's built-in limiter is the
  obvious first choice, but its `RateLimiter` abstraction acquires permits *synchronously*
  (`AttemptAcquireCore`), which fights an async Redis round trip. Since the counters had to be
  distributed, a small middleware over an `IRateLimiter` the Application layer declares was less
  machinery than bending the built-in one — and it keeps the limits, policies, and detection thresholds
  in the API layer where they belong, with Infrastructure only counting.
- **All three environments hit the same NHTSA base URL** — there's no vPIC sandbox. Only logging,
  Swagger visibility, and the Angular `environment.*.ts` values differ.

## AWS deployment

See [`docs/aws-deployment.md`](docs/aws-deployment.md) for the free-tier EC2 steps.
