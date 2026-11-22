import { useEffect, useRef, useState } from 'react';
import { Button } from '@/components/ui/button';

export default function TeamLogoPicker({ currentUrl, file, onChange, disabled }) {
  const input = useRef(null);
  const [preview, setPreview] = useState(null);
  const [error, setError] = useState('');
  useEffect(() => {
    if (!file) { setPreview(null); return; }
    const url = URL.createObjectURL(file); setPreview(url);
    return () => URL.revokeObjectURL(url);
  }, [file]);
  const select = event => {
    const chosen = event.target.files?.[0];
    if (!chosen) return;
    if (!/\.(jpe?g|png|webp)$/i.test(chosen.name) || (chosen.type && !['image/jpeg','image/png','image/webp'].includes(chosen.type))) {
      setError('Chỉ chọn JPG, JPEG, PNG hoặc WEBP.'); event.target.value = ''; return;
    }
    if (!chosen.size || chosen.size > 5 * 1024 * 1024) { setError('Ảnh phải có dữ liệu và không vượt quá 5MB.'); event.target.value = ''; return; }
    setError(''); onChange(chosen);
  };
  return <div className="space-y-2">
    <input ref={input} className="sr-only" aria-label="File logo đội" type="file" accept=".jpg,.jpeg,.png,.webp,image/jpeg,image/png,image/webp" disabled={disabled} onChange={select} />
    <Button type="button" variant="outline" disabled={disabled} onClick={() => input.current?.click()}>Chọn ảnh logo</Button>
    {(preview || currentUrl) && <img src={preview || currentUrl} alt="Xem trước logo đội" className="size-24 rounded-xl object-cover" />}
    {file && <p className="text-xs text-muted-foreground">{file.name} · ảnh sẽ được upload khi lưu đội.</p>}
    <p className="text-xs text-muted-foreground">JPG/JPEG/PNG/WEBP, tối đa 5MB.</p>
    {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
  </div>;
}
