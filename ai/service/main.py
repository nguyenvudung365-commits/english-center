"""Loopback-only inference API for the English Center proxy."""

import asyncio
import os
import secrets
from concurrent.futures import ThreadPoolExecutor
from threading import BoundedSemaphore

from fastapi import Depends, FastAPI, HTTPException, Request, Response
from pydantic import BaseModel, ConfigDict, Field, ValidationError

import inference

TIMEOUT = 60
POOL = ThreadPoolExecutor(max_workers=1)
CAPACITY = BoundedSemaphore(1)
UPLOADS = BoundedSemaphore(4)


async def authenticate(request: Request, response: Response) -> None:
    key = os.getenv("AI_API_KEY", "")
    if not key.strip():
        raise HTTPException(503, "Service unavailable")
    headers = request.headers.getlist("x-ai-key")
    if len(headers) != 1 or not secrets.compare_digest(headers[0].encode(), key.encode()):
        raise HTTPException(401, "Unauthorized")
    response.headers["Cache-Control"] = "no-store"


app = FastAPI(openapi_url=None, dependencies=[Depends(authenticate)])


class Grammar(BaseModel):
    model_config = ConfigDict(extra="forbid", strict=True)
    text: str = Field(min_length=1, max_length=3000)


async def body(request: Request, mime: str, limit: int) -> bytes:
    if request.headers.get("content-type", "").partition(";")[0].strip().lower() != mime:
        raise HTTPException(415, "Unsupported media type")
    if not UPLOADS.acquire(blocking=False):
        raise HTTPException(503, "Service busy")
    try:
        data = bytearray()
        async for chunk in request.stream():
            if len(data) + len(chunk) > limit:
                raise HTTPException(413, "Request too large")
            data.extend(chunk)
        return bytes(data)
    finally:
        UPLOADS.release()


async def infer(task: str, payload: bytes | str) -> dict:
    if not CAPACITY.acquire(blocking=False):
        raise HTTPException(503, "Service busy")
    try:
        future = POOL.submit(inference.run, task, payload)
    except RuntimeError:
        CAPACITY.release()
        raise HTTPException(503, "Service unavailable") from None
    # Timing out an HTTP response doesn't stop native CPU work.
    future.add_done_callback(lambda _: CAPACITY.release())
    try:
        return await asyncio.wait_for(asyncio.wrap_future(future), timeout=TIMEOUT)
    except TimeoutError:
        raise HTTPException(504, "Inference timed out") from None
    except inference.InvalidInput:
        raise HTTPException(422, "Unable to process input") from None
    except Exception:  # noqa: BLE001 - never expose model or input details via server errors.
        raise HTTPException(503, "Inference unavailable") from None


@app.post("/grammar")
async def grammar(request: Request) -> dict:
    raw = await body(request, "application/json", 65536)
    try:
        text = Grammar.model_validate_json(raw).text.strip()
    except ValidationError:
        raise HTTPException(422, "Invalid text") from None
    if not text or inference.UNSAFE.search(text):
        raise HTTPException(422, "Invalid text")
    return await infer("grammar", text)


@app.post("/transcribe")
async def transcribe(request: Request) -> dict:
    return await infer("asr", await body(request, "audio/wav", 10 * 1024 * 1024))


@app.post("/pronunciation")
async def pronunciation(request: Request) -> dict:
    return await infer("pronunciation", await body(request, "audio/wav", 10 * 1024 * 1024))
