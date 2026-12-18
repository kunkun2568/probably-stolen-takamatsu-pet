"""Voice clips for every text fragment the pet can say, one clip per fragment.

The pet's bubble text is assembled from whole pool entries, so the voice is too: this tool lists
every fragment (pool entries, the words around a number, issue labels, item names, "3件"-style
counts), synthesizes one short clip for each with IndexTTS-2.5, and writes a dictionary the mod
reads at run time: fragment text -> clip. A bubble is voiced by looking up its fragments in order;
anything missing is simply shown and not spoken, so clips can be added pool by pool.

    # 1. list the fragments (standard library only)
    python tools/voice_tts.py plan --out voice-plan.json [--demo]

    # 2. synthesize what is missing (IndexTTS environment; about a minute a clip on an 8 GB card)
    python tools/voice_tts.py synth voice-plan.json --out <raw dir>

    # 3. trim, level and resample, and write the dictionary next to the clips
    python tools/voice_tts.py finish <raw dir> --plan voice-plan.json --out <folder>

    # 4. listen: join the clips of one bubble exactly as the mod will (prints the cue list, writes a WAV)
    python tools/voice_tts.py speak --folder <folder> --text "..." --wav line.wav

Set `INDEXTTS_DIR` to your IndexTTS-2.5 checkout and `PS_VOICE_REFERENCE` to your own
reference clip; both are read from the environment and are never hard-coded.

--demo restricts the first three steps to the fragments of three sample lines, for listening before a batch.
"""
import argparse
import hashlib
import json
import os
import re
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
TEXT = ROOT / "assets" / "Text"
FILES = ("common.json", "memes.json", "scenes.json")
VOICE_REFERENCE = os.environ.get("PS_VOICE_REFERENCE", str(ROOT / "assets" / "Sounds" / "voice-reference.mp3"))
INDEXTTS_DIR = os.environ.get("INDEXTTS_DIR", "indextts")
# The same split the mod applies to a bubble: a count takes its measure word, a word takes its punctuation.
PLACEHOLDER = re.compile(r"\{\w+\}\s*(?:件)?")
FRAGMENT = re.compile(r"\d+\s*件?|[^，。、：；！？…\s\d]+[，。、：；！？…]*")
MAX_COUNT = 30

# IndexTTS-2.5 emotion vector: [happy, angry, sad, afraid, disgusted, melancholic, surprised, calm].
HIGH = [0.75, 0.00, 0.00, 0.00, 0.00, 0.00, 0.10, 0.15]     # the character's default: bright and eager
CROSS = [0.35, 0.55, 0.00, 0.00, 0.10, 0.00, 0.00, 0.00]     # caught a fake
UNEASY = [0.25, 0.00, 0.00, 0.00, 0.00, 0.10, 0.45, 0.20]    # cannot tell yet
SOFT = [0.25, 0.00, 0.10, 0.00, 0.00, 0.05, 0.00, 0.60]      # sleepy, hurt or turned away
CROSS_WORDS = ("fake", "issue", ".drag", ".spam", "forcedAwake", "foodRejected", "cleanup.failed",
               "duplicateBlocked", "scene.error")
UNEASY_WORDS = ("unknown", "surprise")
SOFT_WORDS = ("calm", "starving", "disabled", "trashed", "lost", "rejected", "adopt.offer",
              "store.close", "store.leave", "hungry")

# Words the code joins at run time without going through a pool: issue labels and spoken item names.
LABELS = ["文字不对", "盒体颜色不对", "封条不对", "标志不对", "盒体不对", "面额不对", "芯片不对", "指示灯异常",
          "厂商或型号写法不对", "序列号异常", "瓶身异常", "颜色不对", "生产日期不对", "厂号不对", "Davre 标志不对",
          "Ribwich 标志与生产时期不一致", "缺少生产信息", "缺少厂号信息", "豪华版配料不一致",
          "接口说不清", "接口标记只有符号", "外壳磨损", "外壳磨损严重", "外壳裂了", "结构损伤",
          "材质与外观不符", "螺丝露着", "纯度不够", "发霉了", "开不了机", "果子偏小"]
