import { useEffect, useRef, useState } from 'react';
import { Trophy, Radio, MapPin, Clock, Shield } from 'lucide-react';
import { cn } from '@/services/utils';

function BracketConnectors({ bracketRef, matches }) {
    const [paths, setPaths] = useState([]);
    useEffect(() => {
        const bracket = bracketRef.current;
        if (!bracket) return;
        const cards = new Map(
            [...bracket.querySelectorAll("[data-bracket-match]")].map((card) => [
                card.dataset.bracketMatch,
                card,
            ])
        );
        function measure() {
            const origin = bracket.getBoundingClientRect();
            setPaths(
                matches.flatMap((match) => {
                    const card = cards.get(String(match.id));
                    const target = match.nextMatchId == null ? null : cards.get(String(match.nextMatchId));
                    if (!card || !target) return [];
                    const a = card.getBoundingClientRect();
                    const b = target.getBoundingClientRect();
                    if (a.left === b.left) return [];
                    const forward = a.left < b.left;
                    const x1 = (forward ? a.right : a.left) - origin.left;
                    const x2 = (forward ? b.left : b.right) - origin.left;
                    const y1 = a.top + a.height / 2 - origin.top;
                    const y2 = b.top + b.height / 2 - origin.top;
                    const middle = (x1 + x2) / 2;
                    return [{ id: match.id, d: `M ${x1} ${y1} H ${middle} V ${y2} H ${x2}` }];
                })
            );
        }
        measure();
        if (typeof ResizeObserver === "undefined") return;
        const observer = new ResizeObserver(measure);
        observer.observe(bracket);
        cards.forEach((card) => observer.observe(card));
        return () => observer.disconnect();
    }, [bracketRef, matches]);
    return (
        <svg
            aria-hidden="true"
            className="pointer-events-none absolute inset-0 size-full text-muted-foreground"
        >
            {paths.map((path) => (
                <path
                    key={path.id}
                    d={path.d}
                    fill="none"
                    stroke="currentColor"
                    strokeWidth="1.5"
                    strokeLinejoin="round"
                />
            ))}
        </svg>
    );
}

const orderedMatches = (round) =>
    (round?.matches ?? []).slice().sort((a, b) => a.matchNumber - b.matchNumber);

