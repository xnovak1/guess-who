#!/usr/bin/env bash
# Builds the observability images and checks the configuration baked into each with the service's own
# validator. Grafana is started once to check that its data sources and dashboards provision.
# Run from the repository root; CI runs it on every pull request.
set -euo pipefail

build() { docker build --quiet --file deploy/observability.Dockerfile --target "$1" --tag "guess-who-check-$1" . > /dev/null; }

for target in otel-collector prometheus tempo loki grafana; do
  build "$target"
done

echo "Collector";  docker run --rm -e DEPLOY_ENVIRONMENT=check guess-who-check-otel-collector validate --config=/etc/otelcol-contrib/config.yaml
echo "Prometheus"; docker run --rm --entrypoint promtool guess-who-check-prometheus check config /etc/prometheus/prometheus.yml
echo "Tempo";      docker run --rm guess-who-check-tempo -config.file=/etc/tempo/tempo.yaml -config.verify=true
echo "Loki";       docker run --rm guess-who-check-loki -config.file=/etc/loki/loki.yaml -verify-config=true

echo "Grafana"
container=$(docker run --detach --rm -e GF_SECURITY_ADMIN_PASSWORD=check -p 127.0.0.1::3000 guess-who-check-grafana)
trap 'docker stop "$container" > /dev/null' EXIT
port=$(docker port "$container" 3000/tcp | head -n 1 | cut -d: -f2)
for _ in $(seq 1 60); do
  curl --silent --fail "http://127.0.0.1:$port/api/health" > /dev/null && break
  sleep 2
done

expected=$(ls deploy/observability/grafana/dashboards/*.json | wc -l)
provisioned=$(curl --silent --fail --user admin:check "http://127.0.0.1:$port/api/search?type=dash-db" | grep -o '"uid"' | wc -l)
datasources=$(curl --silent --fail --user admin:check "http://127.0.0.1:$port/api/datasources" | grep -o '"uid"' | wc -l)
echo "  dashboards: $provisioned of $expected, data sources: $datasources of 3"
if [ "$provisioned" -ne "$expected" ] || [ "$datasources" -ne 3 ]; then
  docker logs "$container" 2>&1 | grep -i 'level=error' | tail -n 20
  exit 1
fi
