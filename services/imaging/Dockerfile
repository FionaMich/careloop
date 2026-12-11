# Build context is the repository root: docker build -f services/imaging/Dockerfile .
# Multi-stage: uv resolves the locked environment in the builder; the runtime image has no compiler, no uv, non-root.
FROM python:3.12-slim-bookworm AS build
COPY --from=ghcr.io/astral-sh/uv:0.5 /uv /usr/local/bin/uv
ENV UV_COMPILE_BYTECODE=1 UV_LINK_MODE=copy UV_PYTHON_DOWNLOADS=never
WORKDIR /src
# The lab core (DICOM, classical, quality, scoring) is a path dependency; only its torch-free core is installed.
COPY labs/imaging/pyproject.toml labs/imaging/README.md* labs/imaging/
COPY labs/imaging/imaging_lab/ labs/imaging/imaging_lab/
COPY services/imaging/pyproject.toml services/imaging/uv.lock services/imaging/
WORKDIR /src/services/imaging
RUN uv sync --frozen --no-dev --no-install-project
COPY services/imaging/app/ app/
COPY services/imaging/migrations/ migrations/
RUN uv sync --frozen --no-dev

FROM python:3.12-slim-bookworm
# libgl-free OpenCV (opencv-python-headless) still wants libglib; curl is for the image health check only.
# Upgrade first: the slim base lags Debian security fixes, and the deploy Trivy gate fails on fixable HIGH and CRITICAL.
RUN apt-get update && apt-get upgrade -y --no-install-recommends && apt-get install -y --no-install-recommends libglib2.0-0 curl \
    && rm -rf /var/lib/apt/lists/* \
    && groupadd -g 10001 app && useradd -u 10001 -g app -M -s /usr/sbin/nologin app \
    && mkdir -p /models /data/studies && chown -R app:app /models /data
WORKDIR /app
COPY --from=build --chown=app:app /src/services/imaging/.venv /app/.venv
COPY --from=build --chown=app:app /src/services/imaging/app /app/app
COPY --from=build --chown=app:app /src/services/imaging/migrations /app/migrations
COPY --from=build --chown=app:app /src/labs/imaging/imaging_lab /app/imaging_lab
ENV PATH=/app/.venv/bin:$PATH PYTHONUNBUFFERED=1 IMAGING_MODELS_DIR=/models
USER 10001
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=40s --retries=5 CMD curl -fsS http://localhost:8080/health/live || exit 1
# python -m, not the uvicorn launcher: the venv was built under /src, so launcher shebangs point at a path that does not exist here.
CMD ["python", "-m", "uvicorn", "app.main:app", "--host", "0.0.0.0", "--port", "8080", "--proxy-headers", "--no-server-header"]