export function Bracket({ bracketRounds, onSelectMatch }) {
    const bracketRef = useRef(null);
    const rounds = bracketRounds.slice().sort((a, b) => a.roundNumber - b.roundNumber);
    const finalRound = rounds.at(-1);
    const finalMatches = orderedMatches(finalRound).filter((match) => !match.isThirdPlace);
    const thirdPlaces = rounds.flatMap(orderedMatches).filter((match) => match.isThirdPlace);
    const onMatch = (match) => onSelectMatch && (() => onSelectMatch(match));
    const allMatches = rounds.flatMap(orderedMatches);

    const card = (match, isFinal = false) => (
        <div key={match.id} data-bracket-match={match.id} className="relative">
            <MatchCard match={match} isFinal={isFinal} onSelect={onMatch(match)} />
        </div>
    );

    function column(key, label, matches) {
        return (
            <section key={key} className="flex w-[250px] shrink-0 flex-col gap-5 px-4 py-4">
                <h3 className="text-center text-xs font-bold uppercase tracking-wide text-muted-foreground">
                    {label}
                </h3>
                <div className="flex flex-1 flex-col justify-around gap-5">
                    {matches.map((match) => card(match))}
                </div>
            </section>
        );
    }

    if (!allMatches.length) return <p className="p-6 text-sm text-muted-foreground">Chưa có trận đấu.</p>;

    const semi = rounds.at(-2);
    const quarter = rounds.at(-3);
    const semis = orderedMatches(semi).filter((match) => !match.isThirdPlace);
    const quarters = orderedMatches(quarter).filter((match) => !match.isThirdPlace);
    const leftSemi = semis.filter((match) => match.nextMatchSlot === "TEAM1");
    const leftQuarter = quarters.filter((match) => leftSemi.some((next) => next.id === match.nextMatchId));

    return (
        <div className="min-w-0 max-w-full text-foreground">
            <div
                className="overflow-x-auto p-4 sm:p-6"
                role="region"
                aria-label="Sơ đồ nhánh đấu"
                tabIndex={0}
            >
                <div
                    ref={bracketRef}
                    className={cn(
                        "relative mx-auto flex justify-center",
                        rounds.length > 1 && "min-h-[420px] w-max min-w-full"
                    )}
                >
                    <BracketConnectors bracketRef={bracketRef} matches={allMatches} />
                    {rounds.length > 3 ? (
                        rounds.map((round) =>
                            column(
                                round.id,
                                round.name,
                                orderedMatches(round).filter((match) => !match.isThirdPlace)
                            )
                        )
                    ) : (
                        <>
                            {quarter && column("quarter-left", quarter.name + " (Nhánh A)", leftQuarter)}
                            {semi && column("semi-left", semi.name + " 1", leftSemi)}
                            <section
                                className={cn(
                                    "relative flex min-w-0 flex-col items-center justify-start gap-5 py-4",
                                    rounds.length > 1 ? "w-[280px] shrink-0 px-4" : "w-full max-w-xs"
                                )}
                            >
                                <div className="flex flex-col items-center gap-2">
                                    <Trophy className="size-12 animate-bounce text-warning-text drop-shadow-[0_0_15px_rgba(245,158,11,0.5)] motion-reduce:animate-none" />
                                    <h3 className="text-center text-sm font-black uppercase tracking-widest text-warning-text">
                                        {finalRound.name || "Chung kết"}
                                    </h3>
                                </div>
                                <div className="w-full space-y-3">
                                    {finalMatches.length ? (
                                        finalMatches.map((match) => card(match, true))
                                    ) : (
                                        <p className="rounded-lg border border-dashed bg-card p-5 text-center text-sm text-muted-foreground">
                                            Chưa xác định
                                        </p>
                                    )}
                                </div>
                            </section>
                            {semi &&
                                column(
                                    "semi-right",
                                    semi.name + " 2",
                                    semis.filter((match) => !leftSemi.includes(match))
                                )}
                            {quarter &&
                                column(
                                    "quarter-right",
                                    quarter.name + " (Nhánh B)",
                                    quarters.filter((match) => !leftQuarter.includes(match))
                                )}
                        </>
                    )}
                </div>
            </div>
            {!!thirdPlaces.length && (
                <section className="mx-auto max-w-xs space-y-2 px-4 pb-6">
                    <h3 className="text-center text-sm font-semibold">Tranh hạng ba</h3>
                    {thirdPlaces.map((match) => (
                        <MatchCard key={match.id} match={match} onSelect={onMatch(match)} />
                    ))}
                </section>
            )}
        </div>
    );
}

