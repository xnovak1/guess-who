# syntax=docker/dockerfile:1
# Angular app served by nginx, which also proxies /api to the backend. Build from the repository root:
#   docker build -f deploy/frontend.Dockerfile .

FROM node:24-alpine AS build
WORKDIR /app

COPY src/frontend/package.json src/frontend/package-lock.json ./
RUN --mount=type=cache,id=npm,target=/root/.npm npm ci --no-audit --no-fund

COPY src/frontend/ ./
RUN npm run build

# Runs as an unprivileged user and listens on 8080.
FROM nginxinc/nginx-unprivileged:1.29-alpine AS runtime

COPY deploy/nginx/default.conf /etc/nginx/conf.d/default.conf
COPY deploy/nginx/security-headers.conf /etc/nginx/snippets/security-headers.conf
COPY --from=build /app/dist/guess-who/browser /usr/share/nginx/html

EXPOSE 8080
