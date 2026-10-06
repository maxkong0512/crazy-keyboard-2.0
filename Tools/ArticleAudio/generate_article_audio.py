#!/usr/bin/env python3
"""Generate per-sentence, multi-voice audio for Crazy Keyboard 2.0 articles.

Uses Volcengine/Doubao TTS V3 HTTP Chunked API. Each sentence is requested
separately so the generated files map directly to the article sentence list.

Examples:
  # New console API Key, cloned voice / ICL 2.0
  python3 generate_article_audio.py article.json \
      --output ./server-audio \
      --voice narrator=S_5OtmmCCg2

  # Legacy console App ID + Access Key
  python3 generate_article_audio.py article.json \
      --output ./server-audio \
      --voice narrator=S_5OtmmCCg2 \
      --auth-mode app-access-key

Credentials are read only from environment variables:
  New console: VOLCENGINE_API_KEY
  Legacy console: VOLCENGINE_APP_ID and VOLCENGINE_ACCESS_KEY
  VOLCENGINE_ACCESS_TOKEN is accepted as a backwards-compatible alias for
  VOLCENGINE_ACCESS_KEY.

The default resource is seed-icl-2.0, which is the Volcengine cloned-voice
(ICL 2.0) resource required by voices such as S_5OtmmCCg2.
"""
from __future__ import annotations

import argparse
import base64
import json
import os
import sys
import time
import uuid
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Tuple
from urllib import request
from urllib.error import HTTPError, URLError

V3_ENDPOINT = "https://openspeech.bytedance.com/api/v3/tts/unidirectional"
DEFAULT_RESOURCE_ID = "seed-icl-2.0"


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Generate Crazy Keyboard sentence audio")
    parser.add_argument("json_path", type=Path)
    parser.add_argument(
        "--output", type=Path, required=True,
        help="Root directory for article audio folders",
    )
    parser.add_argument(
        "--voice", action="append", required=True, metavar="VOICE_ID=SPEAKER_ID",
        help="Repeat for each voice, e.g. narrator=S_5OtmmCCg2",
    )
    parser.add_argument(
        "--endpoint", default=os.getenv("VOLCENGINE_TTS_ENDPOINT", V3_ENDPOINT),
        help="V3 HTTP endpoint (default: %(default)s)",
    )
    parser.add_argument(
        "--resource-id", default=os.getenv("VOLCENGINE_RESOURCE_ID", DEFAULT_RESOURCE_ID),
        help="X-Api-Resource-Id (default: %(default)s)",
    )
    parser.add_argument(
        "--auth-mode", choices=("auto", "api-key", "app-access-key"), default="auto",
        help="Authentication mode; auto prefers VOLCENGINE_API_KEY",
    )
    parser.add_argument(
        "--encoding", choices=("mp3", "ogg_opus", "pcm"), default="mp3",
        help="V3 audio format; mp3 is the safest Unity/StreamingAssets default",
    )
    parser.add_argument("--sample-rate", type=int, default=24000)
    parser.add_argument(
        "--speech-rate", type=int, default=0,
        help="V3 speech rate in [-50, 100]; 0 is normal speed",
    )
    parser.add_argument("--loudness-rate", type=int, default=0)
    parser.add_argument("--retry", type=int, default=2)
    parser.add_argument("--dry-run", action="store_true")
    return parser.parse_args()


def parse_voices(values: List[str]) -> List[Tuple[str, str]]:
    result: List[Tuple[str, str]] = []
    for value in values:
        if "=" not in value:
            raise ValueError("--voice must use VOICE_ID=SPEAKER_ID: " + value)
        voice_id, speaker_id = value.split("=", 1)
        voice_id, speaker_id = voice_id.strip(), speaker_id.strip()
        if not voice_id or not speaker_id:
            raise ValueError("--voice contains an empty id or speaker ID: " + value)
        result.append((voice_id, speaker_id))
    return result


def load_article(path: Path) -> dict:
    with path.open("r", encoding="utf-8") as handle:
        article = json.load(handle)
    article_id = article.get("articleId")
    sentences = article.get("sentences")
    if not article_id or not isinstance(sentences, list) or not sentences:
        raise ValueError("JSON must contain articleId and a non-empty sentences array")
    for index, sentence in enumerate(sentences):
        if not isinstance(sentence, dict) or not str(sentence.get("text", "")).strip():
            raise ValueError(f"sentences[{index}] has no usable text")
    return article