function MatchCard({ match, isFinal, onSelect }) {
    if (!match) return null;

    const homeName = match.team1Name || "Chờ xác định";
    const awayName = match.team2Name || "Chờ xác định";

    const isLive = match.status === "IN_PROGRESS";
    const isFinished = match.status === "COMPLETED";
    const homeScore = isLive || isFinished ? (match.team1Score ?? null) : null;
    const awayScore = isLive || isFinished ? (match.team2Score ?? null) : null;

    const homeWin =
        isFinished &&
        (match.winnerTeamId ? match.winnerTeamId === match.team1Id : (homeScore ?? 0) > (awayScore ?? 0));
    const awayWin =
        isFinished &&
        (match.winnerTeamId ? match.winnerTeamId === match.team2Id : (awayScore ?? 0) > (homeScore ?? 0));

    // Court and scheduled time
    const courtName = match.courtName || (match.courtId ? `Sân #${match.courtId}` : null);
    const timeDisplay = match.scheduledStartAt
        ? new Date(match.scheduledStartAt).toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit" })
        : null;

    return (
        <div
            onClick={onSelect}
            className={cn(
                "bg-card border border-border rounded-lg shadow-md overflow-hidden flex flex-col relative z-20",
                onSelect && "cursor-pointer transition-all hover:scale-[1.02] hover:shadow-xl",
                isFinal && "ring-2 ring-warning shadow-amber-500/20",
                isLive && "ring-2 ring-destructive"
            )}
            title={onSelect ? "Bấm để xếp lịch sân hoặc cập nhật tỉ số" : undefined}
        >
            {/* Header: Trạng thái & Giờ thi đấu */}
            <div className="bg-muted/80 px-2.5 py-1 flex items-center justify-between border-b border-border text-[11px]">
                <span className="font-semibold text-muted-foreground flex items-center gap-1">
                    {timeDisplay ? (
                        <>
                            <Clock className="size-3" />
                            <span>{timeDisplay}</span>
                        </>
                    ) : (
                        <span className="italic text-[10px]">Chưa xếp lịch</span>
                    )}
                </span>
                {isLive ? (
                    <span className="flex items-center gap-1 text-[10px] font-bold text-destructive uppercase tracking-wider animate-pulse">
                        <Radio className="size-3" /> Live
                    </span>
                ) : isFinished ? (
                    <span className="text-[10px] font-semibold text-primary">Xong</span>
                ) : (
                    <span className="text-[10px] text-muted-foreground">
                        {match.status === "CANCELLED"
                            ? "Đã hủy"
                            : match.status === "WAITING"
                              ? "Chờ kết quả"
                              : "Sắp đấu"}
                    </span>
                )}
            </div>

            {/* Sân thi đấu nếu có */}
            {courtName && (
                <div className="bg-primary/5 px-2.5 py-0.5 text-[10px] text-primary flex items-center gap-1 font-medium border-b border-primary/10">
                    <MapPin className="size-2.5" />
                    <span className="truncate">{courtName}</span>
                </div>
            )}

            {/* Danh sách 2 đội */}
            <div className="flex flex-col">
                <TeamRow name={homeName} logoUrl={match.team1LogoUrl} score={homeScore} isWinner={homeWin} />
                <div className="h-[1px] bg-border w-full" />
                <TeamRow name={awayName} logoUrl={match.team2LogoUrl} score={awayScore} isWinner={awayWin} />
            </div>
        </div>
    );
}

function TeamRow({ name, logoUrl, score, isWinner }) {
    const [failedUrl, setFailedUrl] = useState(null);
    const [loadedUrl, setLoadedUrl] = useState(null);
    const imageUrl = typeof logoUrl === "string" ? logoUrl.trim() : "";
    const imageLoaded = imageUrl && loadedUrl === imageUrl && failedUrl !== imageUrl;
    return (
        <div
            className={cn(
                "flex items-center justify-between px-3 py-2 transition-colors",
                isWinner ? "bg-warning/10" : "bg-transparent"
            )}
        >
            <div className="flex items-center gap-2 overflow-hidden">
                <div
                    className={cn(
                        "relative size-5 rounded-md overflow-hidden flex items-center justify-center text-[10px] font-bold shrink-0",
                        isWinner ? "bg-warning text-warning-foreground" : "bg-muted text-muted-foreground"
                    )}
                >
                    {imageUrl && failedUrl !== imageUrl && (
                        <img
                            src={imageUrl}
                            alt={`Logo ${name}`}
                            className={cn(
                                "absolute inset-0 size-full object-contain",
                                !imageLoaded && "invisible"
                            )}
                            onLoad={() => setLoadedUrl(imageUrl)}
                            onError={() => setFailedUrl(imageUrl)}
                        />
                    )}
                    {!imageLoaded && <Shield className="size-3.5" aria-hidden="true" />}
                </div>
                <span
                    className={cn(
                        "text-xs truncate min-w-0",
                        isWinner ? "font-bold text-warning-text" : "font-medium text-foreground",
                        name === "Chờ xác định" && "italic text-muted-foreground"
                    )}
                >
                    {name}
                </span>
            </div>
            <span
                className={cn(
                    "text-xs font-mono font-bold w-6 shrink-0 text-right",
                    isWinner ? "text-warning-text" : "text-muted-foreground",
                    score === null && "opacity-20"
                )}
            >
                {score !== null ? score : "-"}
            </span>
        </div>
    );
}
