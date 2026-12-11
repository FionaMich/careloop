"""All configuration comes from the environment (ConfigMap in the cluster, Compose locally). No secrets in code."""
from __future__ import annotations

from pathlib import Path

from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_prefix="IMAGING_", extra="ignore")

    # postgresql+asyncpg://user@host/imaging ; with entra_auth the password is an Entra token fetched per connection
    database_url: str = "postgresql+asyncpg://careloop:careloop@localhost:5432/imaging"
    database_entra_auth: bool = False
    migrate_on_startup: bool = True

    # local:<dir> in development, blob:<container url> in Azure (workload identity)
    storage: str = "local:./data/studies"

    # amqp://... locally; servicebus:<namespace fqdn> in Azure; memory: in tests
    queue: str = "amqp://guest:guest@localhost:5672/"
    queue_name: str = "imaging.studies"

    models_dir: Path = Path("./models")
    # blob:<container url> fills models_dir at startup when the ONNX files are missing (emptyDir in the cluster); unset locally.
    models_source: str | None = None
    max_upload_bytes: int = 30 * 1024 * 1024
    otel_exporter_otlp_endpoint: str | None = None
    environment: str = "Development"

    # Report drafting (section 16): the model call is off unless a key is present; identity never reaches it.
    anthropic_model: str = "claude-opus-5-5"
    report_drafting_enabled: bool = True

    @property
    def storage_kind(self) -> str:
        return self.storage.split(":", 1)[0]

    @property
    def storage_target(self) -> str:
        return self.storage.split(":", 1)[1]


settings = Settings()
