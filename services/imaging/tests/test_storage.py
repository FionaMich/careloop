import asyncio

from app.storage import BlobStorage


def test_blob_storage_builds_under_workload_identity_as_on_aks(monkeypatch, tmp_path):
    # The pods sign in with workload identity, whose async credential needs the aiohttp transport at construction.
    token = tmp_path / "token"
    token.write_text("synthetic")
    monkeypatch.setenv("AZURE_CLIENT_ID", "00000000-0000-0000-0000-000000000001")
    monkeypatch.setenv("AZURE_TENANT_ID", "00000000-0000-0000-0000-000000000002")
    monkeypatch.setenv("AZURE_FEDERATED_TOKEN_FILE", str(token))
    storage = BlobStorage("https://example.blob.core.windows.net/imaging")
    asyncio.run(storage.client.close())
