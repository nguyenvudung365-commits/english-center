import hashlib
import io
import json
import os
import tarfile
import threading
import wave
from pathlib import Path
from types import SimpleNamespace

import numpy as np
import pytest
from fastapi.testclient import TestClient

import inference
import main


@pytest.fixture
def client(monkeypatch):
    monkeypatch.setenv("AI_API_KEY", "test-only")
    with TestClient(main.app, headers={"X-AI-Key": "test-only"}) as http:
        yield http


def wav(count=16000, rate=16000, channels=1, width=2, volume=4000):
    buf = io.BytesIO()
    with wave.open(buf, "wb") as stream:
        stream.setparams((channels, width, rate, 0, "NONE", ""))
        stream.writeframes((np.sin(np.arange(count * channels)) * volume).astype("<i2").tobytes())
    return buf.getvalue()


def audio(client, path, body):
    return client.post(path, content=body, headers={"Content-Type": "audio/wav"})


@pytest.mark.parametrize("path", ["/grammar", "/transcribe", "/pronunciation"])
def test_auth_before_parsing(client, path, monkeypatch):
    assert client.post(path, headers={"X-AI-Key": "wrong"}).status_code == 401
    assert client.post(path, headers=[("X-AI-Key", "test-only")] * 2).status_code == 401
    del client.headers["X-AI-Key"]
    assert client.post(path).status_code == 401
    monkeypatch.delenv("AI_API_KEY")
    assert client.post(path).status_code == 503
    monkeypatch.setenv("AI_API_KEY", "   ")
    assert client.post(path).status_code == 503


@pytest.mark.parametrize(
    "payload",
    [
        {},
        [],
        {"text": None},
        {"text": 123},
        {"text": ""},
        {"text": " "},
        {"text": "secret" * 501},
        {"text": ["secret"]},
        {"text": "secret\x00"},
        {"text": "ok", "extra": "secret"},
        {"text": "\u200b"},
    ],
)
def test_invalid_grammar(client, payload):
    response = client.post("/grammar", json=payload)
    assert response.status_code == 422
    assert "secret" not in response.text


def test_bad_json_and_content_type(client):
    response = client.post(
        "/grammar", content=b'{"secret":', headers={"Content-Type": "application/json"}
    )
    assert response.status_code == 422 and "secret" not in response.text
    assert client.post("/pronunciation", json={}).status_code == 415
    assert audio(client, "/transcribe", iter([b"x" * 10485760, b"x"])).status_code == 413
    assert client.post("/grammar", json={"text": "x" * 70000}).status_code == 413


@pytest.mark.parametrize("text", ["I", "It's me; '你好' 😀", "word " * 600])
def test_grammar(client, monkeypatch, text):
    monkeypatch.setattr(inference, "correct", lambda value: value)
    assert client.post("/grammar", json={"text": text}).json() == {
        "correctedText": text.strip(),
        "model": "gec-t5-small",
    }


@pytest.mark.parametrize(
    "output", ["", "   ", "<b>not</b>", "not\x00", "He likes it.", "not " + "x" * 6001]
)
def test_reject_unsafe_corrections(client, monkeypatch, output):
    monkeypatch.setattr(inference, "correct", lambda _: output)
    assert client.post("/grammar", json={"text": "He does not like it."}).status_code == 422


@pytest.mark.parametrize(
    "body",
    [
        b"",
        b"not a wave",
        wav(0),
        wav(10),
        wav(480001),
        wav(rate=8000),
        wav(channels=2),
        wav(width=1),
        wav(volume=0),
        wav(volume=1),
        wav()[:-1],
        wav()[:34] + b"\x0f" + wav()[35:],
    ],
    ids=[
        "empty",
        "garbage",
        "no-frames",
        "short",
        "long",
        "rate",
        "stereo",
        "8bit",
        "silence",
        "quiet",
        "truncated",
        "15bit",
    ],
)
def test_reject_invalid_wav(client, body):
    assert audio(client, "/pronunciation", body).status_code == 422


def test_transcription(client, monkeypatch):
    def transcribe(samples):
        assert samples.dtype == np.float32 and samples.shape == (480000,)
        assert np.max(samples) == pytest.approx(3999 / 32768)
        return " Hello. "

    monkeypatch.setattr(inference, "transcribe", transcribe)
    assert audio(client, "/transcribe", wav(480000)).json() == {
        "text": "Hello.",
        "model": "whisper-base.en",
    }
    monkeypatch.setattr(inference, "transcribe", lambda _: "")
    assert audio(client, "/transcribe", wav()).status_code == 422
    monkeypatch.setattr(inference, "transcribe", lambda _: "\u200b")
    assert audio(client, "/transcribe", wav()).status_code == 422


LABELS = {0: "accuracy", 1: "fluency", 2: "prosodic"}


@pytest.mark.parametrize(
    "logits,labels,expected",
    [
        ([0.75], {0: "LABEL_0"}, [7.5, None, None]),
        ([-0.1, 0.6, 1.5], LABELS, [0, 6, 10]),
    ],
)
def test_scores(client, monkeypatch, logits, labels, expected):
    monkeypatch.setattr(inference, "predict", lambda _: (logits, labels))
    assert audio(client, "/pronunciation", wav()).json() == {
        **dict(zip(LABELS.values(), expected, strict=True)),
        "model": "wavlm-base-plus",
    }