NAMES = ["香烟：", "邮票：", "注射器：", "肋排三明治：", "这件物品：", "血浆：", "机械手：", "营养水：", "浆果：",
         # Generic words the tokenizer falls back to when a dynamic item name has no clip of its own
         # ("食品券（200信用点）", "袋装肋排三明治", "瓶装水（标准）", "（赝品）").
         "食品券", "瓶装水", "荧光莓", "赝品", "导航处理器"]
# The composer builds the signature sentence as this prefix + a four-character pool phrase; the
# prefix is not a pool entry, so it must be listed here or the sentence is spoken half-silent.
GLUE = ["一眼丁真，鉴定为："]
# Digit fallback pieces: any unmatched price reads digit by digit; "件" keeps a count above 30.
NUMBERS = ["负", "件", "十", "二十", "三十", "四十", "五十", "六十", "七十", "八十", "九十",
           "百", "千", "万", "零"]
# Price templates put a comma before these words; the tokenizer consumes the comma first, so the
# words need their own clips (the "，应改为"-style keys can never match).
PRICE_WORDS = ["应改为", "合理价", "和当前", "从", "不需要调整", "不用改", "到"]
# Entries that already have source audio in the zip asset library; the batch must not synthesize
# them, and the finish step maps these texts to the original clips instead.
ORIGINAL_TEXTS = {"咕咕嘎嘎！", "hey？", "哈？", "囔囔囔……", "嘿嘿……", "哈哈哈……", "呜……呜……", "呜啊！",
                  "我操了老铁。", "我操。", "为什么要演奏春日影。", "偶内该……拜托。"}
# Literal lines the code falls back to when a pool is missing; only their words become clips.
FALLBACK = [
    "这里没有需要检查的物品。", "这批不用看。", "你手上这个，我来看。", "这件物品：暂时看不出来。", "鉴定为真。",
    "鉴定为假。", "不是单纯的真假问题。", "不用鉴真假。", "暂时看不出来。", "客人提供的商品：真 3 件，假 1 件。",
    "你的桌面：真 3 件，假 1 件。", "另有异常 2 件，无法判断 1 件，不用鉴定 1 件。",
    "它被标记为假货，但没有提供具体问题标签。", "没有找到完整的真伪状态。", "没有找到完整的真伪或状态数据。",
    "读取鉴定数据时出错，未作出真假结论。", "它是可检查物品，但还没有对应的识别规则。", "它不属于需要真伪鉴定的物品。",
    "已过期；", "已不可使用；",
]
DEMO_POOLS = {"lead.calm": [0], "lead.fake": [7], "lead.genuine": [0], "tail.fake": [0], "tail.genuine": [1],
              "verdict.fake": [1], "verdict.genuine": [0], "summary.customer": [0], "cigarette.fake": [0]}
DEMO_WORDS = ["3件", "1件", "香烟：", "邮票：", "文字不对", "封条不对"]


def mood(pool):
    if any(word in pool for word in CROSS_WORDS):
        return CROSS
    if any(word in pool for word in UNEASY_WORDS):
        return UNEASY
    if any(word in pool for word in SOFT_WORDS):
        return SOFT
    return HIGH


def fragments(text):
    """Literal fragments of one entry; a placeholder leaves a hole for a count clip.

    When the game appends extra counts it turns the final full stop into a comma ("...件有问题，另有
    异常 2 件"), so that ending is listed as well.
    """
    text = str(text)
    parts = [part.strip() for part in PLACEHOLDER.split(text) if part.strip()]
    if "{" in text and text.rstrip().endswith("。"):
        parts += [part.strip() for part in PLACEHOLDER.split(text.rstrip()[:-1] + "，") if part.strip()]
    # Splitting a template on its placeholders can leave a bare "。"/"，"/"：" as a
    # fragment (price templates punctuate after a placeholder). Never synthesize punctuation:
    # the voice planner already turns it into a pause; a clip for "。" would literally be
    # spoken at the end of a bubble. A pool entry that is itself "……" stays, because it is
    # the intended utterance there.
    if len(parts) > 1:
        parts = [part for part in parts if any(ch not in "，。、：；！？…" for ch in part)]
    return parts


