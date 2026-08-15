# Carseer — Vehicle Explorer

Pick a make → enter a model year → pick a vehicle type → see the matching models. An ASP.NET Core 10 API
proxies three NHTSA vPIC endpoints (the browser never calls NHTSA directly), adding Redis caching, rate
limiting, and consistent errors. Angular 22 frontend (standalone, signals, zoneless), served from the
same origin.

## Live

**https://51.21.195.149.sslip.io** · Swagger: [`/swagger`](https://51.21.195.149.sslip.io/swagger)

Running the `dev` branch on EC2 behind Caddy (Let's Encrypt TLS, auto-renewing).
`http://51.21.195.149` redirects there.

## Run it

Needs .NET 10 SDK, Node LTS, and Docker.

```bash
docker compose up --build     # everything, one origin → http://localhost:8080
```

Or the two-process dev loop with hot reload on both sides:

```bash
docker run -d --rm --name carseer-redis -p 6379:6379 redis:7-alpine   # leave running
dotnet run --project src/Carseer.Api                                  # API → :5158
cd client && npm install && npm start                                 # UI  → :4200
```

Redis is optional locally — without it every request just falls through to NHTSA uncached.

## Environments

Standard mechanisms on both sides: `ASPNETCORE_ENVIRONMENT` + layered `appsettings.{Environment}.json`
on the backend, Angular `fileReplacements` on the frontend.

|                     | Development                    | Staging                             | Production                     |
| ------------------- | ------------------------------ | ----------------------------------- | ------------------------------ |
| **Branch**          | `dev`                          | `stage`                             | `prod`                         |
| **Backend run**     | `dotnet run` → :5158           | `--launch-profile Staging` → :5159  | `--launch-profile Production`  |
| **Backend config**  | `appsettings.Development.json` | `appsettings.Staging.json`          | `appsettings.json` (the base)  |
| **Swagger**         | ✅                              | ✅                                   | ❌ excluded                     |
| **Rate limiting**   | ❌ off (dev loop untouched)     | ✅                                   | ✅                              |
| **Frontend config** | `environment.ts`               | `environment.staging.ts`            | `environment.production.ts`    |

Each branch defaults to its own environment, so a bare `docker build`, `dotnet publish`, or `ng build`
needs no flags. Swagger is gated on `!IsProduction()`, not `IsDevelopment()`, so Staging keeps it —
covered by [`SwaggerVisibilityTests`](tests/Carseer.Api.Tests/SwaggerVisibilityTests.cs).

**Easy to get wrong in Docker:** `ASPNETCORE_ENVIRONMENT` is read at container *start*, but the Angular
bundle is baked in at image *build* time. Setting only the former leaves a mismatched frontend, so pass
both: `docker build --build-arg CLIENT_CONFIG=staging --build-arg ASPNET_ENV=Staging .`

## API

| Endpoint                                | Params                          | Cache-Control                 | Rate limit |
| --------------------------------------- | ------------------------------- | ----------------------------- | ---------- |
| `GET /api/makes`                        | —                               | `public, max-age=86400` (24h) | 60/min     |
| `GET /api/makes/{makeId}/vehicle-types` | `makeId`                        | `public, max-age=86400` (24h) | 60/min     |
| `GET /api/models`                       | `makeId`, `year`, `vehicleType` | `public, max-age=43200` (12h) | 20/min     |

## Caching

Redis is the **only** application cache. `CachingNhtsaVehicleDataProvider` decorates `NhtsaApiClient`
behind the interface Application already depends on, so nothing above Infrastructure knows Redis exists.

| Cached value              | Key                                                              | TTL |
| ------------------------- | ---------------------------------------------------------------- | --- |
| All makes                 | `carseer:nhtsa:makes`                                            | 24h |
| Vehicle types per make    | `carseer:nhtsa:types:{makeId}`                                   | 24h |
| Models per make/year/type | `carseer:nhtsa:models:{makeId}:{year}:{vehicleType, lowercased}` | 12h |

- **Stampede protection** — a miss takes a Redis lock (`SET … NX PX`); everyone else polls the *cache*,
  not NHTSA. Released by a Lua script that checks the caller's token, so a slow requester can't delete a
  lock that already expired and was reacquired. Genuinely distributed — proven by racing two provider
  instances against one Redis.
- **Bounded** — `maxmemory 64mb` / `allkeys-lru`, persistence off. Every value is re-fetchable from
  NHTSA, so eviction is fine. Redis has no published port; it's reachable only on the internal network.
- **Fails open** — a `RedisException` degrades to a cache miss with a warning. Redis down means uncached,
  not broken.
- **HTTP layer** — `Cache-Control` on 200s only. Response-caching *middleware* is deliberately not
  enabled: its store is in-memory and would contradict "Redis is the only application cache."

## Rate limiting & attack detection

The limits are uneven on purpose. `/api/makes` is one always-warm cache key. `/api/models` builds its key
from caller input, so its cardinality is unbounded and an attacker walking that space **misses the cache
every time** — each miss a live NHTSA call (a third party that can block this deployment's egress IP) and
an insert that evicts entries real users need. The stampede lock is no defence: every key in that attack
is different.

- **Counters in Redis**, so the limit holds across instances and survives a redeploy. The increment and
  the window's expiry are one Lua script — split in two, a dropped connection leaves a counter with no
  TTL, which never resets and locks that client out permanently.
- **429 as ProblemDetails** with `Retry-After` from the window's real remaining TTL. Only `/api` is
  limited, so the SPA shell and its assets are never throttled.
- **Clients keyed by connection IP**, IPv6 bucketed by `/64`. `X-Forwarded-For` is honoured *only* from
  proxies pinned in `ForwardedHeaders:KnownProxies`; unset, it is ignored, since an unpinned header is
  caller-controlled and would hand an attacker a fresh identity per request.
- **Detection** counts rejections per client in a 5-minute window and logs one `Critical` entry per
  incident — not per request, or the attack buries its own evidence. Metrics:
  `carseer.ratelimit.rejected`, `carseer.ratelimit.attacks_detected`.
- **Fails open** if Redis is down — an outage must not lock everyone out.

## Configuration

No secrets: vPIC needs no API key, and Redis has no auth (never exposed outside the internal network).

| Variable                                | Default                                    |
| --------------------------------------- | ------------------------------------------ |
| `ASPNETCORE_ENVIRONMENT`                | per-branch image default                   |
| `NhtsaApi__BaseUrl`                     | `https://vpic.nhtsa.dot.gov/api/vehicles/` |
| `NhtsaApi__TimeoutSeconds`              | `5`                                        |
| `Redis__ConnectionString`               | `localhost:6379` (`redis:6379` in compose) |
| `NhtsaCache__ReferenceDataTtl`          | `1.00:00:00` (24h)                         |
| `NhtsaCache__ModelsTtl`                 | `12:00:00`                                 |
| `RateLimiting__Enabled`                 | `true` (`false` in Development)            |
| `RateLimiting__General__PermitLimit`    | `60`                                       |
| `RateLimiting__Expensive__PermitLimit`  | `20`                                       |
| `ForwardedHeaders__KnownProxies__0`     | unset (header ignored)                     |

> **TimeSpan trap:** `"24:00:00"` is 24 **days**, not 24 hours — `hh` must be 0–23. Write 24h as
> `"1.00:00:00"`. [`NhtsaCacheConfigurationTests`](tests/Carseer.Api.Tests/NhtsaCacheConfigurationTests.cs)
> binds the real config file to catch exactly this.

## Architecture

```
Carseer.Domain           Entities + NhtsaDataUnavailableException. Zero dependencies.
Carseer.Application      Interfaces, DTOs, VehicleCatalogService, model-year validation.
Carseer.Infrastructure   NhtsaApiClient, Redis caching + rate limiting, HTTP resilience.
Carseer.Api              Composition root: controllers, exception handling, serves the SPA.
```

Dependency direction is enforced by project references. Api touches Infrastructure only for its
`AddInfrastructure()` DI extension. No CQRS, MediatR, Repository, or database — none are implied by Clean
Architecture, and none are justified by three read-only endpoints.

## Testing

```bash
dotnet test              # needs Docker (Testcontainers)
cd client && npm test    # Vitest
```

`Carseer.Infrastructure.Tests` runs against a real `redis:7-alpine` container rather than a mocked
`IDatabase`, because Redis's actual TTL, eviction, and locking behaviour is the thing under test. It
proves per-key scoping, real stored TTLs, that ten concurrent requests for a cold key trigger exactly one
NHTSA call *across two independent instances*, and that everything degrades correctly when Redis is gone.
The HTTP contract is covered separately in `Carseer.Api.Tests` against a stubbed limiter, so it needs no
Docker and never has to flood the server.

## Notes

- **Vehicle types are fetched by make alone** — NHTSA's endpoint isn't year-parameterized. The UI still
  gates that step on a valid year, matching the described flow.
- **`Count: 0` is a normal empty result**, not an error. Changing a make or year cancels the in-flight
  request for the previous selection and clears everything downstream.
- **Custom rate-limiting middleware over `AddRateLimiter`** — the built-in `RateLimiter` acquires permits
  synchronously, which fights an async Redis round trip.
- **All three environments hit the same NHTSA URL** — there's no vPIC sandbox.

Deployment steps: [`docs/aws-deployment.md`](docs/aws-deployment.md).
