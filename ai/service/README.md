# Local inference service

Run from `ai/service` in a Python 3.12 environment. Install `python -m pip install -r requirements.txt` (a matching CPU-only PyTorch wheel is sufficient). Supply `AI_API_KEY` privately to this process and the .NET proxy. Use the same high-entropy ASCII secret on both sides; never send it to the browser.

In the .NET API environment set `AiPractice__ApiKey` to the same value as `AI_API_KEY` in Python. `AiPractice__BaseUrl` defaults to `http://127.0.0.1:8011/` when both processes are on one host. The standard Compose stack does not include inference. For separate hosts, use a private HTTPS endpoint and pass both settings to the API container; its loopback points to itself. Do not put secrets in the frontend.

Example PowerShell setup with existing local artifacts, after setting the secret:

```powershell
$root = 'D:\english-speech-grammar-ai'
$env:AI_GRAMMAR_MODEL = "$root\notebooks\results-v3\gec-loss-sweep-v1\gec-loss-sweep\gec-w15\model"
$env:AI_PRONUNCIATION_MODEL = "$root\notebooks\results-v3\wavlm-loss-sweep-v1\wavlm-loss-sweep\wavlm-70\model"
$env:AI_ASR_MODEL = "$root\models\asr\base.en"
python -m uvicorn main:app --host 127.0.0.1 --port 8011 --workers 1 --no-access-log
```

Only use trusted, read-only, absolute model directories. T5 and WavLM require a sibling `summary.json` next to `model/` with `smoke: false` and the `model.safetensors` SHA-256 in `fine_tuned_sha256` or `weights_sha256`, respectively. The CTranslate2 Whisper `base.en` export has no training summary; its `model.bin` digest is pinned in `inference.py`. Its tokenizer, vocabulary and config must also be local. Models load on first use and stay cached until restart. No downloads, fake models, request storage or database are used.

All requests are POSTs with `X-AI-Key`. The .NET proxy verifies an active student account. The browser asks for audio consent and confirmation of the editable transcript; these actions are not recorded on the server.

| Route | Body | Result |
| --- | --- | --- |
| `/grammar` | `application/json`, `{"text":"She go to school."}` (1–3000 characters, 64 KiB request limit) | `correctedText`, `model` |
| `/transcribe` | Raw `audio/wav`, not multipart | `text`, `model` |
| `/pronunciation` | Same raw WAV | `accuracy`, `fluency`, `prosodic`, `model` |

Use RIFF PCM16 mono 16 kHz, 400–480000 samples (25 ms–30 s), at most 10 MiB. Silence and near-constant audio are rejected. The baseline reports accuracy only; other scores are `null`. Multitask heads require `id2label` in order `accuracy`, `fluency`, `prosodic`. Each score is a regression logit multiplied by 10 and clipped to 0–10. Long grammar inputs are split at sentence or word boundaries to fit 128 tokens. The negation check is conservative, not a guarantee of meaning preservation.

Errors: 401 invalid key, 413 body too large, 415 wrong media type, 422 invalid input/no usable speech/unsafe text, 503 missing key, unavailable model or busy worker, 504 inference exceeded 60 seconds. A timeout ends the response, not native computation; the single inference slot remains reserved until completion. Allow for cold starts when setting the proxy timeout. Do not expose the listener externally or enable request-body/debug logging.

## Optional Docker deployment (Linux x86-64, CPU)

Run the [inference stack](compose.inference.yaml) separately from the API/web release. Only the API joins its internal network via the [API overlay](../../compose.ai.yaml). No inference port is published. This is an opt-in configuration for a non-commercial educational demo. Keep the default deployment unchanged until the files below are provisioned.

1. Set `AI_RUNTIME_DIR` to a protected absolute directory **outside Git**. Place the contents of `gec-w15.zip` under `models/grammar/` and `wavlm-70.zip` under `models/pronunciation/`. Place the local Whisper export under `models/asr/model/`. Grant UID 10001 read access to the mounted models and TLS files. Do not mount training examples.
2. In that directory, create `ai.env` with `AI_API_KEY` and `api.env` with `AiPractice__ApiKey` and `AiPractice__BaseUrl=https://ec-inference:8011/`. Generate a single random key (32 bytes encoded as hex) and use it for both variables. Restrict access to the deployment accounts. Avoid printing the resolved Compose configuration.
3. Issue a dedicated server certificate for `DNS:ec-inference` with subject `/CN=ec-inference` and `CA:FALSE`. Place the self-signed PEM certificate at `tls/server.crt` and the private key at `tls/server.key`. The API mounts only the public certificate in its OpenSSL trust directory. Check `openssl x509 -in "$AI_RUNTIME_DIR/tls/server.crt" -noout -subject_hash` matches `f395232a` in the overlay; adjust the mount filename if needed. Renew before expiry and recreate both containers after rotation.
4. From the repository root run `docker compose -p ec-practice -f ai/service/compose.inference.yaml up -d --build --wait`. Check `docker compose -p ec-practice -f ai/service/compose.inference.yaml ps`. Health checks verify TLS only. Verify all three operations with real checkpoints before opening access to learners.
5. Append the absolute path to `compose.ai.yaml` to the existing API/web Compose file list **before** `compose.release.yaml`. For Jenkins, update `ENGLISH_CENTER_VPS_COMPOSE_FILES` and supply `AI_RUNTIME_DIR` to Compose. Keep the same project name, PostgreSQL volume and existing secrets. Run the standard verified API/web release. The CI release pair does not contain the inference image or weights.

Verify the public endpoints reject anonymous requests, then test grammar, transcription and three scores using an active student account. To disable inference, remove the API overlay, redeploy API/web, then stop the separate inference project. No database migration is needed for AI.

## Tests

Install `pytest`, `pytest-cov` and `httpx2` in the test environment. Run `python -m pytest -q --cov=main --cov=inference --cov-branch`. The optional real-model TestClient smoke test runs when `AI_SMOKE_AUDIO` points to a local English speech WAV or the SpeechOcean762 `.tar.gz` archive and all three model paths are configured. It reads audio in memory and does not launch a server.