def plan(demo=False):
    entries, seen = [], set()

    def add(text, emotion, source):
        text = text.strip()
        if text and text not in seen:
            seen.add(text)
            entries.append((text, emotion, source))

    folders = [TEXT] + sorted(path for path in (TEXT / "characters").glob("*") if path.is_dir())
    for folder in folders:
        for name in FILES:
            path = folder / name
            if not path.is_file():
                continue
            for pool, texts in json.loads(path.read_text(encoding="utf-8"))["pools"].items():
                if pool.startswith("merchant."):
                    continue
                for index, text in enumerate(texts):
                    if demo and (pool not in DEMO_POOLS or index not in DEMO_POOLS[pool]):
                        continue
                    if text in ORIGINAL_TEXTS:
                        continue
                    for part in fragments(text):
                        add(part, mood(pool), f"{pool}[{index}]")
    words = DEMO_WORDS if demo else (
        LABELS + NAMES + GLUE + NUMBERS + PRICE_WORDS + [FRAGMENT.match(word).group(0) for line in FALLBACK for word in FRAGMENT.findall(line)]
        + [f"{n}件" for n in range(MAX_COUNT + 1)] + [str(n) for n in range(101)])
    for text in words:
        add(text, HIGH, "word")
    return [{"id": hashlib.sha1(text.encode("utf-8")).hexdigest()[:12], "text": text, "emo": emotion, "source": source}
            for text, emotion, source in entries]


def synth(plan_path, out, pace):
    sys_path = INDEXTTS_DIR
    import sys
    sys.path.insert(0, sys_path)
    out.mkdir(parents=True, exist_ok=True)
    items = json.loads(Path(plan_path).read_text(encoding="utf-8"))
    todo = [item for item in items if not (out / f"{item['id']}.wav").exists()]
    print(f"{len(items)} clips planned, {len(todo)} to synthesize", flush=True)
    if not todo:
        return
    import torch
    from indextts.infer_v2_5 import IndexTTS2

    root = Path(sys_path) / "checkpoints"
    started = time.time()
    tts = IndexTTS2(cfg_path=str(root / "config.yaml"), model_dir=str(root), use_bf16=True)
    print(f"model loaded in {time.time() - started:.0f}s", flush=True)
    for done, item in enumerate(todo, start=1):
        started = time.time()
        tts.infer(spk_audio_prompt=VOICE_REFERENCE, text=item["text"], output_path=str(out / f"{item['id']}.wav"),
                  lang="ZH", emo_vector=item["emo"], duration_factor=pace, verbose=False)
        print(f"{done}/{len(todo)} {item['id']} {item['text']!r} {time.time() - started:.0f}s "
              f"vram {torch.cuda.max_memory_allocated() / 1e9:.2f}GB", flush=True)


def tighten(samples, rate):
    """Cut what IndexTTS pads and draws out: silence at both ends, and any pause longer than a breath.

    Level is judged on 20 ms frames at -40 dBFS, so a stray click at the very end no longer pins
    the tail in place. A silence inside a clip longer than 160 ms is the model resting between
    syllables of one word; 90 ms of it is kept so the join does not click.
    """
    import numpy as np
    frame = int(rate * 0.02)
    frames = len(samples) // frame
    if frames == 0:
        return samples
    level = np.sqrt(np.mean(samples[:frames * frame].reshape(frames, frame) ** 2, axis=1))
    voiced = np.flatnonzero(level > 0.01)
    if voiced.size == 0:
        return samples[:0]
    start = max(voiced[0] * frame - int(rate * 0.03), 0)
    end = min((voiced[-1] + 1) * frame + int(rate * 0.09), len(samples))
    samples = samples[start:end]
    quiet = level[voiced[0]:voiced[-1] + 1] <= 0.01
    runs, open_run = [], None
    for index, is_quiet in enumerate(quiet):
        if is_quiet and open_run is None:
            open_run = index
        elif not is_quiet and open_run is not None:
            runs.append((open_run, index))
            open_run = None
    keep_ms, fade = int(rate * 0.045), int(rate * 0.005)
    pieces, cursor = [], 0
    for begin, stop in runs:
        if stop - begin <= 8:                      # 160 ms or less: a natural pause
            continue
        cut_from = begin * frame + keep_ms
        cut_to = stop * frame - keep_ms
        if cut_to <= cut_from + fade:
            continue
        pieces.append(samples[cursor:cut_from])
        cursor = cut_to
    pieces.append(samples[cursor:])
    out = []
    for piece in pieces:
        if out and fade > 0 and len(out[-1]) > fade and len(piece) > fade:   # 5 ms crossfade at each join
            ramp = np.linspace(0.0, 1.0, fade, dtype=np.float32)
            out[-1][-fade:] = out[-1][-fade:] * (1.0 - ramp) + piece[:fade] * ramp
            out.append(piece[fade:])
        else:
            out.append(piece)
    return np.concatenate(out) if out else samples


