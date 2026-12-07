export function BookingHistoryDate({ value }) {
  const [year, month, day] = (value || "").slice(0, 10).split("-");
  if (!day)
    return <span className="rounded-lg bg-muted p-2 text-xs text-muted-foreground">Chưa có ngày</span>;
  return (
    <time
      dateTime={`${year}-${month}-${day}`}
      className="block w-[76px] overflow-hidden rounded-xl border border-border bg-muted text-center"
    >
      <span className="block border-b border-border bg-accent px-2 py-1.5 text-[10px] font-bold uppercase">
        Tháng {Number(month)}
      </span>
      <span className="block pt-2 text-3xl font-extrabold tabular-nums">{day}</span>
      <span className="block pb-2 text-[11px] text-muted-foreground">{year}</span>
    </time>
  );
}
