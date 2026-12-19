import { useEffect, useRef, useState } from 'react';

export function remainingHoldSeconds(deadline, serverNow, observedAt, localNow = Date.now()) {
  const end = Date.parse(deadline);
  const start = Date.parse(serverNow);
  if (!Number.isFinite(end) || !Number.isFinite(start)) return null;
  return Math.max(0, Math.ceil((end - start - Math.max(0, localNow - observedAt)) / 1000));
}

export function BookingHold({ deadline, serverNow, onExpired }) {
  const [observation, setObservation] = useState(() => ({ at: Date.now(), deadline, serverNow }));
  const [tick, setTick] = useState(Date.now());
  const notified = useRef(false);
  useEffect(() => {
    setObservation({ at: Date.now(), deadline, serverNow });
    notified.current = false;
    const timer = setInterval(() => setTick(Date.now()), 1000);
    return () => clearInterval(timer);
  }, [deadline, serverNow]);
  const remaining = remainingHoldSeconds(observation.deadline, observation.serverNow, observation.at, tick);
  useEffect(() => {
    if (remaining === 0 && !notified.current) {
      notified.current = true;
      onExpired?.();
    }
  }, [remaining, onExpired]);
  if (remaining == null)
    return (
      <p className="text-xs text-muted-foreground">Chưa xác minh được hạn giữ chỗ. Vui lòng tải lại đơn.</p>
    );
  return (
    <div className="text-sm space-y-1" role="status">
      <p>
        Giữ chỗ đến: <strong>{new Date(deadline).toLocaleString('vi-VN')}</strong>
      </p>
      <p>
        {remaining > 0
          ? 'Còn ' + Math.floor(remaining / 60) + ':' + String(remaining % 60).padStart(2, '0')
          : 'Đã hết thời gian giữ chỗ; đang kiểm tra server.'}
      </p>
      <p className="text-xs text-muted-foreground">
        Đồng hồ chỉ để hiển thị; server quyết định trạng thái cuối cùng.
      </p>
    </div>
  );
}
