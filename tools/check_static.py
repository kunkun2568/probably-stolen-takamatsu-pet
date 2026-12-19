"""Static regression for the penguin mod: everything that can be checked without the game.

Shipped sprites, source invariants, the matting run for real on the standing sheet, and the voice
tokenizer run for real (the mod's own C# against the Python that plans the clips). One line per
check is printed and written to evidence/.

    python tools/check_static.py 0.16.0
"""
import importlib.util
import io
import json
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage

ROOT = Path(__file__).resolve().parents[1]
ITEMS = ROOT / "assets" / "Textures" / "Items"
DIRS = ["down", "up", "left", "right", "downleft", "upleft", "upright", "downright"]
VERSION = sys.argv[1] if len(sys.argv) > 1 else "unversioned"
checks = []


def check(name, ok):
    checks.append((name, bool(ok)))


def text(name):
    return io.open(ROOT / name, encoding="utf-8").read()


def code(name):
    return re.sub(r"//[^\n]*", "", text("src/" + name))


def code_all(names):
    return "\n".join(re.sub(r"//[^\n]*", "", text("src/" + name)) for name in names)


def tool(name):
    spec = importlib.util.spec_from_file_location(name[:-3], str(ROOT / "tools" / name))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def load(name):
    sys.path.insert(0, str(ROOT / "tools"))
    return __import__(name)


# ---------------------------------------------------------------- sprites
def opaque_coverage(path):
    alpha = Image.open(path).convert("RGBA").getchannel("A")
    return sum(alpha.histogram()[200:]) / (alpha.width * alpha.height)


def outline_ratio():
    a = np.asarray(Image.open(ITEMS / "stand_down.png").convert("RGBA")).astype(int)
    mask = a[..., 3] > 128
    boundary = mask & ~ndimage.binary_erosion(mask)
    dark = boundary & (a[..., :3].min(axis=2) < 120)
    return dark.sum() / max(boundary.sum(), 1)


shipped = sorted(f for f in os.listdir(ITEMS) if f.endswith(".png"))
for direction in DIRS:
    check(f"stand_{direction} is 256x256", Image.open(ITEMS / f"stand_{direction}.png").size == (256, 256))
    names = [f"walk_{direction}_{i:02d}.png" for i in range(12)]
    check(f"{direction} walk cycle ships 12 frames", all(n in shipped for n in names))
    sizes = {Image.open(ITEMS / n).size for n in names if n in shipped}
    check(f"{direction} cycle frames all 256x256", sizes == {(256, 256)})
for name in ("pet_00", "pet_drag", "pet_talk", "pet_sleep", "pet_cheer",
             "pet_point_front", "pet_point_side", "pet_wake_00", "pet_wake_01", "pet_wake_02",
             "pet_nod_down", "pet_shake_left", "pet_shake_right"):
    check(f"{name} present at 256x256",
          name + ".png" in shipped and Image.open(ITEMS / f"{name}.png").size == (256, 256))
for name in ("nest_empty", "nest_rest"):
    check(f"{name} 256x256 fully opaque ({opaque_coverage(ITEMS / f'{name}.png'):.0%})",
          Image.open(ITEMS / f"{name}.png").size == (256, 256) and opaque_coverage(ITEMS / f"{name}.png") > 0.999)
for name in ("resident_rest", "resident_outside"):
    check(f"{name} 192x288", Image.open(ITEMS / f"{name}.png").size == (192, 288))
check("old four-direction assets gone",
      not any(f.startswith(("walk_front_", "walk_back_", "walk_side_")) or f in ("pet_back.png", "pet_side.png") for f in shipped))
check("dark outline survives matting (front stand)", outline_ratio() > 0.5)
for _n in ("idle_left", "idle_right", "idle_left_blink", "idle_right_blink", "pet_sit", "pet_sit_blink", "pet_sit_b", "pet_sit_b_blink", "pet_fall", "pet_fall_01", "pet_land", "pet_climb", "pet_climb_02", "pet_mantle"):
    check(f"new animation sprite {_n} is 256x256", _n + ".png" in shipped and Image.open(ITEMS / f"{_n}.png").size == (256, 256))
