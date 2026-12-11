"""Build the Remotion timeline for a demo from its script.md and timings.

usage: python3 scripts/timeline.py <demo folder>     e.g. python3 scripts/timeline.py demo-2026-12-11
Writes remotion/src/timeline.json. Scenes without audio yet use their target duration.
"""
import json
import sys
from pathlib import Path

from script_md import ROOT, parse

target = (ROOT / sys.argv[1]).resolve()
scenes = []
for s in parse(target / "script.md"):
    timing = target / "timings" / f"{s['id']}.json"
    wav = target / "audio" / f"{s['id']}.wav"
    t = json.loads(timing.read_text()) if timing.exists() else None
    # remotion/public/<demo> is a link to the demo folder, so staticFile() finds the audio.
    scenes.append({"id": s["id"], "text": s["text"], "audio": f"{target.name}/audio/{s['id']}.wav" if t and wav.exists() else None, "duration": t["duration"] if t else s["target"], "words": t["words"] if t else []})
out = ROOT / "remotion/src/timeline.json"
out.write_text(json.dumps({"name": target.name, "format": "long", "scenes": scenes}))
total = sum(s["duration"] for s in scenes)
print(f"{target.name}: {len(scenes)} scenes, {sum(1 for s in scenes if s['audio'])} voiced, about {total / 60:.1f} min of narration")
