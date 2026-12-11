# Demo videos

Each phase demo is built from code, not screen-recorded, so it is reproducible and the words match the pictures.

- `demo-YYYY-MM-DD/script.md`: the scenes (id, target seconds, narration, visuals, on-screen text). `timings/` holds the word timings Whisper produced; `audio/` (git-ignored) holds the voiced scenes.
- `remotion/`: the composition (`src/CareLoopDemo.tsx`), the scene map (`src/scenes.ts`) and the pictures (`public/careloop`, copies of the README screenshots).
- `scripts/`: `tts.py` voices each scene (ElevenLabs, key `ELEVENLABS_API_KEY` in the repository's git-ignored `.env`), `normalise.py` levels them to -14 LUFS, `transcribe.py` times the words, `timeline.py` writes `remotion/src/timeline.json`.

```bash
cd video && uv venv .venv && uv pip install -p .venv/bin/python -r requirements.txt && cd remotion && npm ci && cd ..
.venv/bin/python scripts/tts.py demo-2026-12-11 long_form      # voice every scene (or pass scene ids)
.venv/bin/python scripts/normalise.py demo-2026-12-11
.venv/bin/python scripts/transcribe.py demo-2026-12-11
.venv/bin/python scripts/timeline.py demo-2026-12-11
cd remotion && npm run render                                  # out/careloop-demo.mp4
```

Before a video is attached to a release it is checked frame by frame for synthetic data only and no keys, tokens, emails or real names.
