import { useState } from 'react';

export default function UserAvatar({ src, name = 'Thành viên', className = '' }) {
  const [failedSrc, setFailedSrc] = useState(null);
  const initials =
    name
      .trim()
      .split(/\s+/)
      .filter(Boolean)
      .slice(-2)
      .map((part) => Array.from(part)[0])
      .join('')
      .toUpperCase() || 'TV';
  return src && src !== failedSrc ? (
    <img
      src={src}
      alt={name}
      referrerPolicy="no-referrer"
      className={className}
      onError={() => setFailedSrc(src)}
    />
  ) : (
    <span
      role="img"
      aria-label={name}
      className={`inline-flex shrink-0 items-center justify-center bg-accent font-bold text-success ${className}`}
    >
      {initials}
    </span>
  );
}
