import { Trophy, Radio, MapPin, Calendar, Clock, Award } from 'lucide-react';
import { findTeam, matches as mockMatches, tournamentRounds as mockRounds } from '@/services/mock-data';
import { cn } from '@/services/utils';

export function Bracket({ tournamentId, bracketRounds, onSelectMatch, allowMock = true }) {
    // If real bracket rounds are provided from API, use them. Otherwise fallback to mock data.
    let rounds = [];
    if (bracketRounds && bracketRounds.length > 0) {
        rounds = bracketRounds.slice().sort((a, b) => a.roundNumber - b.roundNumber);
    } else if (allowMock && tournamentId) {
        rounds = mockRounds.filter((r) => r.tournamentId === tournamentId).sort((a, b) => a.order - b.order);
    }

    const getRoundMatches = (round) => {
        if (round.matches && round.matches.length > 0) {
            return round.matches.slice().sort((a, b) => a.matchNumber - b.matchNumber);
        }
        return allowMock ? mockMatches.filter(m => m.roundId === round.id).sort((a, b) => a.matchOrder - b.matchOrder) : [];
    };

    const finalRound = rounds[rounds.length - 1];
    const sfRound = rounds[rounds.length - 2];
    const qfRound = rounds[rounds.length - 3];

    const finalMatch = finalRound ? getRoundMatches(finalRound)[0] : null;
    const sfMatches = sfRound ? getRoundMatches(sfRound) : [];
    const qfMatches = qfRound ? getRoundMatches(qfRound) : [];

    const leftQf = qfMatches.slice(0, Math.ceil(qfMatches.length / 2));
    const rightQf = qfMatches.slice(Math.ceil(qfMatches.length / 2));

    const leftSf = sfMatches.slice(0, Math.ceil(sfMatches.length / 2));
    const rightSf = sfMatches.slice(Math.ceil(sfMatches.length / 2));

    return (
        <div className="overflow-x-auto bg-transparent p-4 md:p-8 min-h-[520px] flex items-center justify-center text-foreground select-none">
            <div className="flex min-w-[960px] items-stretch justify-center gap-0">
                {/* --- TRÁI: TỨ KẾT --- */}
                {qfRound && (
                    <div className="flex flex-col justify-around gap-6 w-[250px] px-4 py-4">
                        <div className="text-center font-bold text-xs uppercase tracking-wider text-muted-foreground pb-2">
                            {qfRound.name || 'Tứ kết'} (Nhánh A)
                        </div>
                        {leftQf.map((m, i) => (
                            <div key={m.id} className="relative">
                                <MatchCard match={m} onSelect={() => onSelectMatch?.(m)} />
                                {/* Đường nối sang Bán kết */}
                                <div className={cn(
                                    "absolute -right-[20px] w-[20px] border-r-[3px] border-slate-300 dark:border-slate-600",
                                    i % 2 === 0 ? "top-1/2 bottom-[-50%] border-t-[3px] rounded-tr-lg" : "bottom-1/2 top-[-50%] border-b-[3px] rounded-br-lg"
                                )} />
                            </div>
                        ))}
                    </div>
                )}

                {/* --- TRÁI: BÁN KẾT --- */}
                {sfRound && (
                    <div className="flex flex-col justify-around gap-6 w-[250px] px-4 py-4">
                        <div className="text-center font-bold text-xs uppercase tracking-wider text-muted-foreground pb-2">
                            {sfRound.name || 'Bán kết'} 1
                        </div>
                        {leftSf.map((m) => (
                            <div key={m.id} className="relative">
                                <div className="absolute -left-[20px] top-1/2 w-[20px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                                <MatchCard match={m} onSelect={() => onSelectMatch?.(m)} />
                                <div className="absolute -right-[20px] top-1/2 w-[20px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                            </div>
                        ))}
                    </div>
                )}

                {/* --- CHUNG KẾT (TRUNG TÂM) --- */}
                {finalRound && (
                    <div className="flex flex-col justify-center items-center w-[300px] px-4 py-4 relative z-10">
                        <div className="absolute -top-14 flex flex-col items-center">
                            <Trophy className="size-14 text-amber-500 drop-shadow-[0_0_15px_rgba(245,158,11,0.5)] animate-bounce" />
                            <span className="font-black text-sm tracking-widest text-amber-600 dark:text-amber-400 uppercase">CHAMPIONSHIP</span>
                        </div>
                        <div className="relative w-full">
                            <div className="absolute -left-[20px] top-1/2 w-[20px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                            {finalMatch ? (
                                <MatchCard match={finalMatch} isFinal onSelect={() => onSelectMatch?.(finalMatch)} />
                            ) : (
                                <div className="h-24 w-full border-[3px] border-dashed border-slate-300 dark:border-slate-600 rounded-lg flex items-center justify-center text-muted-foreground font-semibold bg-card relative z-20">
                                    Chưa xác định
                                </div>
                            )}
                            <div className="absolute -right-[20px] top-1/2 w-[20px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                        </div>
                    </div>
                )}

                {/* --- PHẢI: BÁN KẾT --- */}
                {sfRound && (
                    <div className="flex flex-col justify-around gap-6 w-[250px] px-4 py-4">
                        <div className="text-center font-bold text-xs uppercase tracking-wider text-muted-foreground pb-2">
                            {sfRound.name || 'Bán kết'} 2
                        </div>
                        {rightSf.map((m) => (
                            <div key={m.id} className="relative">
                                <div className="absolute -left-[20px] top-1/2 w-[20px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                                <MatchCard match={m} isRightSide onSelect={() => onSelectMatch?.(m)} />
                                <div className="absolute -right-[20px] top-1/2 w-[20px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                            </div>
                        ))}
                    </div>
                )}

                {/* --- PHẢI: TỨ KẾT --- */}
                {qfRound && (
                    <div className="flex flex-col justify-around gap-6 w-[250px] px-4 py-4">
                        <div className="text-center font-bold text-xs uppercase tracking-wider text-muted-foreground pb-2">
                            {qfRound.name || 'Tứ kết'} (Nhánh B)
                        </div>
                        {rightQf.map((m, i) => (
                            <div key={m.id} className="relative">
                                <div className={cn(
                                    "absolute -left-[20px] w-[20px] border-l-[3px] border-slate-300 dark:border-slate-600",
                                    i % 2 === 0 ? "top-1/2 bottom-[-50%] border-t-[3px] rounded-tl-lg" : "bottom-1/2 top-[-50%] border-b-[3px] rounded-bl-lg"
                                )} />
                                <MatchCard match={m} isRightSide onSelect={() => onSelectMatch?.(m)} />
                            </div>
                        ))}
                    </div>
                )}
            </div>
        </div>
    );
}