_newsrc = code_all(["PetController.cs", "PetController.Animation.cs"])
check("new animation sprites are loaded and wired in UpdateSprite", all(s in _newsrc for s in ("spriteIdleLeft", "spriteIdleRight", "spriteIdleLeftBlink", "spriteIdleRightBlink", "spriteSit", "spriteSitBlink", "spriteSitB", "spriteSitBBlink", "spriteFall", "spriteFall2", "spriteLand", "spriteClimb", "spriteClimb2", "spriteMantle")) and 'LoadSprite(mod, "pet_climb")' in _newsrc)
def _new_art_hole(n):
    _a = np.asarray(Image.open(ITEMS / (n + ".png")).convert("RGBA"))[..., 3] < 128
    _l, _k = ndimage.label(_a)
    if not _k:
        return 0
    _bd = set(np.unique(np.concatenate([_l[0], _l[-1], _l[:, 0], _l[:, -1]])))
    return max([int((_l == _i).sum()) for _i in range(1, _k + 1) if _i not in _bd] or [0])

check("new animation art has no enclosed transparent holes", all(_new_art_hole(_n) <= 10 for _n in ("idle_left", "idle_right", "idle_left_blink", "idle_right_blink", "pet_sit", "pet_sit_blink", "pet_sit_b", "pet_sit_b_blink", "pet_fall", "pet_fall_01", "pet_land", "pet_climb", "pet_climb_02", "pet_mantle")))


# ---------------------------------------------------------------- movement
pet = code_all(["PetController.cs", "PetController.Bubble.cs", "PetController.Animation.cs",
                "PetController.Report.cs", "PetController.Input.cs", "PetController.Movement.cs", "PetController.Space.cs"])
check("eight sectors ordered by angle",
      "private enum Facing { Right = 0, UpRight = 1, Up = 2, UpLeft = 3, Left = 4, DownLeft = 5, Down = 6, DownRight = 7 }" in pet)
check("facing from atan2 sector", "facing = Sector(movement);" in pet and "Mathf.Atan2(direction.y, direction.x)" in pet)
check("walk plays the sector cycle", "cycle[(int)walkCyclePos % cycle.Length]" in pet and "walks[sector]" in pet)
check("walk cycle stays per sector; stopped idle uses flat front stand", "walks[sector]" in pet and "stands[(int)Facing.Down]" in pet)
check("cycle rate follows speed and is clamped", "Mathf.Clamp(speed / (StepLength * 2f), MinCycleRate, MaxCycleRate)" in pet)
check("body never rotated or shifted by the walk", "body.localRotation = Quaternion.identity;" in pet and "body.anchoredPosition = Vector2.zero;" in pet)
check("no runtime mirroring left", "shownMirrored" not in pet)
check("F7 experiment removed", not (ROOT / "src" / "MovementExperiment.cs").exists() and "KeyCode.F7" not in code("NestWatcher.cs"))
check("ANIM debug label removed", "animationLabel" not in pet)
check("roaming 60 / working 480", "WanderSpeed = 60f" in pet and "WorkSpeed = 480f" in pet)
check("after a report the pet walks back to its desk position", "destination = wandering ? wanderDestination : desktopPosition;" in pet)
mv = code("PetController.Movement.cs")
check("desktop bounds use the negotiation counter windows (front + back)", "backInvWindow.rectTransform" in mv and "frontInvWindow.rectTransform" in mv and "backInvinvElement.inner" in mv)
check("desktop bounds no longer use the 24x10 storage grid as the desk", "invElement.rectTransform" not in mv and "invWindow.rectTransform" not in mv)

# ---------------------------------------------------------------- pointing
check("old clamped target offset is gone", "TargetPosition(" not in pet and "new Vector2(-110f, -10f)" not in pet)
spot_body = pet.split("private bool TryGetStandingSpot")[1].split("private float CoveredArea")[0]
check("standing spot is chosen among four candidates and is not clamped to the desk panel",
      "? (approachFromLeft ?" in spot_body and "front : behind" in spot_body and "ClampDesktopPosition" not in spot_body)
check("spot avoids other goods on the counter", "CoveredArea(candidate)" in pet and "GetCountersItems" in pet)
check("pet turns to the item once it stands", "if (pointing)" in pet and "FaceItem();" in pet)
check("pointing shows the dedicated point pose, not the front talking pose",
      "UpdateSprite(walking, !dragging && !walking && busy && !pointing, pointing);" in pet
      and "facing == Facing.Left ? spritePointSide : spritePointFront" in pet)
