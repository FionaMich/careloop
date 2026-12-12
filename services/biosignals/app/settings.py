"""All configuration comes from the environment (ConfigMap in the cluster, Compose locally). No secrets in code."""
from __future__ import annotations

from pathlib import Path

from pydantic_settings import BaseSettings, SettingsConfigDict

_LAB_MODELS = Path(__file__).resolve().parents[3] / "labs" / "biosignals" / "models"


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_prefix="BIOSIGNALS_", extra="ignore")

    # postgresql+asyncpg://user@host/biosignals ; with entra_auth the password is an Entra token fetched per connection
    database_url: str = "postgresql+asyncpg://careloop:careloop@localhost:5432/biosignals"
    database_entra_auth: bool = False
    migrate_on_startup: bool = True

    # The abnormal-beat autoencoder from the lab (60 KB ONNX plus its card); baked into the image.
    model_path: Path = _LAB_MODELS / "beat_ae.onnx"
    # Ten minutes at 360 Hz: longer recordings are refused before any processing (EC-BIO-007).
    max_samples: int = 360 * 600
    otel_exporter_otlp_endpoint: str | None = None
    environment: str = "Development"

    # The triage reason (call card biosignals-triage-reason): off unless a key is present; identity never reaches it.
    anthropic_model: str = "claude-opus-5-5"
    triage_reason_enabled: bool = True


settings = Settings()
