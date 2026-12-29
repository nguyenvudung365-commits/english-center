const rate = 16000;
const minFrames = 400;
const maxFrames = 30 * rate;
const wavError = "Chọn tệp WAV PCM 16 bit, mono, 16 kHz, tối đa 30 giây và 10 MiB.";

function wav(pcm: ArrayBuffer) {
    const header = new DataView(new ArrayBuffer(44));
    const tag = (at: number, name: string) => {
        for (let i = 0; i < name.length; i++) header.setUint8(at + i, name.charCodeAt(i));
    };
    tag(0, "RIFF");
    header.setUint32(4, 36 + pcm.byteLength, true);
    tag(8, "WAVEfmt ");
    header.setUint32(16, 16, true);
    header.setUint16(20, 1, true);
    header.setUint16(22, 1, true);
    header.setUint32(24, rate, true);
    header.setUint32(28, rate * 2, true);
    header.setUint16(32, 2, true);
    header.setUint16(34, 16, true);
    tag(36, "data");
    header.setUint32(40, pcm.byteLength, true);
    return new Blob([header, pcm], { type: "audio/wav" });
}

export function encodeWav(samples: Float32Array) {
    if (samples.length < minFrames) throw new Error("Bản ghi quá ngắn. Hãy ghi lại.");
    const frames = Math.min(maxFrames, samples.length);
    const pcm = new DataView(new ArrayBuffer(frames * 2));
    for (let i = 0; i < frames; i++) {
        const s = Math.max(-1, Math.min(1, samples[i]));
        pcm.setInt16(i * 2, s * (s < 0 ? 32768 : 32767), true);
    }
    return wav(pcm.buffer);
}

// Rebuild the WAV from only the PCM chunk so file metadata stays on the device.
export async function readWav(file: Blob) {
    if (file.size < 46 || file.size > 10 * 1024 * 1024) throw new Error(wavError);
    const bytes = await file.arrayBuffer();
    const view = new DataView(bytes);
    const tag = (at: number) => String.fromCharCode(...new Uint8Array(bytes, at, 4));
    const u16 = (at: number) => view.getUint16(at, true);
    const u32 = (at: number) => view.getUint32(at, true);
    if (tag(0) !== "RIFF" || tag(8) !== "WAVE" || u32(4) !== file.size - 8) throw new Error(wavError);
    let pcm = false;
    let data: ArrayBuffer | undefined;
    for (let at = 12; at < file.size;) {
        if (at + 8 > file.size) throw new Error(wavError);
        const name = tag(at);
        const size = u32(at + 4);
        const start = at + 8;
        at = start + size + size % 2;
        if (at > file.size) throw new Error(wavError);
        if (name === "fmt ") {
            if (pcm) throw new Error(wavError);
            pcm = size >= 16 && u16(start) === 1 && u16(start + 2) === 1 && u32(start + 4) === rate
                && u32(start + 8) === rate * 2 && u16(start + 12) === 2 && u16(start + 14) === 16;
            if (!pcm) throw new Error(wavError);
        } else if (name === "data") {
            if (!pcm || data || size < minFrames * 2 || size % 2 || size > maxFrames * 2) throw new Error(wavError);
            data = bytes.slice(start, start + size);
        }
    }
    if (!data) throw new Error(wavError);
    return wav(data);
}

export async function recordWav(signal: AbortSignal, onRecording: (stop: (() => void) | null) => void) {
    if (!navigator.mediaDevices?.getUserMedia || typeof MediaRecorder === "undefined" || typeof OfflineAudioContext === "undefined") {
        throw new Error("Không thể ghi âm. Hãy dùng HTTPS hoặc chọn tệp WAV.");
    }
    const stream = await navigator.mediaDevices.getUserMedia({ audio: { channelCount: 1 } })
        .catch(() => { throw new Error("Không mở được micrô. Kiểm tra quyền truy cập hoặc chọn tệp WAV."); });
    let recording: Blob;
    try {
        signal.throwIfAborted();
        const recorder = new MediaRecorder(stream);
        const stop = () => { if (recorder.state === "recording") recorder.stop(); };
        const chunks: Blob[] = [];
        const timer = window.setTimeout(stop, 30000);
        signal.addEventListener("abort", stop);
        try {
            recording = await new Promise<Blob>((resolve, reject) => {
                recorder.ondataavailable = event => chunks.push(event.data);
                recorder.onerror = () => reject(new Error("Ghi âm bị gián đoạn. Hãy thử lại."));
                recorder.onstop = () => resolve(new Blob(chunks));
                recorder.start();
                onRecording(stop);
            });
        } finally {
            window.clearTimeout(timer);
            signal.removeEventListener("abort", stop);
        }
    } finally {
        stream.getTracks().forEach(track => track.stop());
    }
    signal.throwIfAborted();
    onRecording(null);
    const context = new OfflineAudioContext(1, 1, rate);
    const decoded = await context.decodeAudioData(await recording.arrayBuffer());
    const mono = decoded.getChannelData(0);
    if (decoded.numberOfChannels > 1) {
        const right = decoded.getChannelData(1);
        for (let i = 0; i < mono.length; i++) mono[i] = (mono[i] + right[i]) / 2;
    }
    return encodeWav(mono);
}
