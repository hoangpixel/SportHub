import { useId, useLayoutEffect, useRef, useState } from 'react';
import jquery from 'jquery';
import installSelect2 from 'select2';
import 'select2/dist/css/select2.css';
import './select2.css';

const jqueryByWindow = new WeakMap();
const ignoreNativeChange = () => {};

function getJQuery(window) {
  let $ = jqueryByWindow.get(window);
  if (!$) {
    $ = jquery.fn ? jquery : jquery(window);
    if (!$.fn.select2) installSelect2(window, $);
    jqueryByWindow.set(window, $);
  }
  return $;
}

const normalize = (value) =>
  String(value ?? '')
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .replace(/đ/gi, 'd')
    .toLocaleLowerCase('vi')
    .trim();

function matchOption({ term }, option) {
  if (option.children) {
    const children = option.children.map((child) => matchOption({ term }, child)).filter(Boolean);
    return children.length ? { ...option, children } : null;
  }
  return normalize(option.text).includes(normalize(term)) ? option : null;
}

export function Select2({
  children,
  className = '',
  placeholder,
  searchLabel = 'Tìm lựa chọn',
  searchPlaceholder = 'Nhập để tìm…',
  emptyMessage = 'Không tìm thấy lựa chọn phù hợp.',
  selectionRef,
  id,
  disabled,
  readOnly,
  loadOptions,
  onChange,
  onSelect,
  onClear,
  minChars = 0,
  debounceMs = 250,
  maxTagLength,
  ...props
}) {
  const generatedId = useId();
  const input = useRef(null);
  const selection = useRef(null);
  const settings = useRef(null);
  const [validationMessage, setValidationMessage] = useState('');
  const validationId = `${generatedId}-validation`;
  const remote = Boolean(loadOptions);
  settings.current = {
    searchLabel,
    searchPlaceholder,
    emptyMessage,
    readOnly,
    selectionRef,
    loadOptions,
    onSelect,
    onClear,
  };

  useLayoutEffect(() => {
    const element = input.current;
    const window = element.ownerDocument.defaultView;
    const $ = getJQuery(window);
    const select = $(element);
    const dialog = element.closest('[role="dialog"], [role="alertdialog"]');
    let pending;
    const ajax = remote
      ? {
          delay: debounceMs,
          transport({ data }, success, failure) {
            const controller = new AbortController();
            pending = controller;
            const request = { abort: () => controller.abort() };
            if (!select.data('select2')?.isOpen()) return request;

            Promise.resolve()
              .then(() =>
                settings.current.loadOptions({
                  search: (data.term ?? '').trim(),
                  page: data.page ?? 1,
                  signal: controller.signal,
                })
              )
              .then((result) => {
                if (!controller.signal.aborted) success(result);
              })
              .catch(() => {
                if (!controller.signal.aborted) failure();
              });
            return request;
          },
        }
      : undefined;
    select.select2({
      width: '100%',
      dropdownParent: $(dialog ?? element.ownerDocument.body),
      dropdownCssClass: 'sporthub-select2-dropdown',
      placeholder,
      matcher: matchOption,
      ajax,
      tags: Boolean(maxTagLength),
      createTag: maxTagLength
        ? ({ term }) => {
            return term.trim() && term.length <= maxTagLength ? { id: term, text: term } : null;
          }
        : undefined,
      minimumInputLength: minChars,
      allowClear: Boolean(onClear),
      language: {
        noResults: () => settings.current.emptyMessage,
        searching: () => 'Đang tìm…',
        loadingMore: () => 'Đang tải thêm…',
        errorLoading: () => 'Không thể tải kết quả. Vui lòng thử lại.',
        inputTooShort: () => `Nhập ít nhất ${minChars} ký tự để tìm kiếm.`,
        removeAllItems: () => 'Xóa lựa chọn',
      },
    });
    const instance = select.data('select2');
    selection.current = instance.$selection[0];
    if (settings.current.selectionRef) settings.current.selectionRef.current = selection.current;

    // Keep the native control in form data, but make Select2 the only interactive control.
    element.hidden = true;
    const cancelLabelActivation = (event) => event.preventDefault();
    const labels = Array.from(element.labels ?? []);
    const activateFromLabel = (event) => {
      if (
        event.defaultPrevented ||
        event.target.closest('a, button, input, select, textarea, .select2-container')
      )
        return;
      event.preventDefault();
      if (!element.matches(':disabled') && !settings.current.readOnly) instance.open();
    };
    const focusSelection = (event) => {
      event.preventDefault();
      if (!instance.isOpen() && !element.matches(':disabled')) selection.current?.focus();
    };
    const closeOnEscape = (event) => {
      if (event.key !== 'Escape' || event.isComposing || !instance.isOpen()) return;
      event.preventDefault();
      event.stopPropagation();
      instance.close();
    };
    const keyboardTargets = [instance.$container[0], instance.dropdown.$dropdown[0]];
    keyboardTargets.forEach((target) => target.addEventListener('keydown', closeOnEscape, true));
    instance.$container[0].addEventListener('click', cancelLabelActivation);
    element.addEventListener('click', focusSelection);
    labels.forEach((label) => label.addEventListener('click', activateFromLabel));
    select.on('change.sporthub', (event) => {
      if (!event.originalEvent) element.dispatchEvent(new window.Event('change', { bubbles: true }));
    });
    select.on('select2:opening.sporthub', (event) => {
      if (element.matches(':disabled') || settings.current.readOnly) event.preventDefault();
    });
    select.on('select2:open.sporthub', () => {
      const search = instance.dropdown.$search;
      search?.attr({
        'aria-label': settings.current.searchLabel,
        placeholder: settings.current.searchPlaceholder,
        spellcheck: 'false',
      });
    });
    select.on('select2:select.sporthub', (event) => settings.current.onSelect?.(event.params.data));
    select.on('select2:clear.sporthub', () => settings.current.onClear?.());
    select.on('select2:close.sporthub', () => pending?.abort());
    const focusInvalid = (event) => {
      event.preventDefault();
      setValidationMessage(element.validationMessage);
      selection.current?.focus();
    };
    element.addEventListener('invalid', focusInvalid);
    const fieldsets = [];
    for (let parent = element.parentElement; parent; parent = parent.parentElement) {
      if (parent.tagName === 'FIELDSET') fieldsets.push(parent);
    }
    const syncDisabled = () => {
      const locked = element.matches(':disabled') || settings.current.readOnly;
      const trigger = selection.current;
      if (locked && instance.isOpen()) select.select2('close');
      trigger.setAttribute('aria-disabled', String(Boolean(locked)));
      trigger.tabIndex = locked ? -1 : (element.getAttribute('data-select2-tab-index') ?? 0);
    };
    const fieldsetObserver = new window.MutationObserver(syncDisabled);
    fieldsets.forEach((fieldset) =>
      fieldsetObserver.observe(fieldset, { attributes: true, attributeFilter: ['disabled'] })
    );
    syncDisabled();

    return () => {
      fieldsetObserver.disconnect();
      pending?.abort();
      clearTimeout(instance.dataAdapter._queryTimeout);
      keyboardTargets.forEach((target) => target.removeEventListener('keydown', closeOnEscape, true));
      instance.$container[0].removeEventListener('click', cancelLabelActivation);
      element.removeEventListener('click', focusSelection);
      element.hidden = false;
      labels.forEach((label) => label.removeEventListener('click', activateFromLabel));
      element.removeEventListener('invalid', focusInvalid);
      if (settings.current.selectionRef) settings.current.selectionRef.current = null;
      selection.current = null;
      select.off('.sporthub').select2('destroy');
    };
  }, [placeholder, remote, minChars, debounceMs, maxTagLength, Boolean(onClear)]);

  useLayoutEffect(() => {
    const element = input.current;
    const $ = getJQuery(element.ownerDocument.defaultView);
    const select = $(element);
    const utils = $.fn.select2.amd.require('select2/utils');
    if (remote || maxTagLength) {
      for (const option of Array.from(element.options)) {
        if (!option.hasAttribute('data-select2-option')) {
          utils.RemoveData(option);
          option.remove();
        }
      }
      element.value = props.value ?? '';
    }
    for (const option of element.options) {
      const cached = utils.GetData(option, 'data');
      if (
        cached &&
        (cached.text !== option.text || cached.id !== option.value || cached.disabled !== option.disabled)
      ) {
        utils.RemoveData(option);
      }
    }
    select.trigger('change.select2');
    const trigger = selection.current;
    const label = element.labels?.[0];
    const labelledBy = props['aria-labelledby'];
    const labelText =
      props['aria-label'] ??
      (label
        ? Array.from(label.childNodes)
            .filter((node) => !node.contains(element))
            .map((node) => node.textContent)
            .join(' ')
            .trim()
        : '');
    if (labelledBy) trigger.setAttribute('aria-labelledby', labelledBy);
    else if (labelText) {
      trigger.removeAttribute('aria-labelledby');
      trigger.setAttribute('aria-label', labelText);
    }
    for (const attribute of ['aria-describedby', 'aria-invalid', 'aria-required', 'aria-busy']) {
      const value = element.getAttribute(attribute);
      if (value === null) trigger.removeAttribute(attribute);
      else trigger.setAttribute(attribute, value);
    }
    if (element.required) trigger.setAttribute('aria-required', 'true');
    if (validationMessage) {
      if (element.validity.valid) setValidationMessage('');
      else {
        trigger.setAttribute('aria-invalid', 'true');
        trigger.setAttribute(
          'aria-describedby',
          [props['aria-describedby'], validationId].filter(Boolean).join(' ')
        );
      }
    }
    if (readOnly || element.matches(':disabled')) {
      trigger.setAttribute('aria-disabled', 'true');
      trigger.tabIndex = -1;
    } else {
      trigger.setAttribute('aria-disabled', 'false');
      trigger.tabIndex = props.tabIndex ?? 0;
    }
  });

  return (
    <span className={`sporthub-select2 ${className}`}>
      <select
        {...props}
        ref={input}
        id={id ?? generatedId}
        disabled={disabled}
        onChange={onChange ?? (remote ? ignoreNativeChange : undefined)}
        data-select2-tab-index={props.tabIndex}
      >
        {children}
      </select>
      {validationMessage && (
        <span id={validationId} role="alert" className="sporthub-select2-validation">
          {validationMessage}
        </span>
      )}
    </span>
  );
}
