import { useState } from 'react';
import { Input } from '@/components/ui/input';
import { normalizeLocation } from '@/services/venue-location';

export function WardSearch({ wards, disabled, loading, error, onSelect }) {
  const [search, setSearch] = useState("");
  const query = normalizeLocation(search);
  const matches =
    query && !loading && !error ? wards.filter((ward) => normalizeLocation(ward.name).includes(query)) : [];

  function choose(name) {
    setSearch("");
    onSelect(name);
  }

  return (
    <div className="space-y-1.5">
      <Input
        type="search"
        autoComplete="off"
        aria-label="Tìm phường, xã"
        placeholder="Tìm phường, xã…"
        value={search}
        disabled={disabled}
        onInput={(event) => setSearch(event.currentTarget.value)}
        onKeyDown={(event) => {
          if (event.key !== "Enter" || event.nativeEvent.isComposing) return;
          event.preventDefault();
          if (matches.length === 1) choose(matches[0].name);
        }}
      />
      {matches.length > 0 && (
        <ul
          aria-label="Kết quả tìm phường, xã hoặc đặc khu"
          className="max-h-40 overflow-y-auto rounded-lg border bg-popover p-1"
        >
          {matches.map((ward) => (
            <li key={ward.code ?? ward.name}>
              <button
                type="button"
                className="w-full rounded-md px-2.5 py-1.5 text-left text-sm hover:bg-accent focus-visible:bg-accent"
                onClick={() => choose(ward.name)}
              >
                {ward.name}
              </button>
            </li>
          ))}
        </ul>
      )}
      {query && !loading && !error && !matches.length && (
        <p role="status" className="text-xs text-muted-foreground">
          Không tìm thấy phường, xã hoặc đặc khu.
        </p>
      )}
    </div>
  );
}
