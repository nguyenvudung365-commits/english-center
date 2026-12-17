import { afterEach, expect, it, vi } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { setSession, type Role } from "./api";
import { useRead } from "./academic-pages";
import { AttendancePage } from "./attendance-pages";

vi.mock("./academic-pages", () => ({ useRead: vi.fn() }));

const sessionId = "22222222-2222-2222-2222-222222222222";
const classId = "11111111-1111-1111-1111-111111111111";
const studentId = "33333333-3333-3333-3333-333333333333";
const session = { classCode: "IELTS-01", className: "IELTS nâng cao", unit: "Unit 3", lesson: "Speaking practice", startsAtUtc: "2026-12-16T01:00:00Z", endsAtUtc: "2026-12-16T02:30:00Z" };
const row = { id: "attendance-id", sessionId, classId, studentId, session, studentName: "Nguyễn Minh Anh", studentCode: "HV000123-26", status: "Present", revision: 1, updatedAtUtc: session.startsAtUtc };
const read = (data: unknown) => ({ data, loading: false, error: null, retry: vi.fn() });

function render(role: Role, path = "/attendance") {
    setSession({ accessToken: `header.${btoa(JSON.stringify({ sub: studentId, role }))}.signature`, accessTokenExpiresAt: new Date(Date.now() + 600000).toISOString(), refreshToken: "refresh", refreshTokenExpiresAt: new Date(Date.now() + 86400000).toISOString() });
    return renderToStaticMarkup(<MemoryRouter initialEntries={[path]}><Routes>
        <Route path="/attendance/:sessionId?" element={<AttendancePage />} />
    </Routes></MemoryRouter>);
}
afterEach(() => { setSession(null); vi.mocked(useRead).mockReset(); });

it("shows names and session details instead of GUID text in attendance records and filters", () => {
    vi.mocked(useRead)
        .mockReturnValueOnce(read([])).mockReturnValueOnce(read([])) // session picker
        .mockReturnValueOnce(read([])).mockReturnValueOnce(read({ sessions: [row], students: [{ studentId, fullName: row.studentName, studentCode: row.studentCode }] }))
        .mockReturnValueOnce(read({ items: [row], page: 1, pageSize: 20, total: 1 }))
        .mockReturnValueOnce(read(null));
    const html = render("Staff");
    const visibleText = html.replace(/<[^>]+>/g, " ");
    expect(visibleText).toContain("Nguyễn Minh Anh");
    expect(visibleText).toContain("IELTS nâng cao");
    expect(visibleText).toContain("Speaking practice");
    for (const id of [sessionId, classId, studentId]) expect(visibleText).not.toContain(id);
    expect(html).not.toContain("ID buổi học");
    expect(html).not.toContain("ID học viên");
    expect(html).toContain('name="studentId"');
});

it("identifies a session roster by class, lesson and time", () => {
    vi.mocked(useRead).mockReturnValueOnce(read({ sessionId, classId, session, asOfUtc: session.startsAtUtc, canWrite: false, writeClosesAtUtc: session.endsAtUtc, items: [], total: 0, page: 1, pageSize: 20 })).mockReturnValueOnce(read(null));
    const html = render("Teacher", `/attendance/${sessionId}`);
    const visibleText = html.replace(/<[^>]+>/g, " ");
    expect(visibleText).toContain("IELTS-01 · IELTS nâng cao");
    expect(visibleText).toContain("Unit 3 · Speaking practice");
    expect(visibleText).toContain("08:00");
    expect(visibleText).not.toContain(sessionId);
});
