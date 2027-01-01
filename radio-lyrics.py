"""Local word timestamps for Radio Files. pip install faster-whisper==1.2.1 av==16.1.0 mutagen==1.48.1"""
import argparse
import base64
import os
from pathlib import Path
import shutil
import struct
import tempfile
from mutagen.id3 import TXXX
from mutagen.wave import WAVE
from mutagen.mp3 import MP3
from mutagen.oggvorbis import OggVorbis

KEY = "RADIOFILES_WORDS"
TYPES = {".mp3": MP3, ".wav": WAVE, ".ogg": OggVorbis}


def encode(segments):
    data = bytearray()
    last = -1
    count = 0
    for segment in segments:
        new_line = True
        for word in segment.words or ():
            text = " ".join(word.word.replace("§", "").split())
            if not text:
                continue
            start = max(last, 0, round(word.start * 1000))
            end = max(start + 1, round(word.end * 1000))
            token = text.encode("utf-8")
            if len(token) > 127 or end > 86400000 or count >= 2000:
                raise ValueError("Слишком длинное слово или запись")
            data.extend(struct.pack(">IIB", start, end, len(token) | (128 if new_line else 0)))
            data.extend(token)
            count += 1
            last = start
            new_line = False
    if not count:
        raise ValueError("Слова не распознаны")
    if len(data) > 23000:
        raise ValueError("Текст превышает 23000 байт")
    return "RFW1:" + base64.b64encode(data).decode("ascii") + ":"


def save(source, dest, tag):
    kind = TYPES[source.suffix.lower()]
    if dest.exists() or dest.is_symlink():
        raise FileExistsError(dest)
    dest.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=dest.parent) as tmp:
        path = Path(tmp) / source.name
        shutil.copyfile(source, path)
        audio = kind(path)
        if audio.tags is None:
            audio.add_tags()
        if kind is OggVorbis:
            audio[KEY] = [tag]
            audio.save()
        else:
            audio.tags.add(TXXX(encoding=3, desc=KEY, text=[tag]))
            audio.save(v2_version=4)
        verify = kind(path)
        stored = verify[KEY] if kind is OggVorbis else verify.tags["TXXX:" + KEY].text
        if stored != [tag]:
            raise IOError("Не удалось проверить метаданные")
        # Atomic publication without replacing an existing file.
        try:
            os.link(path, dest)
        except FileExistsError:
            raise
        except OSError:
            with dest.open("xb") as out, path.open("rb") as src:
                shutil.copyfileobj(src, out)


def main():
    parser = argparse.ArgumentParser(description="Сохранить копию с таймингами слов для Radio Files")
    parser.add_argument("files", nargs="+", type=Path)
    parser.add_argument("--model", default="small", help="Папка локальной модели faster-whisper или её размер")
    parser.add_argument("--language", default="auto")
    parser.add_argument("--out", type=Path)
    args = parser.parse_args()
    from faster_whisper import WhisperModel
    model = None
    failed = False
    for source in args.files:
        try:
            if source.suffix.lower() not in TYPES or not source.is_file():
                raise ValueError("Нужен локальный MP3, OGG Vorbis или WAV PCM")
            dest = (args.out or source.parent) / (source.stem + ".words" + source.suffix)
            if dest.exists():
                raise FileExistsError(dest)
            TYPES[source.suffix.lower()](source)  # Reject unrelated containers before decoding.
            if model is None:
                model = WhisperModel(args.model, device="cpu", compute_type="int8",
                                     cpu_threads=3, local_files_only=Path(args.model).is_dir())
            with source.open("rb") as stream:
                segments, _ = model.transcribe(stream, word_timestamps=True,
                    language=None if args.language == "auto" else args.language,
                    condition_on_previous_text=False, beam_size=3)
                tag = encode(segments)
            save(source, dest, tag)
            print(dest)
        except Exception as exc:
            print(f"{source} — {exc}")
            failed = True
    raise SystemExit(int(failed))


if __name__ == "__main__":
    main()
