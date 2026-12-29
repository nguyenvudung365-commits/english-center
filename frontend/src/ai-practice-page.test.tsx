// @vitest-environment happy-dom
import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { setSession } from "./api";
import { encodeWav } from "./ai-audio";
import { AiPracticePage } from "./ai-practice-page";
import nginx from "../nginx.conf?raw";

const fetcher = vi.fn<typeof fetch>();
let root: Root;
const button = (label: string) => [...document.querySelectorAll("button")].find(b => b.textContent === label)!;
const click = (label: string) => act(async () => button(label).click());
const check = () => act(async () => document.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click());
const text = () => document.querySelector("textarea")!;
const edit = (value: string) => act(async () => {
    Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, "value")!.set!.call(text(), value);
    text().dispatchEvent(new Event("input", { bubbles: true }));
});
const upload = (audio = encodeWav(new Float32Array(16000))) => act(async () => {
    const input = document.querySelector<HTMLInputElement>('input[type="file"]')!;
    Object.defineProperty(input, "files", { configurable: true, value: [new File([audio], "test.wav")] });
    input.dispatchEvent(new Event("change", { bubbles: true }));
});
const reply = (data: unknown, status = 200) => fetcher.mockResolvedValueOnce(Response.json(data, { status }));

beforeEach(async () => {
    vi.stubGlobal("IS_REACT_ACT_ENVIRONMENT", true);
    vi.stubGlobal("fetch", fetcher.mockReset());
    vi.spyOn(URL, "createObjectURL").mockReturnValue("blob:test");
    vi.spyOn(URL, "revokeObjectURL").mockImplementation(() => {});
    setSession({ accessToken: "student", accessTokenExpiresAt: new Date(Date.now() + 600000).toISOString() });
    root = createRoot(document.body.appendChild(document.createElement("div")));
    await act(async () => root.render(<AiPracticePage />));
});
afterEach(async () => {
    await act(async () => root.unmount());
    document.body.replaceChildren();
    setSession(null);
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
});

it("checks typed text without microphone or audio, shows both versions, clears stale feedback", async () => {
    const timeout = vi.spyOn(AbortSignal, "timeout");
    expect(document.querySelector("input")).toBeNull();
    await edit("   ");
    expect(button("Kiểm tra ngữ pháp").disabled).toBe(true);
    await edit(" It's me 🐦 ");
    reply({ correctedText: "It is me.", model: "grammar" });
    await click("Kiểm tra ngữ pháp");
    expect(timeout).toHaveBeenCalledWith(120000);
    expect(fetcher).toHaveBeenCalledWith("/api/ai-practice/grammar", expect.objectContaining({
        method: "POST", headers: { Authorization: "Bearer student", "Content-Type": "application/json" },
        body: JSON.stringify({ text: "It's me 🐦" }),
    }));
    expect(document.body.textContent).toContain("Câu gốc");
    expect(document.body.textContent).toContain("It is me.");
    expect(document.body.textContent).toContain("có thể sai");
    await edit("New input");
    expect(document.body.textContent).not.toContain("It is me.");
});

