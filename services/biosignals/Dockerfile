# Build context is the repository root: docker build -f services/biosignals/Dockerfile .
# Multi-stage: uv resolves the locked environment in the builder; the runtime image has no compiler, no uv, non-root.
FROM python:3.12-slim-bookworm AS build
COPY --from=ghcr.io/astral-sh/uv:0.5 /uv /usr/local/bin/uv
ENV UV_COMPILE_BYTECODE=1 UV_LINK_MODE=copy UV_PYTHON_DOWNLOADS=never
WORKDIR /src
# The lab core (quality gate, heart rate, HRV, beat scoring) is a path dependency; torch is never installed.
COPY labs/biosignals/pyproject.toml labs/biosignals/README.md* labs/biosignals/
COPY labs/biosignals/biosignals_lab/ labs/biosignals/biosignals_lab/
COPY services/biosignals/pyproject.toml services/biosignals/uv.lock services/biosignals/
WORKDIR /src/services/biosignals
RUN uv sync --frozen --no-dev --no-install-project
COPY services/biosignals/app/ app/
COPY services/biosignals/migrations/ migrations/
RUN uv sync --frozen --no-dev

FROM python:3.12-slim-bookworm
# Upgrade first: the slim base lags Debian security fixes, and the deploy Trivy gate fails on fixable HIGH and CRITICAL.
RUN apt-get update && apt-get upgrade -y --no-install-recommends && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && groupadd -g 10001 app && useradd -u 10001 -g app -M -s /usr/sbin/nologin app
WORKDIR /app
COPY --from=build --chown=app:app /src/services/biosignals/.venv /app/.venv
COPY --from=build --chown=app:app /src/services/biosignals/app /app/app
COPY --from=build --chown=app:app /src/services/biosignals/migrations /app/migrations
COPY --from=build --chown=app:app /src/labs/biosignals/biosignals_lab /app/biosignals_lab
# The 60 KB autoencoder and its card ship in the image; its SHA-256 is recorded on every assessment.
COPY --chown=app:app labs/biosignals/models/beat_ae.onnx labs/biosignals/models/beat_ae.json /models/
ENV PATH=/app/.venv/bin:$PATH PYTHONUNBUFFERED=1 BIOSIGNALS_MODEL_PATH=/models/beat_ae.onnx
USER 10001
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=40s --retries=5 CMD curl -fsS http://localhost:8080/health/live || exit 1
CMD ["python", "-m", "uvicorn", "app.main:app", "--host", "0.0.0.0", "--port", "8080", "--proxy-headers", "--no-server-header"]