@pytest.mark.parametrize(
    "logits,labels",
    [
        ([float("nan")], {0: "LABEL_0"}),
        ([float("inf")], {0: "accuracy"}),
        ([0.5, 0.2], LABELS),
        ([0.6], {0: "fluency"}),
        ([0.2] * 3, {**LABELS, 2: "other"}),
    ],
)
def test_invalid_scores(client, monkeypatch, logits, labels):
    monkeypatch.setattr(inference, "predict", lambda _: (logits, labels))
    assert audio(client, "/pronunciation", wav()).status_code == 503


@pytest.mark.parametrize(
    "task,field", [("grammar", "fine_tuned_sha256"), ("pronunciation", "weights_sha256")]
)
def test_checkpoint(tmp_path, monkeypatch, task, field):
    model = tmp_path / "model"
    model.mkdir()
    key = f"AI_{task.upper()}_MODEL"
    monkeypatch.setenv(key, str(model))
    (model / "model.safetensors").write_bytes(b"weights")
    digest = hashlib.sha256(b"weights").hexdigest()
    summary = tmp_path / "summary.json"
    for item in [{field: digest}, {"smoke": True, field: digest}, {"smoke": False, field: "bad"}]:
        summary.write_text(json.dumps(item))
        with pytest.raises(ValueError):
            inference.checkpoint(task)
    summary.write_text(json.dumps({"smoke": False, field: digest}))
    assert inference.checkpoint(task) == model


def test_missing_models_and_safe_failure(client, monkeypatch, caplog):
    inference.load.cache_clear()
    for task in ("GRAMMAR", "ASR", "PRONUNCIATION"):
        monkeypatch.delenv(f"AI_{task}_MODEL", raising=False)
    assert audio(client, "/pronunciation", wav()).status_code == 503
    assert audio(client, "/transcribe", wav()).status_code == 503
    response = client.post("/grammar", json={"text": "Private message."})
    assert response.status_code == 503
    assert "Private message" not in response.text + caplog.text
    assert "AI_GRAMMAR_MODEL" not in response.text


def test_reject_upload_when_busy(client, monkeypatch):
    monkeypatch.setattr(main, "UPLOADS", threading.BoundedSemaphore(0))
    assert audio(client, "/transcribe", b"invalid").status_code == 503


def test_timeout_holds_capacity(client, monkeypatch):
    release = threading.Event()
    monkeypatch.setattr(main, "TIMEOUT", 0.1)
    monkeypatch.setattr(inference, "correct", lambda _: release.wait(5) and "done")
    try:
        assert client.post("/grammar", json={"text": "Hello"}).status_code == 504
        assert audio(client, "/transcribe", wav()).status_code == 503
    finally:
        release.set()
        main.POOL.submit(lambda: None).result(timeout=5)


def test_asr_requires_local_tokenizer(tmp_path, monkeypatch):
    monkeypatch.setenv("AI_ASR_MODEL", str(tmp_path))
    with pytest.raises(ValueError, match="Incomplete ASR"):
        inference.checkpoint("asr")


def test_corrupt_chunk():
    raw = wav()
    with pytest.raises(inference.InvalidInput):
        inference.decode_wav(raw[:40] + (999999).to_bytes(4, "little") + raw[44:])


def test_long_correction_no_truncation(monkeypatch):
    class Tokenizer:
        def __call__(self, text, **kwargs):
            return {"input_ids": [text.split()]}

        def decode(self, ids, **kwargs):
            return " ".join(ids[1:-1])

    def generate(input_ids, **kwargs):
        assert len(input_ids[0]) <= 128
        return [input_ids[0] + [1]]

    monkeypatch.setattr(
        inference, "load", lambda _: (Tokenizer(), SimpleNamespace(generate=generate))
    )
    source = "Hello world. " * 200
    assert inference.correct(source.strip()) == source.strip()


@pytest.mark.skipif(not os.getenv("AI_SMOKE_AUDIO"), reason="requires local checkpoints and speech")
def test_real_inference(client):
    path = Path(os.environ["AI_SMOKE_AUDIO"])
    if path.name.endswith(".tar.gz"):
        with tarfile.open(path) as archive:
            member = next(
                m
                for m in archive
                if m.isfile() and m.name.lower().endswith(".wav") and 80000 < m.size < 180000
            )
            speech = archive.extractfile(member).read()
    else:
        speech = path.read_bytes()
    grammar = client.post("/grammar", json={"text": "She go to school every day."})
    assert (
        grammar.status_code == 200
        and grammar.json()["correctedText"] == "She goes to school every day."
    )
    transcript = audio(client, "/transcribe", speech)
    assert transcript.status_code == 200 and transcript.json()["text"].strip()
    score = audio(client, "/pronunciation", speech)
    assert score.status_code == 200 and 0 <= score.json()["accuracy"] <= 10
    assert (score.json()["fluency"] is None) == (score.json()["prosodic"] is None)