check("line is held until the pet is in place, with a travel cap",
      "if (HasTarget() && !inPlace && travelTime < MaxTravelTime)" in pet and "MaxTravelTime = 6f" in pet)
check("item rect is read in the pet canvas space", "private Rect TargetRect(RectTransform targetRect)" in pet and "PetLocal()" in pet)

# ---------------------------------------------------------------- red mark
mark = code("ItemHighlight.cs")
check("mark uses the game's own red slot squares", "HighlightSlot(slot, RenderHandler.BackgroundColor.Red, false)" in mark)
check("mark only switches off the squares it switched on", "native.AddRange(lit)" in mark and "ClearNative()" in mark.split("internal void Hide()")[1])
check("mark never takes the pointer", "raycastTarget = false" in mark)
check("mark holder draws nothing of its own (it once drew a red square at the centre of the screen)",
      'new GameObject("TakamatsuPetHighlight", typeof(RectTransform))' in mark
      and 'MakePart(root.transform, "TakamatsuPetHighlight")' not in mark and "sizeDelta = Vector2.zero" in mark)
check("voice follows the game's own sound channel", "outputAudioMixerGroup" in code("VoiceRuntime.cs"))
check("mark is shown with the entry and cleared with the report",
      "highlight.Show(entry.Item);" in pet and pet.count("highlight.Hide();") >= 6)

# ---------------------------------------------------------------- matting (arithmetic, no model)
matte = text("tools/matte.py")
ingest = text("tools/ingest_holopix.py")
frames = text("tools/build_frames.py")
check("matting is pure arithmetic: no rembg, no model",
      "rembg" not in matte + ingest + frames and "isnet" not in matte + ingest + frames and "biref" not in (matte + ingest + frames).lower())
check("matte the full frame, then crop per figure", "from matte import figures, matte_rgba" in ingest and "figures(rgba, CENTRES)" in ingest)
check("exterior is the light region connected to the border", "_border_labels" in matte and "np.isin(labels, outside)")
check("holes follow the inked lines (pale flood)", "low >= 160" in matte and "seen_through" in matte)
check("a sealed patch is a gap only when large", "100 * area" in matte)
check("edge alpha is solved only for pixels that touch the background, against the nearest non-white solid pixel",
      "rim = (~bg) & (ndimage.distance_transform_edt(~bg) <= 1.5)" in matte and "ink = rim & (low < 110)" in matte
      and "coloured = solid & (low < 200)" in matte and "(background - a[blend]) * back" in matte)
check("solid pixels are never touched", "rgba[solid, :3] = a[solid].astype(np.uint8)" in matte and "rgba[solid, 3] = 255" in matte)
check("poses go through the same matte", "cutout(Image.open(POSES" in frames and "color_key" not in frames)
check("frames are rendered at 256", "FRAME = 256" in frames)
check("walk scales each frame uniformly (no squash)", "canvas.resize((round(canvas.width * factor), round(canvas.height * factor))" in frames)
check("walk anchors grounded foot per frame", "off_y = GROUND - box[3] + 1" in frames)

matte_module = load("matte")
sheet = Image.open(ROOT / "docs" / "美术" / "八方向站立.png").convert("RGB")
rgba = matte_module.matte_rgba(sheet)
crops, count = matte_module.figures(rgba, {"downleft": (412, 396), "down": (1182, 384), "upright": (1936, 394),
                                            "left": (784, 914), "right": (1572, 914), "upleft": (420, 1420), "up": (1182, 1426)})
check("standing sheet gives seven figures", count == 7 and set(crops) == {"downleft", "down", "upright", "left", "right", "upleft", "up"})
check("front figure keeps its full size (old cut-out was 312x510, eroded)",
      crops["down"].shape[0] >= 525 and crops["down"].shape[1] >= 325)
alpha = rgba[..., 3]
low = np.asarray(sheet).astype(int).min(axis=2)
chroma = np.asarray(sheet).astype(int).max(axis=2) - low
unchanged = (alpha == 255) & (rgba[..., :3] == np.asarray(sheet)).all(axis=2)


