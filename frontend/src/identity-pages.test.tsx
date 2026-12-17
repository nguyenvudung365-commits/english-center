import { afterEach, expect, it } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router-dom";
import { setSession } from "./api";
import { AccountCreate } from "./identity-pages";

function render(staffOnly = false) {
    setSession({ accessToken: `header.${btoa(JSON.stringify({ sub: "operator", role: "Admin" }))}.signature`,
        accessTokenExpiresAt: new Date(Date.now() + 600000).toISOString(), refreshToken: "refresh",
        refreshTokenExpiresAt: new Date(Date.now() + 86400000).toISOString() });
    return renderToStaticMarkup(<MemoryRouter><AccountCreate staffOnly={staffOnly} /></MemoryRouter>);
}
afterEach(() => setSession(null));

it("explains automatic student codes without rendering any identifier input", () => {
    const html = render();
    expect(html).toContain("Mã học viên do hệ thống tự sinh và sẽ hiển thị sau khi tạo thành công.");
    expect(html).not.toContain("create-student-code");
    expect(html).not.toMatch(/<input[^>]*(?:id|name)="(?:studentId|studentCode|id)"/);
    expect(html).not.toContain('name="studentId"');
    expect(html).not.toContain('name="id"');
});

it("does not offer a student code for staff provisioning", () => {
    expect(render(true)).not.toContain("create-student-code");
});
