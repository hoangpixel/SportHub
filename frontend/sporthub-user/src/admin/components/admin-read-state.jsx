import { ReadState } from '@/components/shared/season-ui';
// Localize presentation only; the original error remains available to permission/refresh handlers.
export function AdminReadState({ error, ...props }) {
  const displayError = error?.response ? { ...error, response: { ...error.response, data: {} } } : error;
  return <ReadState {...props} error={displayError} />;
}