def kept(x0, y0, x1, y1):
    return bool(unchanged[y0:y1 + 1, x0:x1 + 1].all())


rgb = np.asarray(sheet).astype(int)
inside = (alpha > 0) & (ndimage.distance_transform_edt(alpha == 0) > 1.5)
# Details the user found altered in the first sample (2026-11-30): the pale underside of the
# flippers, the black lines along hair tips, the fill below the flippers. Nothing one step inside
# the silhouette may be recoloured or made see-through.
check(f"everything one step inside the edge keeps its own colour and full opacity ({int((~unchanged[inside]).sum())} changed)",
      unchanged[inside].all())
check("flipper underside keeps its own pale colour", kept(1059, 480, 1064, 480) and kept(1068, 470, 1071, 470))
check("hair inside the thin outline on top of the head keeps its colour", kept(1230, 138, 1230, 142))
orange = (rgb[..., 0] > 190) & (rgb[..., 1] > 110) & (rgb[..., 1] < 200) & (rgb[..., 2] < 120)
check(f"feet keep their orange ({int(orange.sum())} px)", unchanged[orange].all())
check("the one-pixel edge blend is still softened: halo gone, blend partial, ink solid",
      alpha[400, 1080] == 0 and 0 < alpha[400, 1083] < 255 and alpha[400, 1084] == 255)
for name, (x0, y0, x1, y1) in {"left eye glint": (1123, 311, 1130, 318), "right eye glint": (1212, 315, 1218, 321),
                               "left eye white": (1113, 320, 1122, 333), "right eye white": (1237, 321, 1247, 335),
                               "earring": (1262, 336, 1265, 340)}.items():
    block = alpha[y0:y1 + 1, x0:x1 + 1]
    check(f"{name} stays opaque ({np.mean(block == 255) * 100:.0f}%)", np.mean(block == 255) >= 0.98)
near_solid = ndimage.binary_dilation(alpha == 255, iterations=2)
check(f"no dark pixel next to the figure is solved to nothing ({int(((low < 120) & (alpha == 0) & near_solid).sum())} px)",
      not ((low < 120) & (alpha == 0) & near_solid).any())
check("gap between flipper and belly is see-through", alpha[520, 1070] == 0 and alpha[560, 1060] == 0)
halo = [(400, x) for x in range(1076, 1084) if low[400, x] >= 200 and chroma[400, x] < 14]
check(f"grey sticker halo outside the outline is background ({len(halo)} px)", len(halo) >= 2 and all(alpha[y, x] == 0 for y, x in halo))
check("outline under the halo is solid", alpha[400, 1085] == 255 and alpha[400, 1090] == 255)
near_clear = ndimage.binary_dilation(alpha == 0, iterations=3)
white_left = int(((alpha == 255) & (low >= 236) & (chroma < 12) & near_clear).sum())
check(f"no background left inside the figures ({white_left} px, the ear rings)", white_left <= 1000)

# ---------------------------------------------------------------- voice: wiring
voice = code("VoiceLibrary.cs")
script = code("VoiceScript.cs")
entry = code("TakamatsuPetMod.cs")
check("voice dictionary is loaded when the mod's assets are", "VoiceLibrary.Reload(mod.FolderPath);" in entry)
check("every bubble offers its text to the voice", "VoiceRuntime.Speak(message);" in pet)
check("voice is stopped when the report ends or the pet is dragged",
      pet.count("VoiceRuntime.Stop();") >= 2 and "VoiceRuntime.Stop();" in pet.split("private void EndReport()")[1].split("private void OnClick()")[0])
check("voice advances every frame, also while closing", pet.count("VoiceRuntime.Update(") >= 2)
check("a spoken line stays as long as it takes to hear it", pet.count("SpokenFor(") >= 4)
check("voice plays on the mod's own 2D source", "root.AddComponent<AudioSource>()" in pet and "spatialBlend = 0f" in pet)
check("clips sit in a subfolder the game's loader does not scan", '"Sounds", FolderName' in voice and 'FolderName = "voice"' in voice)
check("without a dictionary nothing is spoken", "if (!File.Exists(path))" in voice and "Voice library: no clips installed" in voice
      and "if (dictionary == null)" in voice.split("internal static VoiceLine Compose(string text)")[1])
