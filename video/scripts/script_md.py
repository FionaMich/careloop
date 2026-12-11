"""Parse an episode script.md into scenes, and apply pronunciation fixes for TTS."""
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SCENE = re.compile(r"^### (\S+) \((\d+) s(?:, [^)]*)?\)\s*$")  # "(20 s, end screen)" counts too
FIELD = re.compile(r"^- (Narration|Visuals|On screen): ?(.*)$")


def parse(path):
    scenes, cur = [], None
    for line in Path(path).read_text().splitlines():
        if m := SCENE.match(line):
            cur = {"id": m[1], "target": int(m[2]), "narration": "", "visuals": "", "text": ""}
            scenes.append(cur)
        elif cur and (m := FIELD.match(line)):
            key = {"Narration": "narration", "Visuals": "visuals", "On screen": "text"}[m[1]]
            val = m[2].strip()
            cur[key] = "" if val.lower().startswith("none") else val
    return scenes


# Words a voice can read two ways (resume as a CV, Live as "liv"). Each use must be respelt in pronunciation.json
# or listed there under "reviewed" (a word approved everywhere, or a phrase) before any audio is made.
HETERONYMS = {"resume", "resumes", "live", "lead", "leads", "wind", "tear", "tears", "minute", "content", "object", "present",
              "desert", "invalid", "polish", "bow", "wound", "produce", "refuse", "bass", "dove", "moped", "sow", "entrance"}


def unreviewed(text):
    """Heteronyms in the narration that no replacement or reviewed entry covers."""
    pron = json.loads((ROOT / "pronunciation.json").read_text())
    covered = [r["term"] for r in pron["replacements"]] + pron.get("reviewed", [])
    left = text
    for phrase in sorted(covered, key=len, reverse=True):
        left = re.sub(rf"(?<![\w-]){re.escape(phrase)}(?![\w-])", " ", left, flags=re.I)
    return sorted({w for w in re.findall(r"[A-Za-z]+", left) if w.lower() in HETERONYMS})


def speakable(text):
    say = {r["term"]: r["say"] for r in json.loads((ROOT / "pronunciation.json").read_text())["replacements"]}
    # One pass, longest term first, so a replacement is never rewritten by a shorter rule.
    terms = "|".join(re.escape(t) for t in sorted(say, key=len, reverse=True))
    return re.sub(rf"(?<![\w-])({terms})(?![\w-])", lambda m: say[m[1]], text)


if __name__ == "__main__":
    s = parse(ROOT / "demo-2026-12-11/script.md")
    assert s[0]["id"] == "t01" and s[-1]["id"] == "e01", s[0]
    assert speakable("KEDA on AKS") == "Kee-da on A K S"
    assert unreviewed("we lead the way") == ["lead"]
    print(f"ok: {len(s)} scenes")
