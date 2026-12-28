import { useEffect, useRef, useState } from "react";
import { AudioLines, BookOpen, Mic, PenLine, RefreshCw, Square, Upload } from "lucide-react";
import { api, ApiError } from "./api";
import { readWav, recordWav } from "./ai-audio";
import { ErrorMessage, PageHeading } from "./ui";
import "./ai-practice.css";

const modes = [
    { id: "write", label: "Nhập văn bản", icon: PenLine },
    { id: "speak", label: "Nói và sửa câu", icon: AudioLines },
    { id: "read", label: "Luyện đọc", icon: BookOpen },
] as const;
type Mode = typeof modes[number]["id"];
const aiTimeoutMs = 120000;
const sentences = [
    "Could you show me the way to the nearest bus stop?",
    "I usually walk to school with my best friend.",
    "When the rain stopped, we went outside to play.",
    "Would you like a cup of tea before we leave?",
];
const metrics = { accuracy: "Độ chính xác", fluency: "Độ trôi chảy", prosodic: "Ngữ điệu" };
type Scores = { accuracy: number; fluency: number | null; prosodic: number | null };
const validScore = (score: number | null) => typeof score === "number" && score >= 0 && score <= 10;

export function AiPracticePage() {
    const [mode, setMode] = useState<Mode>("write");
    return <>
        <PageHeading title="Luyện tập AI" subtitle="Thử viết một câu, nói bằng tiếng Anh hoặc đọc theo câu mẫu. Nội dung luyện tập không được lưu vào lịch sử." />
        <div className="ai-modes" role="group" aria-label="Cách luyện tập">
            {modes.map(item => <button key={item.id} className={mode === item.id ? "primary" : "secondary"}
                aria-pressed={mode === item.id} onClick={() => setMode(item.id)}>
                <item.icon size={18} aria-hidden="true" />{item.label}
            </button>)}
        </div>
        <Exercise key={mode} mode={mode} />
    </>;
}

