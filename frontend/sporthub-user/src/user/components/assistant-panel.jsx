import { useEffect, useId, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { Sparkles } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { formatVND } from '@/services/venueService';
import { askAssistantFaq, assistantError, assistantStatus, searchWithAssistant } from '@/services/assistantService';
import './assistant-panel.css';

const questionLimit = 400;
const placeholders = {
  faq: 'Ví dụ: Tôi muốn tham gia giải đấu',
  venue: 'Tìm sân cầu lông ở Tân Bình tối mai, tối đa 200k/giờ',
  openPlay: 'Tìm kèo cầu lông ở Tân Bình còn ít nhất hai chỗ',
};

export function AssistantPanel(props) {
  return <AssistantConversation key={props.scope} {...props} />;
}

function AssistantConversation({ scope, initialQuestion = '', onSource, onSupport }) {
  const id = useId();
  const isFaq = scope === 'faq';
  const [enabled, setEnabled] = useState(null);
  const [question, setQuestion] = useState(initialQuestion.slice(0, questionLimit));
  const [submittedQuestion, setSubmittedQuestion] = useState('');
  const [pending, setPending] = useState(false);
  const [result, setResult] = useState(null);
  const [error, setError] = useState('');
  const [announcement, setAnnouncement] = useState('');
  const active = useRef(null);
  const conversationId = useRef(null);
  const nextTurn = useRef(0);

  useEffect(() => setQuestion(initialQuestion.slice(0, questionLimit)), [initialQuestion]);

  useEffect(() => {
    const status = new AbortController();
    assistantStatus(status.signal).then((value) => {
      if (!status.signal.aborted) setEnabled(value);
    }).catch(() => {
      if (!status.signal.aborted) setEnabled(null);
    });
    return () => {
      status.abort();
      active.current?.abort();
    };
  }, []);

  async function submit(query) {
    active.current?.abort();
    const request = new AbortController();
    const turn = ++nextTurn.current;
    active.current = request;
    setPending(true);
    setResult(null);
    setError('');
    setAnnouncement('');
    if (isFaq) setSubmittedQuestion(query);

    try {
      const response = isFaq
        ? await askAssistantFaq(query, conversationId.current, request.signal)
        : await searchWithAssistant(scope, query, conversationId.current, request.signal);
      if (!request.signal.aborted && active.current === request) {
        conversationId.current = response.conversationId ?? response.clarificationId ?? null;
        setResult({ ...response, turn });
        setEnabled(true);
        if (!isFaq && response.status === 'clarify') {
          setQuestion((current) => current.trim() === query ? '' : current);
        }
      }
    } catch (failure) {
      if (!request.signal.aborted && active.current === request) {
        setError(assistantError(failure));
        if (failure.response?.data?.code === 'AI_DISABLED') setEnabled(false);
      }
    } finally {
      if (active.current === request) {
        active.current = null;
        if (!request.signal.aborted) setPending(false);
      }
    }
  }

  function stopRequest() {
    const request = active.current;
    active.current = null;
    request?.abort();
    setPending(false);
  }

  const title = isFaq ? 'Hỏi SportHub' : 'Tìm bằng AI';
  const fallback = isFaq ? 'Bạn vẫn có thể xem các câu hỏi thường gặp bên dưới.'
    : 'Bạn vẫn có thể tìm bằng bộ lọc bên dưới.';
  const reply = result && (isFaq ? result.answer
    : result.message ?? (result.status === 'empty' ? 'Chưa có kết quả phù hợp. Bạn có thể sửa câu tìm và gửi lại.' : null));

  return (
    <section id={isFaq ? 'hoi-sporthub' : 'tim-bang-ai'} aria-labelledby={`${id}-heading`}
      className="scroll-mt-24 space-y-3 rounded-2xl border border-border bg-card p-4 shadow-xs sm:p-5">
      <h3 id={`${id}-heading`} className="flex items-center gap-2 text-sm font-extrabold text-foreground">
        <Sparkles className="size-4 text-primary" aria-hidden="true" /> {title}
      </h3>

      {enabled === false && !error ? (
        <p className="text-sm text-muted-foreground">Trợ lý AI đang tắt. {fallback}</p>
      ) : (
        <form className="flex flex-col gap-2 sm:flex-row" onSubmit={(event) => {
          event.preventDefault();
          if (question.trim()) void submit(question.trim());
        }}>
          <Input className="min-w-0 flex-1" type="text" value={question} maxLength={questionLimit} required
            aria-label={title}
            placeholder={result?.status === 'clarify' ? 'Nhập câu trả lời hoặc câu tìm mới' : placeholders[scope]}
            onChange={(event) => setQuestion(event.target.value)} />
          <Button type="submit" disabled={!question.trim()}>{isFaq ? 'Gửi câu hỏi' : 'Tìm'}</Button>
        </form>
      )}

      {pending && (
        <div className="flex items-center gap-3">
          <p role="status" className="text-sm text-muted-foreground">{isFaq ? 'SportHub đang trả lời…' : 'SportHub đang tìm…'}</p>
          <Button type="button" variant="ghost" size="sm" onClick={stopRequest}>Dừng</Button>
        </div>
      )}
      {error && <p role="alert" className="text-sm text-destructive">{error} {fallback}</p>}
      {reply && <AssistantReply key={result.turn} text={reply} onComplete={setAnnouncement} />}

      {isFaq && result && (
        <div className="space-y-3 text-sm">
          {!!result.sources?.length && (
            <div>
              <p className="text-xs font-semibold text-muted-foreground">Nguồn SportHub</p>
              <ul className="mt-1 space-y-1">
                {result.sources.map((source) => (
                  <li key={source.id}>
                    {source.path.startsWith('/#faq-') ? (
                      <a className="text-sm font-medium underline underline-offset-2" href={source.path}
                        onClick={() => onSource?.(source.id)}>{source.title}</a>
                    ) : (
                      <Link className="text-sm font-medium underline underline-offset-2" to={source.path}>{source.title}</Link>
                    )}
                  </li>
                ))}
              </ul>
            </div>
          )}
          {result.action === 'support' && (
            <Button type="button" variant="outline" onClick={onSupport}>Liên hệ hỗ trợ</Button>
          )}
          {result.action === 'openPlay' && (
            <Link className="inline-block text-sm font-bold underline underline-offset-2" to={{
              pathname: '/open-play', hash: '#tim-bang-ai',
            }} state={{ assistantQuestion: submittedQuestion }}>Tìm kèo Open Play</Link>
          )}
        </div>
      )}

      {!isFaq && result && result.status !== 'clarify' && <SearchResults scope={scope} result={result} />}
      <span role="status" aria-atomic="true" className="sr-only">{announcement}</span>
    </section>
  );
}

export function splitGraphemes(text) {
  if (typeof Intl.Segmenter === 'function') {
    return Array.from(new Intl.Segmenter('vi', { granularity: 'grapheme' }).segment(text), ({ segment }) => segment);
  }
  return text.match(/\P{M}\p{M}*|\p{M}+/gu) ?? [];
}

const reducedMotionQuery = '(prefers-reduced-motion: reduce)';

function AssistantReply({ text, onComplete }) {
  const [clusters] = useState(() => splitGraphemes(text));
  const [revealed, setRevealed] = useState(() => window.matchMedia?.(reducedMotionQuery)?.matches ? clusters.length : 0);
  const done = revealed >= clusters.length;

  useEffect(() => {
    if (done) onComplete(text);
  }, [done, onComplete, text]);

  useEffect(() => {
    if (done) return;
    const motion = window.matchMedia?.(reducedMotionQuery);
    if (motion?.matches) {
      setRevealed(clusters.length);
      return;
    }

    const started = performance.now();
    const duration = Math.min(2400, Math.max(500, clusters.length * 21));
    const timer = window.setInterval(() => {
      const progress = (performance.now() - started) / duration;
      setRevealed(Math.min(clusters.length, Math.floor(progress * clusters.length)));
    }, 24);
    const onMotionChange = (event) => {
      if (event.matches) setRevealed(clusters.length);
    };
    motion?.addEventListener?.('change', onMotionChange);
    return () => {
      window.clearInterval(timer);
      motion?.removeEventListener?.('change', onMotionChange);
    };
  }, [clusters, done]);

  return (
    <div className="space-y-1">
      <p className="min-h-5 whitespace-pre-line text-sm" aria-hidden="true" data-assistant-reply>
        {done ? text : clusters.slice(0, revealed).join('')}
        {!done && <span className="assistant-reply-caret" data-assistant-caret />}
      </p>
      {!done && (
        <Button type="button" variant="ghost" size="sm" onClick={() => setRevealed(clusters.length)}>Hiện ngay</Button>
      )}
    </div>
  );
}

function localDateTime(value) {
  const [date, time] = value.split('T');
  return `${date.split('-').reverse().join('/')} · ${time.slice(0, 5)}`;
}

function SearchResults({ scope, result }) {
  const venue = scope === 'venue';
  const items = venue ? result.venues : result.openPlay;
  return (
    <div className="space-y-3">
      {items.length > 0 && (
        <ul className="grid gap-2 md:grid-cols-2">
          {items.map((item) => (
            <li key={item.id} className="space-y-1 rounded-xl border border-border p-3 text-sm">
              <h4 className="font-bold">{venue ? item.name : item.title}</h4>
              <p className="break-words text-xs text-muted-foreground">{[!venue && item.venue, item.address, item.sport].filter(Boolean).join(' · ')}</p>
              {venue && item.priceVnd != null && (
                <p className="text-xs">{item.courtName} · {localDateTime(`${item.date}T${item.startTime}`)}–{item.endTime} · {formatVND(item.priceVnd)} / khung</p>
              )}
              {!venue && (
                <p className="text-xs">{localDateTime(item.startsAt)}–{item.endsAt.slice(11, 16)} · Còn {item.availableSlots} chỗ
                  {item.feePerPersonVnd != null && ` · ${formatVND(item.feePerPersonVnd)} / người`}</p>
              )}
              <div className="flex flex-wrap gap-x-3 pt-1">
                {(!venue || item.priceVnd != null || !item.courtId) && (
                  <Link className="text-xs font-semibold underline underline-offset-2" to={venue ? `/venues/${item.id}` : `/open-play/${item.id}`}>
                    {venue ? 'Xem sân' : 'Xem kèo'}
                  </Link>
                )}
                {venue && item.courtId && (
                  <Link className="text-xs font-semibold underline underline-offset-2" to={{
                    pathname: `/court-booking/${item.courtId}`,
                    search: item.date ? `?date=${item.date}` : '',
                  }}>Chọn giờ</Link>
                )}
              </div>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