# 0.19.4: punctuation-only TTS fragments (。 ， ：) were read aloud at bubble ends/middles.
_v = json.loads(io.open(ROOT / "assets" / "Sounds" / "voice" / "voice.json", encoding="utf-8").read())["clips"]
_p = [k for k in _v if k and all(c in "，。、：；！？…" for c in k)]
check("voice dictionary has only the intended …… punctuation clip", _p == ["……"])
check("voice dictionary index is cached between bubbles", "EnsureIndex(dictionary);" in script and "ReferenceEquals(indexedDictionary, dictionary)" in script)
check("a number is matched whole or not at all", "Count.Match(source, index)" in script)
check("counts are handled before the longest-entry search", script.index("Count.Match(source, index)") < script.index("for (int length = Math.Min(longest"))
check("a whole pool entry beats any word inside it", "for (int length = Math.Min(longest, source.Length - index)" in script)
check("a matched cue carries its text, not the clip path", "cues.Add(new Cue(found, pending));" in script and "out key" not in script)
check("matching ignores the spaces the composer inserts", "Space.Replace(text, \"\")" in script)
check("an entry beginning with punctuation still matches whole", "keys.TryGetValue(candidate, out original)" in script)
check("a dynamic item name falls back to a generic word", "GenericName(word.Value, fallback)" in script and "token.IndexOf(pair.Key" in script)
check("decoded clips are cached with a cap and evicted from the cache", "CacheLimit = 96" in voice and "cache.Remove(oldest)" in voice
      and "loadedOrder.Count > 0" in voice and "pinned.Contains(oldest)" in voice)
check("only 16-bit PCM clips are accepted", "bits != 16" in voice)

# ---------------------------------------------------------------- voice: tokenizer run for real
tts = tool("voice_tts.py")
_f = tts.fragments("当前报价 {current}，应改为 {correct}。")
check("voice fragment planner drops bare punctuation", "。" not in _f and "，" not in _f and "：" not in _f and tts.fragments("……") == ["……"])
pools = {}
for folder in [tts.TEXT] + sorted(p for p in (tts.TEXT / "characters").glob("*") if p.is_dir()):
    for name in tts.FILES:
        path = folder / name
        if path.is_file():
            for pool, texts in json.loads(path.read_text(encoding="utf-8"))["pools"].items():
                pools[pool] = texts                      # a character pool replaces the shared one, as in the game
cases = set()
extra = "，另有异常 2 件，无法判断 1 件，不用鉴定 1 件"
for pool in ("summary.customer", "summary.desk"):
    for template in pools[pool]:
        for genuine, fake in ((0, 0), (3, 1), (12, 7), (30, 30)):
            for line in (template, template.rstrip("。") + extra + "。"):
                line = line.replace("{真}", str(genuine)).replace("{假}", str(fake))
                cases.update((line, pools["lead.calm"][0] + line, line + " " + pools["tail.fake"][0]))
for pool in ("summary.customer.allGenuine", "summary.customer.allFake", "summary.desk.allGenuine", "summary.desk.allFake",
             "summary.empty", "manual.start"):
    for line in pools[pool]:
        cases.update((line, pools["lead.genuine"][0] + line, line + " " + pools["tail.genuine"][0]))
issues = ("", "文字不对、封条不对。", "已过期；指示灯异常。", "生产日期不对、厂号不对、Davre 标志不对。",
          "Ribwich 标志与生产时期不一致、豪华版配料不一致。", "它被标记为假货，但没有提供具体问题标签。")
for pool in ("verdict.genuine", "verdict.fake", "verdict.unknown", "verdict.otherIssue", "verdict.notApplicable", "verdict.error"):
    for verdict in pools[pool]:
        for issue in issues:
            cases.add(pools["lead.fake"][0] + "香烟：" + verdict + " " + issue)
            cases.add("注射器：" + verdict + " " + issue + " " + pools["tail.genuine"][0])
for pool, entries in pools.items():
    if pool.startswith(("summary.", "verdict.", "lead.", "tail.", "middle.", "price.", "merchant.")):
        continue
    for line in entries:
        cases.update((line, pools["middle.fake"][0] + line, line + " " + pools["tail.calm"][0]))
