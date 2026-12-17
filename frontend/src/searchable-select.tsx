import { Children, isValidElement, useEffect, useRef, useState, type ReactNode, type SelectHTMLAttributes } from "react";
import { Select, type RefSelectProps } from "antd";

export const normalizeSearch = (text: string) => text.normalize("NFD").replace(/[\u0300-\u036f]/g, "").replace(/đ/g, "d").replace(/Đ/g, "D").toLowerCase().trim();

function textContent(node: ReactNode): string {
    return Children.toArray(node).map(child => isValidElement<{ children?: ReactNode }>(child)
        ? textContent(child.props.children) : String(child)).join("");
}

export function selectOptions(children: ReactNode): { value: string; label: string; disabled: boolean }[] {
    return Children.toArray(children).flatMap(child => {
        if (!isValidElement<{ value?: string | number; children?: ReactNode; disabled?: boolean }>(child)) return [];
        if (child.type !== "option") return selectOptions(child.props.children);
        const label = textContent(child.props.children);
        return [{ value: String(child.props.value ?? label), label, disabled: !!child.props.disabled }];
    });
}

// Keep native form submission, validation and change handlers while sharing a searchable UI.
export function SearchableSelect({ children, value, defaultValue, disabled, className, style, id, onInvalid, onBlur, onFocus, ...props }: SelectHTMLAttributes<HTMLSelectElement>) {
    const options = selectOptions(children);
    const initialValue = String(defaultValue ?? options[0]?.value ?? "");
    const [localValue, setLocalValue] = useState(initialValue);
    const [invalid, setInvalid] = useState(false);
    const [fieldsetDisabled, setFieldsetDisabled] = useState(false);
    const native = useRef<HTMLSelectElement>(null);
    const control = useRef<RefSelectProps>(null);
    const selected = value === undefined ? localValue : String(value);
    const isDisabled = disabled || fieldsetDisabled;

    useEffect(() => {
        const element = native.current;
        const form = element?.form;
        const reset = () => { setLocalValue(initialValue); setInvalid(false); };
        form?.addEventListener("reset", reset);
        const fieldsets: HTMLFieldSetElement[] = [];
        for (let parent = element?.parentElement; parent; parent = parent.parentElement)
            if (parent instanceof HTMLFieldSetElement) fieldsets.push(parent);
        const syncDisabled = () => setFieldsetDisabled(fieldsets.some(fieldset => fieldset.disabled));
        syncDisabled();
        const observer = new MutationObserver(syncDisabled);
        fieldsets.forEach(fieldset => observer.observe(fieldset, { attributes: true, attributeFilter: ["disabled"] }));
        return () => { form?.removeEventListener("reset", reset); observer.disconnect(); };
    }, [initialValue]);

    return <span className={`searchable-select ${className ?? ""}`} style={style}>
        <select {...props} ref={native} onBlur={onBlur} onFocus={onFocus} className="searchable-select-native" tabIndex={-1} aria-hidden="true"
            value={selected} disabled={isDisabled} onChange={event => {
                setLocalValue(event.target.value); setInvalid(false); props.onChange?.(event);
            }} onInvalid={event => {
                event.preventDefault(); setInvalid(true); control.current?.focus(); onInvalid?.(event);
            }}>
            {children}
        </select>
        <Select<string> ref={control} id={id} value={selected} disabled={isDisabled} options={options}
            showSearch={{ filterOption: (input, option) => normalizeSearch(String(option?.label ?? "")).includes(normalizeSearch(input)) }}
            placeholder="Nhập để tìm và chọn" notFoundContent="Không tìm thấy kết quả" size="large"
            aria-label={props["aria-label"]} aria-labelledby={props["aria-labelledby"]} aria-describedby={props["aria-describedby"]}
            aria-required={props.required} aria-invalid={invalid || props["aria-invalid"]}
            status={invalid || props["aria-invalid"] === true || props["aria-invalid"] === "true" ? "error" : undefined}
            onFocus={() => { if (native.current) native.current.dispatchEvent(new FocusEvent("focusin", { bubbles: true })); }}
            onBlur={() => { if (native.current) native.current.dispatchEvent(new FocusEvent("focusout", { bubbles: true })); }}
            onChange={next => {
                if (!native.current) return;
                native.current.value = next;
                native.current.dispatchEvent(new Event("change", { bubbles: true }));
            }} />
        {invalid && <span className="field-error" role="alert">Vui lòng chọn một mục.</span>}
    </span>;
}
