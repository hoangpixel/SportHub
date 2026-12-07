import { Children, isValidElement } from 'react';
import { cn } from 'cn';
import { Select2 } from './select2';

function optionText(children) {
  return Children.toArray(children)
    .map((child) => {
      if (typeof child === 'string' || typeof child === 'number') return child;
      return isValidElement(child) ? optionText(child.props.children) : '';
    })
    .join('')
    .trim();
}

function Select({ value, defaultValue, onValueChange, children, className, ...props }) {
  const parts = Children.toArray(children);
  const trigger = parts.find((child) => child.type === SelectTrigger)?.props;
  const content = parts.find((child) => child.type === SelectContent)?.props;
  const selection = Children.toArray(trigger?.children).find((child) => child.type === SelectValue)?.props;
  const { children: _, className: triggerClass, size = 'default', ...triggerProps } = trigger ?? {};
  const { children: options } = content ?? {};
  const placeholder = selection?.placeholder;

  return (
    <Select2
      {...triggerProps}
      {...props}
      value={value == null && value !== undefined ? '' : value}
      defaultValue={defaultValue}
      onChange={(event) => onValueChange?.(event.target.value)}
      placeholder={placeholder}
      className={cn(
        'w-full rounded-lg border border-input bg-background px-2.5 text-sm',
        size === 'sm' ? 'h-7' : 'h-9',
        className,
        triggerClass
      )}
    >
      {placeholder && <option value="" />}
      {options}
    </Select2>
  );
}

function SelectTrigger() {
  return null;
}
function SelectContent() {
  return null;
}
function SelectValue() {
  return null;
}

function SelectItem({ children, label, value, disabled }) {
  return (
    <option value={value} disabled={disabled}>
      {label ?? optionText(children)}
    </option>
  );
}

export { Select, SelectContent, SelectItem, SelectTrigger, SelectValue };
