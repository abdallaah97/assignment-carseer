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

**Live demo:** _not yet deployed — add the URL here once step 5 below is verified._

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

## 6. (Optional) HTTPS via a free domain + Caddy

Point a free DNS name (e.g. a Duck DNS subdomain) at the Elastic IP, then run Caddy as a small reverse
proxy in front of the container for automatic Let's Encrypt HTTPS. Plain HTTP on the IP is acceptable
for demo purposes; this is the documented next step rather than a requirement.

## Cost control

- Stay on `t2.micro`/`t3.micro` — anything larger falls outside the free tier immediately.
- Set a Billing budget alert (e.g. at $1) so any unexpected resource is caught immediately.
- An Elastic IP on a *stopped* instance is billed — release it if stopping the instance for an
  extended period, or just leave the instance running within the 750 free hours/month.
