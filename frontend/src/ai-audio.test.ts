import { describe, expect, it } from "vitest";
import { encodeWav, readWav } from "./ai-audio";

describe("AI practice WAV", () => {
    it("writes 16 kHz mono PCM16 with clipping and a hard 30-second limit", async () => {
        const samples = new Float32Array(480001);
        samples.set([-2, 0, 2]);
        const wav = encodeWav(samples);
        expect(wav.type).toBe("audio/wav");
        expect(wav.size).toBe(960044);
        const data = new DataView(await wav.arrayBuffer());
        expect(data.getUint16(22, true)).toBe(1);
        expect(data.getUint32(24, true)).toBe(16000);
        expect(data.getUint16(34, true)).toBe(16);
        expect([44, 46, 48].map(i => data.getInt16(i, true))).toEqual([-32768, 0, 32767]);
        expect(await (await readWav(wav)).arrayBuffer()).toEqual(data.buffer);
    });

    it("removes metadata and respects odd chunk padding before sending", async () => {
        const wav = await encodeWav(new Float32Array(400).fill(0.5)).arrayBuffer();
        const withInfo = new Blob([wav.slice(0, 36), "JUNK", new Uint8Array([1, 0, 0, 0, 8, 0]), wav.slice(36)]);
        const bytes = await withInfo.arrayBuffer();
        new DataView(bytes).setUint32(4, bytes.byteLength - 8, true);
        expect(await (await readWav(new Blob([bytes]))).arrayBuffer()).toEqual(wav);
    });

    it.each([[0, 0], [8, 0], [12, 0], [20, 3], [22, 2], [24, 8000], [34, 8], [36, 0], [40, 1], [40, 100]])(
        "refuses invalid PCM or truncated chunk at %i (value %i)", async (offset, value) => {
            const bytes = await encodeWav(new Float32Array(400)).arrayBuffer();
            new DataView(bytes).setUint16(offset, value, true);
            await expect(readWav(new Blob([bytes]))).rejects.toThrow(/WAV/);
        },
    );

    it("rejects empty, overlong and oversized audio", async () => {
        expect(() => encodeWav(new Float32Array(399))).toThrow();
        const short = (await encodeWav(new Float32Array(400)).arrayBuffer()).slice(0, -2);
        new DataView(short).setUint32(4, short.byteLength - 8, true);
        new DataView(short).setUint32(40, 798, true);
        await expect(readWav(new Blob([short]))).rejects.toThrow(/WAV/);
        expect(() => encodeWav(new Float32Array())).toThrow();
        await expect(readWav(new Blob())).rejects.toThrow(/WAV/);
        const bytes = await encodeWav(new Float32Array(480000)).arrayBuffer();
        const view = new DataView(bytes);
        view.setUint32(4, 960038, true);
        view.setUint32(40, 960002, true);
        await expect(readWav(new Blob([bytes, "xx"]))).rejects.toThrow(/30 giây/);
        await expect(readWav(new Blob([new Uint8Array(10485761)]))).rejects.toThrow(/10 MiB/);
    });

    it("does not silently truncate duplicate audio chunks or malformed trailing data", async () => {
        const bytes = await encodeWav(new Float32Array(400)).arrayBuffer();
        for (const trailing of [bytes.slice(36), bytes.slice(12, 36), new Uint8Array(1)]) {
            new DataView(bytes).setUint32(4, bytes.byteLength - 8 + trailing.byteLength, true);
            await expect(readWav(new Blob([bytes, trailing]))).rejects.toThrow(/WAV/);
        }
    });
});