def finish(raw, out, plan_path):
    import numpy as np
    from scipy.io import wavfile
    from scipy.signal import resample_poly

    items = json.loads(Path(plan_path).read_text(encoding="utf-8"))
    clips = out / "clips"
    clips.mkdir(parents=True, exist_ok=True)
    rate_target = 22050
    dictionary = {}
    for item in items:
        source = raw / f"{item['id']}.wav"
        if not source.exists():
            continue
        rate, data = wavfile.read(source)
        if data.dtype == np.int16:
            samples = data.astype(np.float32) / 32768.0
        elif data.dtype == np.int32:
            samples = data.astype(np.float32) / 2147483648.0
        else:
            samples = data.astype(np.float32)
        samples = samples.reshape(-1, data.shape[1]).mean(axis=1) if data.ndim == 2 else samples
        samples = tighten(samples, rate)
        rms = float(np.sqrt(np.mean(samples ** 2))) if samples.size else 0.0
        peak = float(np.abs(samples).max()) if samples.size else 0.0
        gain = min(0.1 / rms, 0.95 / peak) if rms > 0 and peak > 0 else 1.0     # -20 dBFS speech
        samples = samples * gain
        if rate != rate_target:
            divisor = np.gcd(rate, rate_target)
            samples = resample_poly(samples, int(rate_target // divisor), int(rate // divisor))
        wavfile.write(clips / f"{item['id']}.wav", rate_target, np.clip(samples * 32767.0, -32768, 32767).astype("<i2"))
        dictionary[item["text"]] = f"clips/{item['id']}.wav"
    (out / "voice.json").write_text(json.dumps({"version": 1, "rate": rate_target, "clips": dictionary},
                                               ensure_ascii=False, indent=1), encoding="utf-8")
    print(f"finished {len(dictionary)} clips into {out}")


def number_words(value):
    """Natural Chinese number pieces, mirroring VoiceScript.NumberWords."""
    parts = []
    if value == 0:
        return ["0"]
    if value >= 10000:
        parts += number_words(value // 10000)
        parts.append("万")
        value %= 10000
        if value == 0:
            return parts
        if value < 1000:
            parts.append("零")
    if value >= 1000:
        parts += [str(value // 1000), "千"]
        value %= 1000
        if value == 0:
            return parts
        if value < 100:
            parts.append("零")
    if value >= 100:
        parts += [str(value // 100), "百"]
        value %= 100
        if value == 0:
            return parts
        if value < 10:
            parts.append("零")
    if value >= 10:
        parts.append("十" if value < 20 else "零一二三四五六七八九"[value // 10] + "十")
        value %= 10
        if value == 0:
            return parts
    if value > 0:
        parts.append(str(value))
    return parts


def cues(clips, text, missing=None):
    """The cue list the mod builds for a bubble: (clip path, silence before it).

    Mirrors VoiceScript.Plan in src/VoiceScript.cs step for step; tools/check_static.py runs both
    and compares. Tokens left unvoiced are appended to missing when a list is passed in.

    Matching happens on a compact copy (all whitespace removed), because the composer joins two
    halves of one pool entry with a space; whole entries win even when they start with "……".
    A dynamic item name with no clip of its own falls back to a generic word inside it.
    """
    if not clips:
        return []
    keys, fallback, longest = {}, [], 0
    for key in clips:
        compact = re.sub(r"\s+", "", key)
        if not compact:
            continue
        keys[compact] = key
        longest = max(longest, len(compact))
        trimmed = compact.strip("。！？，：；、…")
        if len(trimmed) >= 2 and trimmed != compact:
            fallback.append((trimmed, key))
    fallback.sort(key=lambda pair: (-len(pair[0]), pair[0]))

    source = re.sub(r"\s+", "", text)
    plan, pending, index = [], 0.0, 0

    def gap_after(key):
        return 0.3 if key[-1] in "。！？" else 0.18 if key[-1] in "，：；" else 0.1 if key[-1] in "、…" else 0.05

    while index < len(source):
        char = source[index]
        if char == "-" and index + 1 < len(source) and source[index + 1].isdigit() and "负" in keys:
            plan.append((clips[keys["负"]], pending))
            pending, index = 0.05, index + 1
            continue
        if char.isdigit():
            # A whole count wins ("12" is one clip); above that compose natural number words.
            # This runs before the longest-entry search, or "150" would match "15" and then "0".
            count = re.match(r"\d+件?", source[index:])
            token = count.group(0)
            index += len(token)
            if token in keys:
                plan.append((clips[keys[token]], pending))
                pending = gap_after(keys[token])
                continue
            measure = token.endswith("件")
            digits = token[:-1] if measure else token
            parts = number_words(int(digits)) if digits.isdigit() else []
            if measure:
                parts = parts + ["件"]
            if parts and all(part in keys for part in parts):
                for i, part in enumerate(parts):
                    plan.append((clips[keys[part]], pending if i == 0 else 0.05))
                pending = 0.1 if measure else 0.05
                continue
            if missing is not None:
                missing.append(token)
            continue

        key = None
        for length in range(min(longest, len(source) - index), 0, -1):   # whole pool entry first
            if source[index:index + length] in keys:
                key = keys[source[index:index + length]]
                index += length
                break
        if key is not None:
            plan.append((clips[key], pending))
            pending = gap_after(key)
            continue

        punctuation = "。！？，：；、…".find(char)
        if punctuation >= 0:
            pending = max(pending, 0.3 if punctuation <= 2 else 0.18 if punctuation <= 5 else 0.1)
            index += 1
            continue

        token = re.match(r"\d+件?|[^，。、：；！？…\s]+", source[index:])
        if not token:
            break
        word = token.group(0)
        index += len(word)
        generic = next((original for trimmed, original in fallback if trimmed in word), None)
        if generic is not None:
            plan.append((clips[generic], pending))
            pending = gap_after(generic)
        elif not (word.startswith("（") and word.endswith("）")):
            # A leftover "（200信用点）" is metadata, not speech.
            if missing is not None:
                missing.append(word)
    return plan


def speak(folder, text):
    clips = json.loads((Path(folder) / "voice.json").read_text(encoding="utf-8"))["clips"]
    return cues(clips, text)


def render(folder, cues, target, gap_tail=0.25):
    import numpy as np
    from scipy.io import wavfile

    parts = []
    for path, silence in cues:
        rate, data = wavfile.read(Path(folder) / path)
        parts.append(np.zeros(int(rate * silence), dtype=np.int16))
        parts.append(data)
    rate = wavfile.read(Path(folder) / cues[0][0])[0]
    parts.append(np.zeros(int(rate * gap_tail), dtype=np.int16))
    wavfile.write(target, rate, np.concatenate(parts))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    listing = commands.add_parser("plan")
    listing.add_argument("--out", required=True)
    listing.add_argument("--demo", action="store_true")
    synthesizing = commands.add_parser("synth")
    synthesizing.add_argument("plan")
    synthesizing.add_argument("--out", required=True)
    synthesizing.add_argument("--pace", type=float, default=0.8, help="IndexTTS duration_factor; below 1 speaks faster")
    finishing = commands.add_parser("finish")
    finishing.add_argument("raw")
    finishing.add_argument("--plan", required=True)
    finishing.add_argument("--out", required=True)
    talking = commands.add_parser("speak")
    talking.add_argument("--folder", required=True)
    talking.add_argument("--text", required=True)
    talking.add_argument("--wav")
    args = parser.parse_args()
    if args.command == "plan":
        items = plan(args.demo)
        Path(args.out).write_text(json.dumps(items, ensure_ascii=False, indent=1), encoding="utf-8")
        print(f"{len(items)} fragments -> {args.out}")
    elif args.command == "synth":
        synth(args.plan, Path(args.out), args.pace)
    elif args.command == "speak":
        cues = speak(args.folder, args.text)
        for path, silence in cues:
            print(f"  {silence:4.2f}s  {path}")
        if args.wav:
            render(args.folder, cues, args.wav)
            print(f"-> {args.wav} ({len(cues)} clips)")
    else:
        finish(Path(args.raw), Path(args.out), args.plan)


if __name__ == "__main__":
    main()