def build_intro_text(article: dict) -> str:
    """Build the first spoken item from article metadata."""
    title = str(article.get("title", "")).strip()
    author = str(article.get("authorName", "")).strip()
    dynasty = str(article.get("dynasty", "")).strip()
    if not title and not author and not dynasty:
        raise ValueError("JSON must contain at least one of title, authorName, or dynasty")

    parts = []
    if title:
        parts.append("《" + title + "》")
    if author:
        parts.append("作者：" + author)
    if dynasty:
        parts.append("朝代：" + dynasty)
    return "，".join(parts) + "。"


def build_audio_entries(article: dict) -> List[dict]:
    """Return audio entries: metadata at index 0, body sentences at index + 1."""
    entries = [{
        "sentenceIndex": 0,
        "startArticleIndex": -1,
        "endArticleIndex": -1,
        "text": build_intro_text(article),
        "audioRole": "intro",
    }]
    for body_index, sentence in enumerate(article["sentences"]):
        entries.append({
            "sentenceIndex": body_index + 1,
            "startArticleIndex": sentence.get("startArticleIndex", -1),
            "endArticleIndex": sentence.get("endArticleIndex", -1),
            "text": str(sentence["text"]),
            "audioRole": "body",
        })
    return entries


def build_headers(resource_id: str, auth_mode: str) -> Dict[str, str]:
    """Build V3 headers without ever printing credential values."""
    api_key = os.getenv("VOLCENGINE_API_KEY")
    app_id = os.getenv("VOLCENGINE_APP_ID")
    access_key = os.getenv("VOLCENGINE_ACCESS_KEY") or os.getenv("VOLCENGINE_ACCESS_TOKEN")

    if auth_mode == "api-key" or (auth_mode == "auto" and api_key):
        if not api_key:
            raise RuntimeError("VOLCENGINE_API_KEY is not set")
        headers = {"X-Api-Key": api_key}
    else:
        if not app_id or not access_key:
            raise RuntimeError(
                "Set VOLCENGINE_API_KEY, or set VOLCENGINE_APP_ID and "
                "VOLCENGINE_ACCESS_KEY (VOLCENGINE_ACCESS_TOKEN is also accepted)."
            )
        headers = {
            "X-Api-App-Id": app_id,
            "X-Api-Access-Key": access_key,
        }

    headers.update({
        "Content-Type": "application/json",
        "X-Api-Resource-Id": resource_id,
        "X-Api-Request-Id": str(uuid.uuid4()),
    })
    return headers


def iter_json_objects(chunks: Iterable[bytes]) -> Iterable[dict]:
    """Decode concatenated/newline-delimited JSON objects from a chunked body."""
    decoder = json.JSONDecoder()
    buffer = ""
    for chunk in chunks:
        buffer += chunk.decode("utf-8")
        while buffer:
            buffer = buffer.lstrip()
            if not buffer:
                break
            try:
                value, end = decoder.raw_decode(buffer)
            except json.JSONDecodeError:
                break
            buffer = buffer[end:]
            if isinstance(value, dict):
                yield value
    if buffer.strip():
        raise RuntimeError("Volcengine returned incomplete JSON data")


def request_audio(
    endpoint: str,
    resource_id: str,
    auth_mode: str,
    speaker_id: str,
    text: str,
    encoding: str,
    sample_rate: int,
    speech_rate: int,
    loudness_rate: int,
    retries: int,
) -> Tuple[bytes, float]:
    if not -50 <= speech_rate <= 100:
        raise ValueError("--speech-rate must be between -50 and 100")
    if not -50 <= loudness_rate <= 100:
        raise ValueError("--loudness-rate must be between -50 and 100")
    if sample_rate not in (8000, 16000, 22050, 24000, 32000, 44100, 48000):
        raise ValueError("--sample-rate is not supported by Volcengine V3")

    payload = {
        "user": {"uid": "crazy-keyboard-2.0"},
        "req_params": {
            "text": text,
            "speaker": speaker_id,
            "audio_params": {
                "format": encoding,
                "sample_rate": sample_rate,
                "speech_rate": speech_rate,
                "loudness_rate": loudness_rate,
            },
        },
    }
    body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
    last_error: Optional[Exception] = None

    for attempt in range(retries + 1):
        try:
            headers = build_headers(resource_id, auth_mode)
            req = request.Request(endpoint, data=body, method="POST", headers=headers)
            audio_parts: List[bytes] = []
            error_messages: List[str] = []
            completed = False
            with request.urlopen(req, timeout=120) as response:
                for item in iter_json_objects(iter(lambda: response.read(64 * 1024), b"")):
                    code = item.get("code")
                    if code not in (0, 20000000, None):
                        error_messages.append(
                            f"code={code} message={item.get('message', '')}"
                        )
                        continue
                    data = item.get("data")
                    if isinstance(data, str) and data:
                        audio_parts.append(base64.b64decode(data))
                    if code == 20000000:
                        completed = True

            if error_messages:
                raise RuntimeError("; ".join(error_messages))
            if not audio_parts:
                raise RuntimeError("Volcengine returned no audio data")
            if not completed:
                raise RuntimeError("Volcengine stream ended before the success event")
            return b"".join(audio_parts), 0.0
        except (HTTPError, URLError, OSError, ValueError, RuntimeError, json.JSONDecodeError) as exc:
            last_error = exc
            if attempt < retries:
                time.sleep(2 ** attempt)
    raise RuntimeError(str(last_error))