function MatchCard({ match, isFinal, isRightSide, onSelect }) {
    if (!match) return null;

    // Resolve team names
    let homeName = '--';
    let awayName = '--';

    if (match.team1Name || match.team2Name) {
        homeName = match.team1Name || 'Chờ xác định';
        awayName = match.team2Name || 'Chờ xác định';
    } else {
        const home = match.homeTeamId ? findTeam(match.homeTeamId) : null;
        const away = match.awayTeamId ? findTeam(match.awayTeamId) : null;
        homeName = home ? (home.shortName || home.name) : 'Chờ xác định';
        awayName = away ? (away.shortName || away.name) : 'Chờ xác định';
    }

    const homeScore = match.team1Score ?? match.homeScore ?? null;
    const awayScore = match.team2Score ?? match.awayScore ?? null;

    const isLive = match.status === 'live' || match.status === 'IN_PROGRESS';
    const isFinished = match.status === 'finished' || match.status === 'COMPLETED';

    const homeWin = isFinished && (match.winnerTeamId ? match.winnerTeamId === match.team1Id : (homeScore ?? 0) > (awayScore ?? 0));
    const awayWin = isFinished && (match.winnerTeamId ? match.winnerTeamId === match.team2Id : (awayScore ?? 0) > (homeScore ?? 0));

    // Court and scheduled time
    const courtName = match.courtName || (match.courtId ? `Sân #${match.courtId}` : null);
    const timeDisplay = match.scheduledStartAt 
        ? new Date(match.scheduledStartAt).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })
        : (match.time || match.minute || null);

    return (
        <div 
            onClick={onSelect}
            className={cn(
                "bg-card border border-slate-300 dark:border-slate-700 rounded-lg shadow-md hover:shadow-xl transition-all cursor-pointer overflow-hidden flex flex-col relative z-20 hover:scale-[1.02]",
                isFinal && "ring-2 ring-amber-500 shadow-amber-500/20",
                isLive && "ring-2 ring-red-500"
            )}
            title="Bấm để xếp lịch sân hoặc cập nhật tỉ số"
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
                    <span className="flex items-center gap-1 text-[10px] font-bold text-red-500 uppercase tracking-wider animate-pulse">
                        <Radio className="size-3" /> Live
                    </span>
                ) : isFinished ? (
                    <span className="text-[10px] font-semibold text-emerald-600 dark:text-emerald-400">
                        Xong
                    </span>
                ) : (
                    <span className="text-[10px] text-muted-foreground">
                        Sắp đấu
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
                <TeamRow name={homeName} score={homeScore} isWinner={homeWin} isRightSide={isRightSide} />
                <div className="h-[1px] bg-border w-full" />
                <TeamRow name={awayName} score={awayScore} isWinner={awayWin} isRightSide={isRightSide} />
            </div>
        </div>
    );
}

function TeamRow({ name, score, isWinner, isRightSide }) {
    return (
        <div className={cn(
            "flex items-center justify-between px-3 py-2 transition-colors",
            isWinner ? "bg-amber-500/10 dark:bg-amber-400/10" : "bg-transparent"
        )}>
            <div className="flex items-center gap-2 overflow-hidden">
                <div className={cn(
                    "size-5 rounded-md overflow-hidden flex items-center justify-center text-[10px] font-bold shrink-0",
                    isWinner ? "bg-amber-500 text-white" : "bg-muted text-muted-foreground"
                )}>
                    {name !== '--' && name !== 'Chờ xác định' ? name.substring(0, 1).toUpperCase() : '?'}
                </div>
                <span className={cn(
                    "text-xs truncate max-w-[130px]",
                    isWinner ? "font-bold text-amber-700 dark:text-amber-300" : "font-medium text-foreground",
                    name === 'Chờ xác định' && "italic text-muted-foreground"
                )}>
                    {name}
                </span>
            </div>
            <span className={cn(
                "text-xs font-mono font-bold w-6 text-right",
                isWinner ? "text-amber-600 dark:text-amber-400" : "text-muted-foreground",
                score === null && "opacity-20"
            )}>
                {score !== null ? score : '-'}
            </span>
        </div>
    );
}