it("scopes the longer timeout and 10 MiB upload limit to the authenticated AI proxy", () => {
    const proxy = nginx.match(/location \/api\/ \{([^{}]*)location \/api\/ai-practice\/ \{([^{}]*)\}/);
    expect(proxy?.[1]).toContain("proxy_read_timeout 30s;");
    expect(proxy?.[2]).toContain("proxy_pass http://api:8080;");
    expect(proxy?.[2]).toContain("client_max_body_size 10m;");
    expect(proxy?.[2]).toContain("proxy_read_timeout 120s;");
    expect(proxy?.[2]).toContain("proxy_request_buffering off;");
    expect(proxy?.[2]).toContain("proxy_http_version 1.1;");
});

it("keeps the draft after AI service failures and missing corrections", async () => {
    await edit("She go.");
    reply({}, 503);
    await click("Kiểm tra ngữ pháp");
    expect(document.querySelector('[role="alert"]')?.textContent).toContain("Dịch vụ AI");
    reply(null);
    await click("Kiểm tra ngữ pháp");
    expect(document.querySelector('[role="alert"]')?.textContent).toContain("gợi ý");
    expect(text().value).toBe("She go.");
});

it("requires consent for transcription and fresh confirmation after every transcript change", async () => {
    const timeout = vi.spyOn(AbortSignal, "timeout");
    await click("Nói và sửa câu");
    expect(document.querySelector('input[type="file"]')?.closest("label")?.textContent).toBe("Chọn tệp WAV");
    await upload();
    expect(button("Chép lời").disabled).toBe(true);
    expect(fetcher).not.toHaveBeenCalled();
    await check();
    reply({ text: "We goes.", model: "asr" });
    await click("Chép lời");
    expect(timeout).toHaveBeenCalledWith(120000);
    expect(fetcher).toHaveBeenCalledWith("/api/ai-practice/transcribe", expect.objectContaining({
        method: "POST", headers: { Authorization: "Bearer student", "Content-Type": "audio/wav" },
        body: expect.any(Blob),
    }));
    expect(text().value).toBe("We goes.");
    expect(document.activeElement).toBe(text());
    expect(button("Kiểm tra ngữ pháp").disabled).toBe(true);
    await check();
    expect(button("Kiểm tra ngữ pháp").disabled).toBe(false);
    await edit("She go.");
    expect(button("Kiểm tra ngữ pháp").disabled).toBe(true);
    await check();
    reply({ correctedText: "She goes.", model: "grammar" });
    await click("Kiểm tra ngữ pháp");
    expect(fetcher.mock.calls[1][1]?.body).toBe(JSON.stringify({ text: "She go." }));
    expect(document.body.textContent).toContain("She goes.");
    await upload(new Blob(["not WAV"]));
    expect(text().value).toBe("She go.");
    expect(document.body.textContent).toContain("She goes.");
    await upload();
    expect(document.querySelector("textarea")).toBeNull();
    expect(button("Chép lời").disabled).toBe(true);
    expect(URL.revokeObjectURL).toHaveBeenCalledWith("blob:test");
});

it("only sends audio for reading, treats zero as a score and null as unavailable", async () => {
    await click("Luyện đọc");
    await upload();
    await check();
    reply({ accuracy: 0, fluency: 7.498717, prosodic: null, model: "speech" });
    await click("Đánh giá phát âm");
    expect(fetcher).toHaveBeenCalledWith("/api/ai-practice/pronunciation", expect.objectContaining({
        method: "POST", body: expect.any(Blob),
    }));
    expect(document.body.textContent).toContain("0/10");
    expect(document.body.textContent).toContain("7.5/10");
    expect(document.body.textContent).toContain("Chưa có");
    expect(document.body.textContent).toContain("không phải điểm chính thức");
    button("Đổi câu mẫu").focus();
    await click("Đổi câu mẫu");
    expect(document.activeElement).toBe(button("Đổi câu mẫu"));
    expect(document.body.textContent).not.toContain("7.5/10");
    expect(document.querySelector("audio")).toBeNull();
});

it.each([null, {}, { accuracy: 11 }, { accuracy: 1, fluency: "9", prosodic: null }])(
    "does not display invalid scores: %j", async data => {
        await click("Luyện đọc");
        await upload();
        await check();
        reply(data);
        await click("Đánh giá phát âm");
        expect(document.querySelector('[role="alert"]')).not.toBeNull();
        expect(document.body.textContent).not.toContain("/10");
    },
);

it("handles invalid files, service errors and retries", async () => {
    await click("Nói và sửa câu");
    await upload(new Blob(["not wav"]));
    expect(document.querySelector('[role="alert"]')?.textContent).toContain("WAV");
    await upload();
    await check();
    reply({}, 429);
    await click("Chép lời");
    expect(document.querySelector('[role="alert"]')?.textContent).toContain("thử lại");
    reply({ text: " ", model: "asr" });
    await click("Chép lời");
    expect(document.querySelector('[role="alert"]')).not.toBeNull();
    expect(document.querySelector("textarea")).toBeNull();
});

it("cancels pending requests when switching exercises", async () => {
    await edit("Hello");
    let finish!: (value: Response) => void;
    fetcher.mockReturnValue(new Promise(resolve => { finish = resolve; }));
    await click("Kiểm tra ngữ pháp");
    expect(text().disabled).toBe(true);
    await click("Luyện đọc");
    expect(fetcher.mock.calls[0][1]?.signal?.aborted).toBe(true);
    await act(async () => finish(Response.json({ correctedText: "Stale.", model: "old" })));
    expect(document.body.textContent).not.toContain("Stale.");
});

it("releases late microphone permission without starting a recording", async () => {
    const stop = vi.fn();
    let grant!: (stream: unknown) => void;
    vi.stubGlobal("MediaRecorder", class {});
    vi.stubGlobal("OfflineAudioContext", class {});
    vi.stubGlobal("navigator", { mediaDevices: { getUserMedia: () => new Promise(resolve => { grant = resolve; }) } });
    await click("Luyện đọc");
    await click("Ghi âm");
    await click("Nhập văn bản");
    await act(async () => grant({ getTracks: () => [{ stop }] }));
    expect(stop).toHaveBeenCalledOnce();
    expect(fetcher).not.toHaveBeenCalled();
});

it("stops the microphone before preparing a preview and never auto-uploads", async () => {
    const stop = vi.fn();
    const stream = { getTracks: () => [{ stop }] };
    vi.stubGlobal("navigator", { mediaDevices: { getUserMedia: async () => stream } });
    vi.stubGlobal("MediaRecorder", class {
        state = "inactive";
        ondataavailable!: (e: { data: Blob }) => void;
        onstop!: () => void;
        start() { this.state = "recording"; }
        stop() {
            this.state = "inactive";
            this.ondataavailable({ data: new Blob(["audio"]) });
            this.onstop();
        }
    });
    vi.stubGlobal("OfflineAudioContext", class {
        async decodeAudioData() {
            expect(stop).toHaveBeenCalled();
            return { numberOfChannels: 2, getChannelData: (index: number) => new Float32Array(16000).fill(index) };
        }
    });
    await click("Luyện đọc");
    await click("Ghi âm");
    await click("Dừng ghi");
    expect(document.querySelector("audio")?.src).toBe("blob:test");
    const clip = vi.mocked(URL.createObjectURL).mock.calls[0][0] as Blob;
    expect(new DataView(await clip.arrayBuffer()).getInt16(44, true)).toBe(16383);
    expect(button("Đánh giá phát âm").disabled).toBe(true);
    expect(fetcher).not.toHaveBeenCalled();
});

it("maintains the previous preview when the microphone is unavailable", async () => {
    vi.stubGlobal("navigator", {});
    await click("Luyện đọc");
    await upload();
    await click("Ghi âm");
    expect(document.querySelector('[role="alert"]')?.textContent).toContain("HTTPS");
    expect(document.querySelector("audio")).not.toBeNull();
});
