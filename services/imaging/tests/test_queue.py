import asyncio

import pytest

from app.queue import _until


class ClosesOnCancel:
    """Like aio-pika's QueueIterator: cancelling a pending __anext__ closes the iterator for good."""

    def __init__(self):
        self.items: asyncio.Queue = asyncio.Queue()
        self.closed = False

    def __aiter__(self):
        return self

    async def __anext__(self):
        if self.closed:
            raise StopAsyncIteration
        try:
            return await self.items.get()
        except asyncio.CancelledError:
            self.closed = True
            raise


def test_a_message_after_an_idle_spell_is_still_delivered():
    async def run():
        it, stop, got = ClosesOnCancel(), asyncio.Event(), []

        async def late():
            await asyncio.sleep(1.3)
            await it.items.put("study")

        asyncio.create_task(late())
        async for msg in _until(it, stop):
            got.append(msg)
            stop.set()
        return got

    assert asyncio.run(asyncio.wait_for(run(), timeout=5)) == ["study"], "the consumer must survive a quiet queue"


def test_setting_stop_ends_the_loop_while_the_queue_is_quiet():
    async def run():
        it, stop = ClosesOnCancel(), asyncio.Event()
        asyncio.get_running_loop().call_later(0.2, stop.set)
        return [m async for m in _until(it, stop)]

    assert asyncio.run(asyncio.wait_for(run(), timeout=3)) == []


def test_a_closed_iterator_raises_instead_of_ending_quietly():
    async def run():
        it, stop = ClosesOnCancel(), asyncio.Event()
        it.closed = True
        return [m async for m in _until(it, stop)]

    with pytest.raises(RuntimeError, match="closed"):
        asyncio.run(asyncio.wait_for(run(), timeout=3))