cases.update(tts.FALLBACK + ["这批不用看。",   # whole pool entries or literals: voiced
                           "先说结果：100 件真，3 件假。",                   # no clip for a count above MAX_COUNT: that number is skipped
                           # The composer joins a summary split with a space; whole entries and
                           # punctuation-leading entries must still match.
                           "他卖的这批货都没问题， 可以继续。",
                           "这批全是真的， 放心看。",
                           "……放下吧，这个不对。",
                           # Dynamic item names fall back to the generic word inside them.
                           "一包海明威香烟 （赝品）：一眼丁真，鉴定为：挂羊头卖狗肉。",
                           "食品券（200信用点）：鉴定为假。",
                           "袋装肋排三明治：不是赝品，是状况问题。",
                           "瓶装水（标准）：鉴定为真。",
                           "免疫宁注射器：不是赝品，但已经过期。",
                           "仿生机械手：真货，不过这几处不对。",
                           # Prices above 30 are composed from number words, not read digit by digit.
                           "150", "1500", "1000000"])
for pool in ("price.correct", "price.incorrect", "price.delta", "price.unavailable"):
    for template in pools[pool]:
        for current, correct, delta in (("100", "85", "15"), ("7", "9", "2")):
            cases.add(template.replace("{current}", current).replace("{correct}", correct).replace("{delta}", delta))

dictionary = {item["text"]: f"clips/{item['id']}.wav" for item in tts.plan(False)}
# Source-audio entries are skipped by the TTS plan but merged into the shipped dictionary.
for original_text in tts.ORIGINAL_TEXTS:
    dictionary.setdefault(original_text, "originals/clip.wav")
expected, underivable, unvoiced_examples = [], 0, []
for line in sorted(cases):
    missing = []
    plan = tts.cues(dictionary, line, missing)
    if missing:
        underivable += 1
        if "100 件" not in line and len(unvoiced_examples) < 3:
            unvoiced_examples.append(f"{line[:28]}… lacks {missing[:3]}")
    expected.append({"text": line, "expected": [[clip, round(gap, 4)] for clip, gap in plan]})
too_big = sum(1 for line in cases if "100 件" in line)
check(f"planned dictionary covers every pool-derived bubble ({len(cases)} lines, {underivable} with an unvoiced word, "
      f"{too_big} above {tts.MAX_COUNT} composed from number words)" + ("" if not unvoiced_examples else " | " + "; ".join(unvoiced_examples)),
      underivable == 0)
with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False, encoding="utf-8") as handle:
    json.dump({"dictionary": dictionary, "cases": expected}, handle, ensure_ascii=False)
    cases_path = handle.name
harness = ROOT / "tools" / "voice-check"
build = subprocess.run(["dotnet", "build", str(harness), "-c", "Release", "-v", "q"], capture_output=True)
run = subprocess.run(["dotnet", str(harness / "bin" / "Release" / "net8.0" / "voice-check.dll"), cases_path],
                     capture_output=True, encoding="utf-8", errors="replace") if build.returncode == 0 else None
summary = run.stdout.strip().splitlines()[-1] if run and run.stdout.strip() else "harness did not run"
check(f"mod tokenizer (C#) agrees with the clip planner (Python): {summary}",
      run is not None and run.returncode == 0 and "mismatches 0" in summary)
os.unlink(cases_path)


