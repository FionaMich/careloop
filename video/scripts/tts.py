"""Voice every scene of a script: one WAV per scene in <dir>/audio.

usage: .venv/bin/python scripts/tts.py <dir containing script.md> [long_form|short] [scene_id ...]
Pass scene ids to regenerate only those scenes.
Engine comes from voice.json ("kokoro" or "elevenlabs"); ElevenLabs accounts are used in order, each used up before the next (ELEVENLABS_KEY=<name> forces one); TTS_ENGINE, TTS_MODEL, TTS_SETTINGS (JSON) and TTS_OUT override it for auditions.
The ElevenLabs key is read from elevenlabs.env (gitignored) and never printed.
"""
import io
import json
import os
import re
import subprocess
import sys
from pathlib import Path

import numpy as np
import requests
import soundfile as sf

from script_md import ROOT, parse, speakable, unreviewed

target = Path(sys.argv[1])
kind = sys.argv[2] if len(sys.argv) > 2 else "long_form"
only = set(sys.argv[3:])
voice = json.loads((ROOT / "voice.json").read_text())
engine = os.environ.get("TTS_ENGINE", voice.get("engine", "kokoro"))
out = Path(os.environ.get("TTS_OUT", target / "audio"))
out.mkdir(parents=True, exist_ok=True)

if engine == "elevenlabs":
    API = "https://api.elevenlabs.io"
    # Accounts are used in order (ELEVENLABS_API_KEY, then ..._KEY2, ..._KEY3): each is used up before the next
    # (Fiona, 2026-11-23). ELEVENLABS_KEY=<name> forces one account. Keys are never printed.
    # Keys come from the repository's git-ignored .env (ELEVENLABS_API_KEY, then ..._KEY2 and so on) or the environment.
    env = {**{k: v for k, v in (l.split("=", 1) for l in (ROOT.parent / ".env").read_text().split() if "=" in l) if k.startswith("ELEVENLABS")}, **{k: v for k, v in os.environ.items() if k.startswith("ELEVENLABS_API_KEY")}}
    order = lambda n: int(n.removeprefix("ELEVENLABS_API_KEY") or 1)
    names = [os.environ["ELEVENLABS_KEY"]] if os.environ.get("ELEVENLABS_KEY") else sorted((n for n in env if re.fullmatch(r"ELEVENLABS_API_KEY\d*", n) and env[n]), key=order)
    el = voice.get("elevenlabs", {})
    if os.environ.get("TTS_SETTINGS"):
        el = {**el, "settings": json.loads(os.environ["TTS_SETTINGS"])}
    model = os.environ.get("TTS_MODEL", el.get("model", "eleven_multilingual_v2"))
    accounts = []
    for n in names:
        h = {"xi-api-key": env[n]}
        sub = requests.get(f"{API}/v1/user/subscription", headers=h, timeout=30)
        sub.raise_for_status()
        accounts.append({"name": n, "head": h, "left": sub.json()["character_limit"] - sub.json()["character_count"], "vid": None})
        print(f"{n}: {accounts[-1]['left']} characters left")

    def account_for(text):
        """The first account (in order) with enough characters left for this scene; its own Fiona Narrator voice."""
        a = next((a for a in accounts if a["left"] >= len(text)), None)
        if a is None:
            sys.exit("No ElevenLabs account has enough characters left for the next scene; add credits or a new key.")
        if a["vid"] is None:
            vs = requests.get(f"{API}/v1/voices", headers=a["head"], timeout=30)
            vs.raise_for_status()
            match = [v for v in vs.json()["voices"] if v["name"].lower() == el.get("voice_name", "Fiona Narrator").lower()]
            if not match:
                sys.exit(f"Voice {el.get('voice_name', 'Fiona Narrator')} not found on {a['name']}")
            a["vid"] = match[0]["voice_id"]
        return a

    def speak(text, prev, nxt):
        body = {"text": text, "model_id": model}
        if el.get("settings"):  # otherwise the voice's own saved settings apply, as on the website
            body["voice_settings"] = el["settings"]
        if not model.startswith("eleven_v3"):  # v3 does not take neighbouring text
            body |= {"previous_text": prev, "next_text": nxt}
        # Full-band 44.1 kHz, the quality the website plays (raw PCM at 44.1 kHz needs a higher plan).
        a = account_for(text)
        r = requests.post(f"{API}/v1/text-to-speech/{a['vid']}", params={"output_format": "mp3_44100_128"}, headers=a["head"], json=body, timeout=300)
        if r.status_code != 200:
            sys.exit(f"ElevenLabs error {r.status_code} on {a['name']}: {r.text[:300]}")
        a["left"] -= len(text)
        samples, rate = sf.read(io.BytesIO(r.content), dtype="float32")
        return (samples.mean(axis=1) if samples.ndim > 1 else samples), rate
else:
    from kokoro_onnx import Kokoro

    kokoro = Kokoro(str(ROOT / "models/kokoro-v1.0.onnx"), str(ROOT / "models/voices-v1.0.bin"))

    def speak(text, prev, nxt):
        return kokoro.create(text, voice=voice["voice"], speed=voice["speed"][kind], lang="en-gb")

def speedup(wav, tempo):
    """Shorts run a little faster: stretch time, keep pitch (FFmpeg atempo, via Remotion's bundled copy)."""
    if tempo == 1.0:
        return
    tmp = wav.with_suffix(".tmp.wav")
    subprocess.run(["npx", "remotion", "ffmpeg", "-y", "-loglevel", "error", "-i", str(wav.resolve()), "-filter:a", f"atempo={tempo}", str(tmp.resolve())], cwd=ROOT / "remotion", check=True)
    tmp.replace(wav)


scenes = [s for s in parse(target / "script.md") if s["narration"]]
# Refuse to spend voice characters on a word that could be read two ways and has not been checked (Fiona, 2026-11-14).
risky = {s["id"]: unreviewed(s["narration"]) for s in scenes if not only or s["id"] in only}
if any(risky.values()):
    sys.exit("Unchecked words a voice can read two ways; respell them in pronunciation.json or add them to its \"reviewed\" list:\n"
             + "\n".join(f"  {k}: {', '.join(v)}" for k, v in risky.items() if v))
for i, scene in enumerate(scenes):
    if only and scene["id"] not in only:
        continue
    prev = speakable(scenes[i - 1]["narration"]) if i else ""
    nxt = speakable(scenes[i + 1]["narration"]) if i + 1 < len(scenes) else ""
    samples, rate = speak(speakable(scene["narration"]), prev, nxt)
    sf.write(out / f"{scene['id']}.wav", samples, rate)
    if engine == "elevenlabs":
        speedup(out / f"{scene['id']}.wav", voice["elevenlabs"].get("tempo", {}).get(kind, 1.0))
    print(f"{scene['id']}: {len(samples) / rate:.1f}s (target {scene['target']}s)")
