"""Word timings for every scene, with captions spelt exactly as the script.

Whisper supplies the times; the words come from script.md, so technical terms keep
their real spelling. Writes <dir>/timings/<id>.json as [{"word", "start", "end"}].

usage: .venv/bin/python scripts/transcribe.py <dir containing script.md> [scene_id ...]
"""
import difflib
import json
import re
import sys
from pathlib import Path

import numpy as np
import soundfile as sf
from faster_whisper import WhisperModel

from script_md import parse

target = Path(sys.argv[1])
only = set(sys.argv[2:])
model = WhisperModel("base.en", device="cpu", compute_type="int8")
(target / "timings").mkdir(exist_ok=True)
norm = lambda w: re.sub(r"[^a-z0-9]", "", w.lower())


def align(script_words, heard):
    """Give each script word a time: matched words take Whisper's, the rest are interpolated."""
    times = [None] * len(script_words)
    sm = difflib.SequenceMatcher(None, [norm(w) for w in script_words], [norm(h.word) for h in heard], autojunk=False)
    for a, b, n in sm.get_matching_blocks():
        for k in range(n):
            times[a + k] = (heard[b + k].start, heard[b + k].end)
    known = [i for i, t in enumerate(times) if t]
    end = heard[-1].end if heard else 0.0
    for i, t in enumerate(times):
        if t:
            continue
        prev = max((k for k in known if k < i), default=None)
        nxt = min((k for k in known if k > i), default=None)
        lo = times[prev][1] if prev is not None else 0.0
        hi = times[nxt][0] if nxt is not None else end
        span = (nxt if nxt is not None else len(times)) - (prev if prev is not None else -1)
        step = (hi - lo) / span
        pos = i - (prev if prev is not None else -1)
        times[i] = (lo + step * (pos - 1), lo + step * pos)
    return [{"word": w, "start": round(s, 3), "end": round(e, 3)} for w, (s, e) in zip(script_words, times)]


for scene in parse(target / "script.md"):
    wav = target / "audio" / f"{scene['id']}.wav"
    if (only and scene["id"] not in only) or not wav.exists():
        continue
    # Hand Whisper 16 kHz samples directly; its own decoder clashes with the installed PyAV.
    audio, rate = sf.read(str(wav), dtype="float32")
    audio16 = np.interp(np.arange(0, len(audio), rate / 16000), np.arange(len(audio)), audio).astype(np.float32)
    segments, _ = model.transcribe(audio16, word_timestamps=True, language="en")
    heard = [w for s in segments for w in s.words]
    words = align(scene["narration"].split(), heard)
    duration = sf.info(str(wav)).duration
    (target / "timings" / f"{scene['id']}.json").write_text(json.dumps({"duration": duration, "words": words}))
    print(f"{scene['id']}: {len(words)} words, {sum(1 for _ in heard)} heard")
