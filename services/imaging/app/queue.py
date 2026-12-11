"""The work queue between upload and inference: RabbitMQ locally, Azure Service Bus in the cloud, memory in tests.
A message is just the study id and care team; the worker reads everything else from the database."""
from __future__ import annotations

import asyncio
import json
from collections.abc import AsyncIterator, Awaitable, Callable
from typing import Protocol

from .settings import settings

Handler = Callable[[dict], Awaitable[None]]


class Queue(Protocol):
    async def publish(self, message: dict) -> None: ...
    async def consume(self, handler: Handler, stop: asyncio.Event) -> None: ...
    async def depth(self) -> int | None: ...


class MemoryQueue:
    def __init__(self):
        self.items: asyncio.Queue[dict] = asyncio.Queue()

    async def publish(self, message: dict) -> None:
        await self.items.put(message)

    async def consume(self, handler: Handler, stop: asyncio.Event) -> None:
        while not stop.is_set():
            try:
                msg = await asyncio.wait_for(self.items.get(), timeout=0.05)
            except TimeoutError:
                continue
            await handler(msg)

    async def depth(self) -> int | None:
        return self.items.qsize()

    async def drain(self, handler: Handler) -> None:
        while not self.items.empty():
            await handler(self.items.get_nowait())


class RabbitQueue:
    def __init__(self, url: str, name: str):
        self.url, self.name = url, name

    async def _channel(self):
        import aio_pika

        conn = await aio_pika.connect_robust(self.url)
        ch = await conn.channel()
        await ch.set_qos(prefetch_count=1)  # one study at a time per worker: inference is CPU bound
        await ch.declare_queue(self.name, durable=True, arguments={"x-queue-type": "quorum"})
        return conn, ch

    async def publish(self, message: dict) -> None:
        import aio_pika

        conn, ch = await self._channel()
        try:
            await ch.default_exchange.publish(
                aio_pika.Message(json.dumps(message).encode(), content_type="application/json", delivery_mode=aio_pika.DeliveryMode.PERSISTENT,
                                 message_id=message["study_id"]),
                routing_key=self.name,
            )
        finally:
            await conn.close()

    async def consume(self, handler: Handler, stop: asyncio.Event) -> None:
        conn, ch = await self._channel()
        queue = await ch.get_queue(self.name)
        try:
            async with queue.iterator() as it:
                async for msg in _until(it, stop):
                    async with msg.process(requeue=True):
                        await handler(json.loads(msg.body))
        finally:
            await conn.close()

    async def depth(self) -> int | None:
        conn, ch = await self._channel()
        try:
            q = await ch.declare_queue(self.name, durable=True, passive=True)
            return q.declaration_result.message_count
        finally:
            await conn.close()


class ServiceBusQueue:
    def __init__(self, namespace: str, name: str):
        self.namespace, self.name = namespace, name

    def _client(self):
        from azure.identity.aio import DefaultAzureCredential
        from azure.servicebus.aio import ServiceBusClient

        return ServiceBusClient(self.namespace, DefaultAzureCredential())

    async def publish(self, message: dict) -> None:
        from azure.servicebus import ServiceBusMessage

        async with self._client() as client, client.get_queue_sender(self.name) as sender:
            await sender.send_messages(ServiceBusMessage(json.dumps(message), message_id=message["study_id"], content_type="application/json"))

    async def consume(self, handler: Handler, stop: asyncio.Event) -> None:
        async with self._client() as client, client.get_queue_receiver(self.name, max_wait_time=5) as receiver:
            while not stop.is_set():
                for msg in await receiver.receive_messages(max_message_count=1, max_wait_time=5):
                    try:
                        await handler(json.loads(str(msg)))
                        await receiver.complete_message(msg)
                    except Exception:
                        await receiver.abandon_message(msg)
                        raise

    async def depth(self) -> int | None:
        return None  # KEDA reads it from the namespace directly


async def _until(it: AsyncIterator, stop: asyncio.Event):
    # Never cancel a pending __anext__: aio-pika closes its iterator on cancellation, which ended the worker after
    # its first idle second. Race the one pending read against the stop event instead.
    stopped = asyncio.ensure_future(stop.wait())
    try:
        while not stop.is_set():
            nxt = asyncio.ensure_future(it.__anext__())
            await asyncio.wait({nxt, stopped}, return_when=asyncio.FIRST_COMPLETED)
            if not nxt.done():
                nxt.cancel()
                return
            try:
                yield nxt.result()
            except StopAsyncIteration:
                if stop.is_set():
                    return
                raise RuntimeError("queue consumer closed while the worker was running") from None
    finally:
        stopped.cancel()


def make_queue() -> Queue:
    q = settings.queue
    if q.startswith("memory"):
        return MemoryQueue()
    if q.startswith("servicebus:"):
        return ServiceBusQueue(q.split(":", 1)[1], settings.queue_name)
    return RabbitQueue(q, settings.queue_name)