# ---------------------------------------------------------------- dialogue batch 0.17.0
composer = code("DialogueComposer.cs")
check("meme verdict replaces the fixed signature (no repeated 一眼丁真)", 'string verdictText = meme ?? VerdictSentence' in composer and 'AddInsert(inserts, meme)' not in composer)
engine = code("AppraisalEngine.cs")
check("2.5D drop uses falling travel state with gravity", "BeginDropFall" in pet and "TravelMode.Falling" in pet and "FallGravity" in pet and "UpdateTravel(deltaTime)" in pet)
check("floor landing walks to desk edge then climbs", "StartFloorReturn" in pet and "TravelMode.Climbing" in pet and "ClimbSpeed" in pet and "travelInteriorX" in pet)
check("stopped idle uses the flat-footed front stand", "stands[(int)Facing.Down]" in pet)
check("no fake wobble/squash animation remains", "Sin(Time.unscaledTime * 14f)" not in pet and "Sin(Time.unscaledTime * 9f)" not in pet and "landSquashUntil - Time.unscaledTime" not in code("PetController.Movement.cs"))
check("real two-frame falling cycle is wired", "spriteFall2" in pet and "spriteFall : spriteFall2" in pet)
check("walk tail->idle transition and blink frames are wired", "stopTailUntil" in pet and "BlinkOr(spriteIdleLeft, spriteIdleLeftBlink)" in pet and "BlinkOr(spriteSit, spriteSitBlink)" in pet)
check("climb now uses two climbing frames", "spriteClimb : spriteClimb2" in pet)
check("both sitting variants are wired and chosen per sit episode", "spriteSitB" in pet and "sitVariant = wanderRandom.Next(2)" in pet and "sitVariant == 0" in pet)
check("a destroyed older pet does not clear a newer pet's voice source", "if (Active != this)" in pet and "VoiceRuntime.BindPet(null);" in pet)
check("fake verdict always carries the signature sentence", '"一眼丁真，鉴定为：" + phrase.TrimEnd' in composer and 'Pick("signature.fake")' in composer)
check("genuine carries the signature sentence probabilistically", 'verdict == Verdict.Genuine && random.NextDouble() < 0.5' in composer)
check("signature phrases are four-character phrases, not whole sentences", all(len(x) <= 6 and not x.endswith("。") for x in json.loads(io.open(ROOT / "assets" / "Text" / "common.json", encoding="utf-8").read())["pools"]["signature.fake"]))
check("part-level goods get their own verdict pool", '"verdict.partIssue"' in composer and 'entry.PartLevel && entry.Verdict == Verdict.OtherIssue' in composer)
check("a worn-but-genuine part is never called counterfeit by a pun", 'if (entry.PartLevel && entry.Verdict != Verdict.Fake)' in composer and 'memePool = null;' in composer)
check("genuine runs merge into one bubble", "ComposeGenuineGroup(" in composer and "groupEnd" in pet and "GroupDwell" in pet)
check("a price-bearing good always gets a price line", "if (correct > 0)" in pet and "Math.Abs(current - correct)" in pet
      and "new PriceQuote { Current = current.ToString() }" in pet)
check("a summary insert never splits the pool entry", 'return Assemble(text, "", inserts);' in composer)
aug_scenes = json.loads(io.open(ROOT / "assets" / "Text" / "characters" / "takamatsu_penguin" / "scenes.json", encoding="utf-8").read())["pools"]
aug_lines = aug_scenes.get("aug.identify", [])
check("augmented-human pool has 16 whole lines", len(aug_lines) == 16
      and all(line.startswith(("一眼丁真，鉴定为：", "义眼丁真，鉴定为：")) and line.endswith("。") for line in aug_lines))
check("augmented warning is wired to the customer blueprint", "ComposeAugIdentify" in composer and "GetClientBlueprint" in pet
      and "blueprint.isAug" in pet and "TryAnnounceAug" in pet)
check("the augmented check is silent for normal customers", "if (!augAlerted)" in pet and "pendingCustomerReport" in pet
      and "augReportDelayUntil" in pet)
check("the augmented warning runs before the report", "TryAnnounceAug();" in pet.split("private void EndReport()")[1]
      and "!augAlertPending || closing || dragging || reportActive" in pet)
check("merged bubble still points at each genuine item", "groupCursor++;" in pet and "highlight.Show(next.Item);" in pet)
for name in ("InspectHand", "InspectPlasma", "InspectWater", "InspectBerry", "InspectNav"):
    check(f"part-level inspector {name} present", f"private static AppraisalEntry {name}(GameItem item)" in engine)
check("correct-value dispatch covers hand/plasma/nav/ribwich", "AppHandHelper.GetCorrectValue" in engine and "PlasmaHelper.GetCorrectValue" in engine
      and "AppNavHelper.GetCorrectValue" in engine and "RibwichHelper.GetCorrectValue" in engine)
check("price suggestion is wired into the entry bubble", "ComposePrice(new PriceQuote" in pet and "entry.Item.GetValue()" in pet)
check("price suggestion always fires for a price-bearing good", "if (correct > 0)" in pet
      and "Math.Abs(current - correct) >= 5" in pet and "new PriceQuote { Current = current.ToString() }" in pet)
