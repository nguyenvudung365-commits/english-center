"""CPU inference from verified local artifacts only."""

import hashlib
import json
import os
import re
import struct
from functools import cache
from pathlib import Path

import numpy as np

os.environ["HF_HUB_OFFLINE"] = "1"
os.environ["TOKENIZERS_PARALLELISM"] = "false"

ASR_SHA256 = "2a166925539a16005f14ff328359f9b9adb9dc4fb631bb3b227526862e93e2ef"
LABELS = {0: "accuracy", 1: "fluency", 2: "prosodic"}
NEGATIONS = re.compile(r"\b(?:not|never|no)\b|n['’]t\b")
UNSAFE = re.compile(
    r"[<>\x00-\x08\x0b\x0c\x0e-\x1f\x7f-\x9f\u200b-\u200f\u202a-\u202e\u2060-\u2069\ufeff]"
)


class InvalidInput(Exception):
    """The input cannot be processed safely."""


def checkpoint(task: str) -> Path:
    path = Path(os.environ[f"AI_{task.upper()}_MODEL"])
    if not path.is_absolute() or not path.is_dir():
        raise ValueError("Local model directory required")
    if task == "asr":
        # Without tokenizer.json faster-whisper may request a remote tokenizer.
        for name in ("tokenizer.json", "config.json", "vocabulary.txt"):
            if not (path / name).is_file():
                raise ValueError("Incomplete ASR checkpoint")
        weights, expected = path / "model.bin", ASR_SHA256
    else:
        summary = json.loads((path.parent / "summary.json").read_text(encoding="utf-8"))
        if summary.get("smoke") is not False:
            raise ValueError("Expected a full training run")
        field = "fine_tuned_sha256" if task == "grammar" else "weights_sha256"
        weights, expected = path / "model.safetensors", summary.get(field)
    with weights.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != expected:
            raise ValueError("Checkpoint mismatch")
    return path


@cache
def load(task: str):
    path = checkpoint(task)
    if task == "asr":
        from faster_whisper import WhisperModel

        return WhisperModel(
            str(path), device="cpu", compute_type="int8", cpu_threads=2, local_files_only=True
        )

    import torch
    from transformers import (
        T5ForConditionalGeneration,
        T5Tokenizer,
        Wav2Vec2FeatureExtractor,
        WavLMForSequenceClassification,
    )

    torch.set_num_threads(2)
    if task == "grammar":
        processor, model = T5Tokenizer, T5ForConditionalGeneration
    else:
        processor, model = Wav2Vec2FeatureExtractor, WavLMForSequenceClassification
    inputs = processor.from_pretrained(path, local_files_only=True)
    network, info = model.from_pretrained(
        path, local_files_only=True, use_safetensors=True, output_loading_info=True
    )
    if any(info.values()):
        raise ValueError("Incomplete model weights")
    return inputs, network.eval()


def correct(text: str) -> str:
    tokenizer, model = load("grammar")
    encoded = tokenizer("gec: " + text, return_tensors="pt", verbose=False)
    if len(encoded["input_ids"][0]) > 128:
        # Keep the training window without discarding the end of long submissions.
        breaks = list(re.finditer(r"(?<=[.!?])\s+", text)) or list(re.finditer(r"\s+", text))
        if not breaks:
            raise InvalidInput
        split = min(breaks, key=lambda match: abs(match.start() - len(text) // 2))
        return correct(text[: split.start()]) + split.group() + correct(text[split.end() :])
    tokens = model.generate(**encoded, num_beams=1, do_sample=False, max_new_tokens=160)[0]
    if tokens[-1] != 1:  # T5 EOS; never return a cutoff as a complete correction.
        raise InvalidInput
    result = tokenizer.decode(tokens, skip_special_tokens=True).strip()
    if not result:
        raise InvalidInput
    return result


def transcribe(samples: np.ndarray) -> str:
    segments, _ = load("asr").transcribe(
        samples, language="en", beam_size=1, vad_filter=True, condition_on_previous_text=False
    )
    return " ".join(segment.text.strip() for segment in segments)


def predict(samples: np.ndarray) -> tuple[list[float], dict[int, str]]:
    extractor, model = load("pronunciation")
    import torch

    with torch.inference_mode():
        inputs = extractor(samples, sampling_rate=16000, return_tensors="pt")
        return model(**inputs).logits[0].tolist(), model.config.id2label


def scores(samples: np.ndarray) -> dict:
    logits, labels = predict(samples)
    if len(logits) == 1 and labels in ({0: "LABEL_0"}, {0: "accuracy"}):
        names = ["accuracy"]
    elif len(logits) == 3 and labels == LABELS:
        names = list(LABELS.values())
    else:
        raise ValueError("Unexpected classifier")
    if not np.isfinite(logits).all():
        raise ValueError("Invalid model output")
    values = np.clip(logits, 0, 1) * 10
    return {
        "model": "wavlm-base-plus",
        "fluency": None,
        "prosodic": None,
        **dict(zip(names, values.tolist(), strict=True)),
    }


def decode_wav(data: bytes) -> np.ndarray:
    """Validate RIFF chunk sizes and exact bit depth before interpreting PCM."""
    if (
        data[:4] != b"RIFF"
        or data[8:12] != b"WAVE"
        or int.from_bytes(data[4:8], "little") != len(data) - 8
    ):
        raise InvalidInput
    offset, formatted, samples = 12, False, None
    while offset + 8 <= len(data):
        tag, size = struct.unpack_from("<4sI", data, offset)
        start = offset + 8
        offset = start + size + size % 2
        if offset > len(data):
            raise InvalidInput
        if tag == b"fmt ":
            if (
                formatted
                or size < 16
                or struct.unpack_from("<HHIIHH", data, start) != (1, 1, 16000, 32000, 2, 16)
            ):
                raise InvalidInput
            formatted = True
        elif tag == b"data":
            if not formatted or samples is not None or size % 2 or not 800 <= size <= 960000:
                raise InvalidInput
            samples = np.frombuffer(data, dtype="<i2", count=size // 2, offset=start)
    if offset != len(data) or samples is None or samples.std() < 32:
        raise InvalidInput
    return samples.astype(np.float32) / 32768


def run(task: str, payload: bytes | str) -> dict:
    if isinstance(payload, str):
        text = correct(payload).strip()
        if NEGATIONS.findall(payload.lower()) != NEGATIONS.findall(text.lower()):
            raise InvalidInput
        field, name = "correctedText", "gec-t5-small"
    else:
        samples = decode_wav(payload)
        if task == "pronunciation":
            return scores(samples)
        text = transcribe(samples).strip()
        field, name = "text", "whisper-base.en"
    if not text or len(text) > 6000 or UNSAFE.search(text):
        raise InvalidInput
    return {field: text, "model": name}
