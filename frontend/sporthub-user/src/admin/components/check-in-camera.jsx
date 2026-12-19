import { useEffect, useRef, useState } from 'react';

export function CheckInCamera({ onCode }) {
  const videoRef = useRef(null);
  const [status, setStatus] = useState('opening');

  useEffect(() => {
    const video = videoRef.current;
    let active = true;
    let stream;
    let timer;
    function stop() {
      clearInterval(timer);
      stream?.getTracks().forEach((track) => track.stop());
      video.srcObject = null;
    }

    async function start() {
      if (!navigator.mediaDevices?.getUserMedia) {
        setStatus('unsupported');
        return;
      }
      try {
        const { default: decode } = await import('jsqr');
        if (!active) return;
        stream = await navigator.mediaDevices.getUserMedia({
          video: { facingMode: { ideal: 'environment' } },
          audio: false,
        });
        if (!active) {
          stop();
          return;
        }
        video.srcObject = stream;
        await video.play();
        if (!active) return;
        const canvas = document.createElement('canvas');
        const context = canvas.getContext('2d', { willReadFrequently: true });
        if (!context) throw new Error('Camera canvas unavailable.');
        setStatus('ready');
        timer = setInterval(() => {
          if (video.readyState < 2 || !video.videoWidth) return;
          try {
            const scale = Math.min(1, 720 / Math.max(video.videoWidth, video.videoHeight));
            const width = Math.max(1, Math.round(video.videoWidth * scale));
            const height = Math.max(1, Math.round(video.videoHeight * scale));
            if (canvas.width !== width) canvas.width = width;
            if (canvas.height !== height) canvas.height = height;
            context.drawImage(video, 0, 0, width, height);
            const pixels = context.getImageData(0, 0, width, height);
            const result = decode(pixels.data, width, height, { inversionAttempts: 'dontInvert' });
            if (result) {
              stop();
              onCode(result.data);
            }
          } catch {
            stop();
            setStatus('error');
          }
        }, 180);
      } catch {
        stop();
        if (active) setStatus('error');
      }
    }

    start();
    return () => {
      active = false;
      stop();
    };
  }, [onCode]);

  return (
    <div className="space-y-2">
      <video
        ref={videoRef}
        muted
        playsInline
        className={status === 'ready' ? 'aspect-video w-full rounded-xl bg-black object-contain' : 'hidden'}
        aria-label="Camera quét mã QR check-in"
      />
      {status === 'unsupported' || status === 'error' ? (
        <p role="alert" className="text-sm text-destructive">
          {status === 'unsupported' ? 'Camera cần HTTPS hoặc localhost.' : 'Không mở hoặc đọc được camera.'}
          {" Bạn có thể tìm lượt đặt trong danh sách."}
        </p>
      ) : (
        <p role="status" className="text-sm text-muted-foreground">
          {status === 'ready' ? 'Đưa mã QR của khách vào khung hình.' : 'Đang mở camera…'}
        </p>
      )}
    </div>
  );
}