import json as _json
for name in ("common.json", "scenes.json"):
    pools = _json.loads(io.open(ROOT / "assets" / "Text" / "characters" / "takamatsu_penguin" / name, encoding="utf-8").read())["pools"]
    check(f"character override {name} has persona pools ({len(pools)})", len(pools) >= 8)


check("water bubble uses the game's own water names", "WaterFeatureHelper.GUTTERFLOW_WATER_DISPLAY" in engine
      and "标的是" in engine and "实际是" in engine)
check("character swear pool exists in three grades", all(k in text("assets/Text/characters/takamatsu_penguin/memes.json")
      for k in ("swear.light", "swear.harmonic", "swear.strong")))
check("swear insert is mood-gated and never daily speech", "SwearInsert(verdict, weight)" in composer
      and "if (weight <= 0 || verdict == Verdict.Genuine)" in composer and "swear.strong" in composer)


check("signature fallback pools for unknown/not-applicable/error exist and are wired",
      all(k in text("assets/Text/common.json") for k in ("signature.unknown", "signature.notApplicable", "signature.error"))
      and 'Pick("signature.notApplicable")' in composer and 'signature.error' in composer)
import json as _json2
_eff = {}
for _folder in (ROOT / "assets" / "Text", ROOT / "assets" / "Text" / "characters" / "takamatsu_penguin"):
    for _name in ("common.json", "memes.json", "scenes.json"):
        _p = _folder / _name
        if _p.exists():
            for _pool, _ts in _json2.loads(_p.read_text(encoding="utf-8"))["pools"].items():
                _eff[_pool] = len(_ts)
_singles = [k for k, v in _eff.items() if v == 1 and k.startswith(("cigarette.", "stamp.", "injector.", "ribwich.", "hand.", "plasma.", "water."))]
check(f"no single-entry item meme pools left ({len(_singles)})", not _singles)


check("zip-derived persona entries are in scene pools", all(k in text("assets/Text/characters/takamatsu_penguin/scenes.json") for k in ("咕咕嘎嘎！", "hey？", "呜啊！"))
      and "为什么要演奏春日影。" in text("assets/Text/characters/takamatsu_penguin/common.json"))


check("catchphrases get a guaranteed slot so original audio is heard often", "Catchphrase()" in composer
      and 'Pick("catchphrase")' in composer and "catchphrase" in text("assets/Text/characters/takamatsu_penguin/common.json"))

_nest_src = code("NestItemContent.cs")
check("nest re-bind no longer resets cage size to 4", "SetInt(4)" not in _nest_src
      and "ConfigureNest(nest, fresh: true)" in _nest_src
      and "internal static void ConfigureNest(GameItem nest, bool fresh = false)" in _nest_src
      and "NestItemContent.ConfigureNest(nest);" in code("NestService.cs"))
check("nest size survives reload; 0.24.0 resets recover from max health",
      'ReadTagInt("CAGE_SIZE_TAG")' in _nest_src
      and 'ReadTagInt("CAGE_MAX_HEALTH_TAG")' in _nest_src
      and 'ResolveCageSize(savedSize, nest.ReadTagInt("CAGE_MAX_HEALTH_TAG"))' in _nest_src
      and "BaseCageSize = 4" in _nest_src and "MaxCageSize = 8" in _nest_src)
check("nest food grid uses the resolved cage size", "foodGrid.SetShape(FoodWidth, cageSize)" in _nest_src
      and "FoodHeight" not in _nest_src)
check("nest value is initialised only for a fresh nest",
      "nest.unitValue = 100L" not in _nest_src and "if (fresh)" in _nest_src
      and "nest.unitValue = BaseNestValue;" in _nest_src)

passed = sum(ok for _, ok in checks)
lines = [("True | " if ok else "False | ") + name for name, ok in checks]
lines.append(f"RESULT: {'PASS' if passed == len(checks) else 'FAIL'} ({passed}/{len(checks)} static regression {VERSION})")
report = "\n".join(lines)
print(report)
io.open(ROOT / "evidence" / f"static-{VERSION}.log", "w", encoding="utf-8").write(report + "\n")
sys.exit(0 if passed == len(checks) else 1)