def audio_extension(encoding: str) -> str:
    return "ogg" if encoding == "ogg_opus" else encoding


def main() -> int:
    args = parse_args()
    try:
        article = load_article(args.json_path)
        voices = parse_voices(args.voice)
    except (OSError, ValueError, json.JSONDecodeError) as exc:
        print(f"[ERROR] {exc}", file=sys.stderr)
        return 2

    if not args.dry_run:
        try:
            build_headers(args.resource_id, args.auth_mode)
        except RuntimeError as exc:
            print(f"[ERROR] {exc}", file=sys.stderr)
            return 2

    article_id = article["articleId"]
    audio_entries = build_audio_entries(article)
    article_root = args.output / article_id
    catalog = {
        "schemaVersion": 2,
        "articleId": article_id,
        "title": article.get("title", ""),
        "introText": audio_entries[0]["text"],
        "bodySentenceAudioOffset": 1,
        "defaultVoiceId": voices[0][0],
        "resourceId": args.resource_id,
        "voices": [],
    }
    failed = 0
    extension = audio_extension(args.encoding)

    for voice_id, speaker_id in voices:
        voice_root = article_root / voice_id
        voice_root.mkdir(parents=True, exist_ok=True)
        voice_failed = False
        manifest = {
            "schemaVersion": 2,
            "articleId": article_id,
            "voiceId": voice_id,
            "speakerId": speaker_id,
            "resourceId": args.resource_id,
            "audioFormat": args.encoding,
            "introText": audio_entries[0]["text"],
            "introAudioFile": f"sentence_0000.{extension}",
            "bodySentenceAudioOffset": 1,
            "sentences": [],
        }
        for entry in audio_entries:
            index = entry["sentenceIndex"]
            text = entry["text"]
            audio_name = f"sentence_{index:04d}.{extension}"
            audio_path = voice_root / audio_name
            status = "ready"
            duration = 0.0
            if audio_path.exists():
                print(f"[SKIP] {voice_id} sentence={index} exists: {audio_path}")
            elif args.dry_run:
                status = "missing"
                voice_failed = True
                print(f"[DRY-RUN] {voice_id} sentence={index}: {text}")
            else:
                try:
                    data, duration = request_audio(
                        args.endpoint,
                        args.resource_id,
                        args.auth_mode,
                        speaker_id,
                        text,
                        args.encoding,
                        args.sample_rate,
                        args.speech_rate,
                        args.loudness_rate,
                        args.retry,
                    )
                    audio_path.write_bytes(data)
                    print(f"[OK] {voice_id} sentence={index}: {audio_path}")
                except (RuntimeError, ValueError) as exc:
                    status = "failed"
                    failed += 1
                    voice_failed = True
                    print(f"[FAILED] {voice_id} sentence={index}: {exc}", file=sys.stderr)
            manifest["sentences"].append({
                "sentenceIndex": index,
                "startArticleIndex": entry["startArticleIndex"],
                "endArticleIndex": entry["endArticleIndex"],
                "text": text,
                "audioRole": entry["audioRole"],
                "audioFile": audio_name,
                "durationSeconds": duration,
                "status": status,
            })

        (voice_root / "manifest.json").write_text(
            json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
        )
        catalog["voices"].append({
            "voiceId": voice_id,
            "displayName": voice_id,
            "voiceType": speaker_id,
            "manifestUrl": f"{voice_id}/manifest.json",
            "enabled": not voice_failed,
        })

    article_root.mkdir(parents=True, exist_ok=True)
    (article_root / "audio-catalog.json").write_text(
        json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
