"""Where study bytes, heat maps and masks live: a local folder in development, a Blob container in Azure.
Keys are `<care_team>/<study id>/<name>`; nothing in a key identifies a person."""
from __future__ import annotations

from pathlib import Path
from typing import Protocol

from .settings import settings


class Storage(Protocol):
    async def put(self, key: str, data: bytes, content_type: str) -> None: ...
    async def get(self, key: str) -> bytes: ...
    async def delete_prefix(self, prefix: str) -> None: ...


class LocalStorage:
    def __init__(self, root: str | Path):
        self.root = Path(root)
        self.root.mkdir(parents=True, exist_ok=True)

    def _path(self, key: str) -> Path:
        p = (self.root / key).resolve()
        if self.root.resolve() not in p.parents:
            raise ValueError("key escapes the storage root")
        return p

    async def put(self, key: str, data: bytes, content_type: str) -> None:
        p = self._path(key)
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_bytes(data)

    async def get(self, key: str) -> bytes:
        return self._path(key).read_bytes()

    async def delete_prefix(self, prefix: str) -> None:
        import shutil

        p = self._path(prefix)
        if p.exists():
            shutil.rmtree(p)


class BlobStorage:
    def __init__(self, container_url: str):
        from azure.identity.aio import DefaultAzureCredential
        from azure.storage.blob.aio import ContainerClient

        self.client = ContainerClient.from_container_url(container_url, credential=DefaultAzureCredential())

    async def put(self, key: str, data: bytes, content_type: str) -> None:
        from azure.storage.blob import ContentSettings

        await self.client.upload_blob(key, data, overwrite=True, content_settings=ContentSettings(content_type=content_type))

    async def get(self, key: str) -> bytes:
        stream = await self.client.download_blob(key)
        return await stream.readall()

    async def delete_prefix(self, prefix: str) -> None:
        async for blob in self.client.list_blobs(name_starts_with=prefix):
            await self.client.delete_blob(blob.name)


def make_storage() -> Storage:
    return LocalStorage(settings.storage_target) if settings.storage_kind == "local" else BlobStorage(settings.storage_target)
