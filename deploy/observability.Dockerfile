# The observability services with their configuration from deploy/observability baked in, one stage per
# service (docker-compose.yml picks it with "target"). Baking instead of bind-mounting keeps the files with
# the image, which also works where compose runs outside the repository checkout (e.g. Coolify).
# Versions are pinned: the config formats change between major versions.

FROM otel/opentelemetry-collector-contrib:0.162.0 AS otel-collector
COPY deploy/observability/otel-collector.yaml /etc/otelcol-contrib/config.yaml

FROM prom/prometheus:v3.15.0 AS prometheus
COPY deploy/observability/prometheus.yml /etc/prometheus/prometheus.yml

FROM grafana/tempo:3.0.0 AS tempo
COPY deploy/observability/tempo.yaml /etc/tempo/tempo.yaml

FROM grafana/loki:3.7.8 AS loki
COPY deploy/observability/loki.yaml /etc/loki/loki.yaml

FROM grafana/grafana:13.2.3 AS grafana
COPY deploy/observability/grafana/provisioning /etc/grafana/provisioning
COPY deploy/observability/grafana/dashboards /etc/grafana/dashboards