function Exercise({ mode }: { mode: Mode }) {
    const reading = mode === "read";
    const speaking = mode === "speak";
    const [sample, setSample] = useState(0);
    const [text, setText] = useState("");
    const [confirmed, setConfirmed] = useState(false);
    const [consent, setConsent] = useState(false);
    const [audio, setAudio] = useState<Blob | null>(null);
    const [preview, setPreview] = useState("");
    const [transcribed, setTranscribed] = useState(false);
    const [suggestion, setSuggestion] = useState("");
    const [scores, setScores] = useState<Scores | null>(null);
    const [busy, setBusy] = useState("");
    const [stop, setStop] = useState<(() => void) | null>(null);
    const [error, setError] = useState<unknown>(null);
    const pending = useRef<AbortController | null>(null);
    useEffect(() => () => pending.current?.abort(), []);
    useEffect(() => {
        if (!audio) return;
        const url = URL.createObjectURL(audio);
        setPreview(url);
        return () => URL.revokeObjectURL(url);
    }, [audio]);

    async function run(label: string, task: (signal: AbortSignal) => Promise<void>) {
        if (pending.current) return;
        const controller = new AbortController();
        pending.current = controller;
        setBusy(label);
        setError(null);
        try {
            await task(controller.signal);
        } catch (cause) {
            if (!controller.signal.aborted) setError(cause);
        } finally {
            pending.current = null;
            setBusy("");
            setStop(null);
        }
    }

    function edit(value: string) {
        setText(value);
        setConfirmed(false);
        setSuggestion("");
        setError(null);
    }

    function replaceAudio(clip: Blob | null) {
        setConsent(false);
        setTranscribed(false);
        setAudio(clip);
        setScores(null);
        edit("");
    }

    function prepareAudio(file?: File) {
        void run(file ? "Đang đọc tệp…" : "Đang mở micrô…", async signal => {
            const clip = file ? await readWav(file) : await recordWav(signal, finish => {
                setBusy(finish ? "Đang ghi âm… Tự dừng sau 30 giây." : "Đang chuẩn bị bản ghi…");
                setStop(() => finish);
            });
            if (!signal.aborted) replaceAudio(clip);
        });
    }

    function sendAudio() {
        if (!audio || !consent) return;
        void run(reading ? "Đang phân tích phát âm…" : "Đang chép lời…", async signal => {
            const init = { method: "POST", headers: { "Content-Type": "audio/wav" }, body: audio, signal };
            if (reading) {
                const result = await api<Scores>("/ai-practice/pronunciation", init, aiTimeoutMs);
                if (!validScore(result?.accuracy) || (result.fluency !== null && !validScore(result.fluency))
                    || (result.prosodic !== null && !validScore(result.prosodic))) {
                    throw new Error("Kết quả phát âm không hợp lệ. Hãy thử lại.");
                }
                setScores(result);
            } else {
                const result = await api<{ text: string }>("/ai-practice/transcribe", init, aiTimeoutMs);
                if (typeof result?.text !== "string" || !result.text.trim()) throw new Error("Không nhận được lời nói. Hãy ghi lại ở nơi yên tĩnh.");
                edit(result.text.trim());
                setTranscribed(true);
            }
        });
    }

    const canCheck = !busy && !!text.trim() && text.length <= 3000 && (!speaking || confirmed);
    function checkGrammar() {
        if (!canCheck) return;
        void run("Đang kiểm tra ngữ pháp…", async signal => {
            setSuggestion("");
            const result = await api<{ correctedText: string }>("/ai-practice/grammar", {
                method: "POST", body: JSON.stringify({ text: text.trim() }), signal,
            }, aiTimeoutMs);
            if (typeof result?.correctedText !== "string" || !result.correctedText.trim()) throw new Error("Chưa nhận được gợi ý. Hãy thử lại.");
            setSuggestion(result.correctedText.trim());
        });
    }

    return <section className="panel ai-workshop">
        <div className="ai-input">
            {reading && <>
                <div className="ai-sample">
                    <h2>Câu mẫu</h2>
                    <button className="secondary" disabled={!!busy} onClick={() => {
                        replaceAudio(null);
                        setSample((sample + 1) % sentences.length);
                    }}><RefreshCw size={15} aria-hidden="true" />Đổi câu mẫu</button>
                </div>
                <p className="ai-quote" lang="en" aria-live="polite">{sentences[sample]}</p>
            </>}
            {mode !== "write" && <>
                <h2>{reading ? "Bản đọc của bạn" : "Nói một câu tiếng Anh"}</h2>
                <p className="small" id="ai-format">Ghi âm hoặc chọn tệp WAV mono, 16 kHz, PCM 16 bit. Tối đa 30 giây và 10 MiB.</p>
                <div className="ai-source">
                    {stop
                        ? <button className="primary ai-stop" onClick={stop}><Square size={16} aria-hidden="true" />Dừng ghi</button>
                        : <button className="secondary" disabled={!!busy} onClick={() => prepareAudio()}><Mic size={18} aria-hidden="true" />Ghi âm</button>}
                    <label className="secondary">
                        <Upload size={18} aria-hidden="true" />Chọn tệp WAV
                        <input className="sr-only" type="file" aria-describedby="ai-format" accept=".wav,audio/wav,audio/x-wav"
                            disabled={!!busy} onChange={event => {
                                const file = event.target.files?.[0];
                                event.target.value = "";
                                if (file) prepareAudio(file);
                            }} />
                    </label>
                </div>
                {audio && preview && !stop && <audio controls src={preview} aria-label="Nghe lại bản ghi" />}
                {!transcribed && !scores && <>
                    <label className="check-row"><input type="checkbox" checked={consent} disabled={!audio || !!busy}
                        onChange={event => setConsent(event.target.checked)} />Tôi đồng ý gửi bản ghi này cho AI phân tích.</label>
                    <button className="primary" disabled={!audio || !consent || !!busy} onClick={sendAudio}>
                        {reading ? "Đánh giá phát âm" : "Chép lời"}
                    </button>
                </>}
            </>}
            {(mode === "write" || transcribed) && <form className="academic-form" onSubmit={event => {
                event.preventDefault();
                checkGrammar();
            }}>
                <div className="academic-field">
                    <label htmlFor="ai-text">{speaking ? "Bản chép lời · Đọc lại và sửa nếu cần" : "Câu tiếng Anh của bạn"}</label>
                    <textarea id="ai-text" rows={5} lang="en" autoFocus={speaking} maxLength={3000} value={text} disabled={!!busy}
                        placeholder="I usually walk to school…" onChange={event => edit(event.target.value)} />
                    <p className="small">{text.length}/3000 ký tự</p>
                </div>
                {speaking && <label className="check-row"><input type="checkbox" checked={confirmed} disabled={!!busy || !text.trim()}
                    onChange={event => setConfirmed(event.target.checked)} />Tôi xác nhận nội dung bản chép lời.</label>}
                <button className="primary" disabled={!canCheck}>Kiểm tra ngữ pháp</button>
            </form>}
            {busy && <p role="status">{busy}</p>}
            <ErrorMessage error={error instanceof ApiError && error.status >= 500
                ? new Error("Dịch vụ AI tạm thời không phản hồi. Vui lòng thử lại sau.") : error} />
        </div>
        <div className="ai-feedback" aria-live="polite">
            {reading ? <>
                <h2>Phát âm cả câu</h2>
                {scores && <dl>{(Object.keys(metrics) as (keyof Scores)[]).map(key => <div key={key}>
                    <dt>{metrics[key]}</dt><dd>{scores[key] === null ? "Chưa có" : `${Math.round(scores[key] * 10) / 10}/10`}</dd>
                </div>)}</dl>}
                <p>AI chỉ phân tích âm thanh, không kiểm tra bạn có đọc đúng câu mẫu hay không.</p>
                <p className="small">Kết quả là ước tính cho cả câu trên thang 0–10, không phải điểm chính thức.</p>
            </> : <>
                <h2>Gợi ý ngữ pháp</h2>
                {suggestion ? <>
                    <h3>Câu gốc</h3><p lang="en">{text.trim()}</p>
                    <h3>{suggestion === text.trim() ? "AI không đề xuất thay đổi" : "Câu đề xuất"}</h3><p lang="en">{suggestion}</p>
                </> : <p>{speaking ? "Nghe lại bản ghi, sửa và xác nhận bản chép lời trước khi kiểm tra ngữ pháp."
                    : "Viết một câu ngắn rồi kiểm tra để so sánh câu gốc với gợi ý của AI."}</p>}
                <p className="small">Bản chép lời và gợi ý của AI có thể sai. Hãy kiểm tra xem câu mới có giữ đúng ý bạn không.</p>
            </>}
        </div>
    </section>;
}
