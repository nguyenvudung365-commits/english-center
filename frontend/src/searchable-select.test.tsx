import { describe, expect, it } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import { normalizeSearch, SearchableSelect, selectOptions } from "./searchable-select";

describe("searchable choices", () => {
    it("matches Vietnamese names and codes with or without accents and case", () => {
        expect(normalizeSearch("  Đặng Nguyễn Ánh  ")).toBe("dang nguyen anh");
        expect(normalizeSearch("IELTS-01 · Lớp nâng cao")).toContain(normalizeSearch("lop NANG CAO"));
        expect(normalizeSearch("HV000123-26")).toContain(normalizeSearch("hv000123"));
    });

    it("preserves labels, empty values, numeric values and disabled options", () => {
        expect(selectOptions(<>
            <option value="">Tất cả lớp học</option>
            {[<option key="one" value="class-one">IELTS-01 · Lớp nâng cao</option>]}
            <option value={5} disabled>5 / 5</option>
        </>)).toEqual([
            { value: "", label: "Tất cả lớp học", disabled: false },
            { value: "class-one", label: "IELTS-01 · Lớp nâng cao", disabled: false },
            { value: "5", label: "5 / 5", disabled: true },
        ]);
    });

    it("keeps the submitted value and validation while exposing a labeled search combobox", () => {
        const html = renderToStaticMarkup(<label htmlFor="class-choice">Lớp học
            <SearchableSelect id="class-choice" name="classId" defaultValue="chosen" required aria-describedby="class-help">
                <option value="">Chọn lớp</option>
                <option value="chosen">IELTS-01 · Lớp nâng cao</option>
            </SearchableSelect>
        </label>);
        expect(html).toContain('name="classId"');
        expect(html).toContain('value="chosen" selected=""');
        expect(html).toContain('role="combobox"');
        expect(html).toContain('id="class-choice"');
        expect(html).toContain('aria-required="true"');
        expect(html).toContain('aria-describedby="class-help"');
    });
});
