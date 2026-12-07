import { useEffect, useState } from 'react';
import { Input } from '@/components/ui/input';
import { Button } from '@/components/ui/button';
import { apiError } from '@/services/venueService';

export const selectClass = 'h-10 w-full rounded-md border bg-background px-3 text-sm';

export function useRemote(load, dependencies = []) {
  const [revision, setRevision] = useState(0);
  const [state, setState] = useState({ data: null, error: '', loading: true });
  useEffect(() => {
    let current = true;
    setState({ data: null, error: '', loading: true });
    Promise.resolve()
      .then(load)
      .then((data) => {
        if (current) setState({ data, error: '', loading: false });
      })
      .catch((error) => {
        if (current) setState({ data: null, error: apiError(error), loading: false });
      });
    return () => {
      current = false;
    };
  }, [...dependencies, revision]);
  return { ...state, reload: () => setRevision((value) => value + 1) };
}

export function RemoteState({ resource }) {
  if (resource.loading)
    return (
      <p role="status" className="py-6 text-muted-foreground">
        Đang tải dữ liệu...
      </p>
    );
  if (resource.error)
    return (
      <div role="alert" className="my-4 rounded-lg border border-destructive p-4 space-y-3">
        <p>{resource.error}</p>
        <Button type="button" variant="outline" onClick={resource.reload}>
          Thử lại
        </Button>
      </div>
    );
  return null;
}

export function Field({ label, value, onChange, ...props }) {
  return (
    <label className="grid gap-1.5 text-sm font-medium">
      {label}
      <Input {...props} value={value ?? ''} onChange={(event) => onChange(event.target.value)} />
    </label>
  );
}
