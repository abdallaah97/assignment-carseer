# AWS deployment (free tier)

Single EC2 instance running the app and Redis as two containers on a private Docker network — no
Elastic Beanstalk, ECS/Fargate, App Runner, or ElastiCache. Elastic Beanstalk's default environment
type provisions a load balancer that isn't part of the free tier; Fargate and App Runner have no free
tier at all; ElastiCache's free tier is its own separate, easy-to-misconfigure allowance, and completely
unnecessary here when Redis is just another lightweight container on the same box. Plain EC2 + Docker
stays entirely within the 750 free instance-hours/month for 12 months on an eligible account — running
two containers on one instance costs nothing extra.

Deliberately **not** using `docker compose` here even though the repo's `docker-compose.yml` does
exactly this locally: that file `build:`s the image from source, which would mean shipping the whole
build context (and a Node + .NET SDK download) to a memory-constrained `t2.micro` just to build an
image that was already built and pushed in step 1. Two plain `docker run` commands on a shared
user-defined network reproduce the same topology (Redis unreachable from outside the network, app
depends on it by container name) without that cost.

**Live demo:** https://51.21.195.149.sslip.io (the `dev` branch; `http://51.21.195.149` redirects there).

## 1. Push the image somewhere pullable

```bash
docker build -t <dockerhub-username>/carseer:latest .
docker push <dockerhub-username>/carseer:latest
```

Docker Hub keeps this simple (one fewer AWS resource to configure than ECR); either works. The plain
`docker build` above already defaults to a production image (`CLIENT_CONFIG=production`,
`ASPNET_ENV=Production`) — no extra flags needed for this deployment. To stand up a separate staging
box instead, add `--build-arg CLIENT_CONFIG=staging --build-arg ASPNET_ENV=Staging` (see the
[Environments](../README.md#environments) section of the README).

## 2. Launch the instance

- AMI: Amazon Linux 2023
- Instance type: `t2.micro` or `t3.micro` (free-tier eligible — do not size up)
- Storage: default 8GB gp3 (well within the 30GB free-tier ceiling)
- Security group:
  - Inbound `22` (SSH) restricted to your own IP — never `0.0.0.0/0`
  - Inbound `80` open to `0.0.0.0/0`
  - No other inbound ports
- Allocate an Elastic IP and associate it with the instance (free while attached to a running instance)

## 3. Install Docker (user-data, or SSH in and run manually)

```bash
sudo dnf update -y
sudo dnf install -y docker
sudo systemctl enable --now docker
sudo usermod -aG docker ec2-user
```

## 4. Pull and run — app + Redis on a private network

```bash
docker pull <dockerhub-username>/carseer:latest

docker network create carseer-net

docker run -d --restart unless-stopped --network carseer-net --name redis \
  redis:7-alpine redis-server --maxmemory 64mb --maxmemory-policy allkeys-lru --save "" --appendonly no

docker run -d --restart unless-stopped --network carseer-net -p 80:8080 \
  -e Redis__ConnectionString=redis:6379 \
  <dockerhub-username>/carseer:latest
```

Same shape as the local `docker-compose.yml`: Redis has no `-p` published port at all (only reachable
from the app container, by name, over `carseer-net`), the same `maxmemory`/`allkeys-lru` eviction
policy, and `--restart unless-stopped` on both containers so they come back up automatically after an
instance reboot. If Redis doesn't come up before the app connects for the first time, the app still
starts fine and just runs uncached until Redis is reachable (see [Caching](../README.md#caching)) — no
`depends_on`/healthcheck ordering is needed outside `docker compose`.

## 5. Verify

```bash
curl http://<elastic-ip>/api/makes
curl -sI -X GET "http://<elastic-ip>/api/makes" | grep -i cache-control   # -X GET: -I alone sends HEAD, which 404s here
docker exec redis redis-cli KEYS "carseer:*"                       # confirm the cache is populating
```

Open `http://<elastic-ip>/` in a browser for the full app.

## 6. HTTPS via Caddy

No public CA issues an ordinary certificate for a bare IP, so the deployment uses
`<elastic-ip>.sslip.io` — a wildcard DNS service that resolves any IP embedded in the name, needing no
registrar or signup. Caddy terminates TLS and obtains a real Let's Encrypt certificate automatically.

Give Caddy a fixed address on the network, and stop publishing the app's port — Caddy owns 80/443 now:

```bash
docker network create --subnet 172.28.0.0/16 carseer-net
docker run -d --restart unless-stopped --network carseer-net --name caddy --ip 172.28.0.10 \
  -p 80:80 -p 443:443 \
  -v /opt/carseer/Caddyfile:/etc/caddy/Caddyfile:ro \
  -v caddy_data:/data -v caddy_config:/config \
  caddy:2-alpine
```

```caddyfile
<elastic-ip>.sslip.io {
	reverse_proxy carseer:8080
}

http://<elastic-ip> {
	redir https://<elastic-ip>.sslip.io{uri} permanent
}
```

**A proxy breaks per-client rate limiting unless you pin it.** With Caddy in front, every request now
arrives from Caddy's address, so all visitors would share one bucket. Run the app with
`-e ForwardedHeaders__KnownProxies__0=172.28.0.10`, which is the only thing that makes the app honour
`X-Forwarded-For` — left unset, the header is ignored, because an unpinned one is caller-controlled.
Verify with `docker exec redis redis-cli KEYS 'carseer:ratelimit:*'`: the keys must show real client
IPs, not `172.28.0.10`.

The certificate lives in the `caddy_data` volume, so it survives restarts, and Caddy renews it
automatically. Security-group note: allow inbound 443 alongside 80.

## Cost control

- Stay on `t2.micro`/`t3.micro` — anything larger falls outside the free tier immediately.
- Set a Billing budget alert (e.g. at $1) so any unexpected resource is caught immediately.
- An Elastic IP on a *stopped* instance is billed — release it if stopping the instance for an
  extended period, or just leave the instance running within the 750 free hours/month.
