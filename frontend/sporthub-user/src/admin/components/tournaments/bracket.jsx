import { Trophy, ShieldAlert, Radio } from 'lucide-react';
import { findTeam, matches, tournamentRounds } from '@/services/mock-data';
import { cn } from '@/services/utils';

export function Bracket({ tournamentId }) {
    const rounds = tournamentRounds.filter((r) => r.tournamentId === tournamentId).sort((a, b) => a.order - b.order);
    
    // For a symmetrical bracket, we assume rounds are: QF, SF, Final (or R16, QF, SF, Final)
    // We split matches in half for left and right sides.
    const getRoundMatches = (roundId) => matches.filter(m => m.roundId === roundId).sort((a, b) => a.matchOrder - b.matchOrder);
    
    const finalRound = rounds[rounds.length - 1];
    const sfRound = rounds[rounds.length - 2];
    const qfRound = rounds[rounds.length - 3];
    
    const finalMatch = finalRound ? getRoundMatches(finalRound.id)[0] : null;
    const sfMatches = sfRound ? getRoundMatches(sfRound.id) : [];
    const qfMatches = qfRound ? getRoundMatches(qfRound.id) : [];
    
    const leftQf = qfMatches.slice(0, Math.ceil(qfMatches.length / 2));
    const rightQf = qfMatches.slice(Math.ceil(qfMatches.length / 2));
    
    const leftSf = sfMatches.slice(0, Math.ceil(sfMatches.length / 2));
    const rightSf = sfMatches.slice(Math.ceil(sfMatches.length / 2));

    return (
        <div className="overflow-x-auto bg-transparent p-4 md:p-8 min-h-[500px] flex items-center justify-center text-foreground">
            <div className="flex min-w-[900px] items-stretch justify-center gap-0">
                {/* --- TRÁI: TỨ KẾT --- */}
                {qfRound && (
                    <div className="flex flex-col justify-around gap-4 w-[240px] px-6 py-4">
                        {leftQf.map((m, i) => (
                            <div key={m.id} className="relative">
                                <MatchCard match={m} />
                                {/* Đường nối sang Bán kết */}
                                <div className={cn(
                                    "absolute -right-[24px] w-[24px] border-r-[3px] border-slate-300 dark:border-slate-600",
                                    i % 2 === 0 ? "top-1/2 bottom-[-50%] border-t-[3px] rounded-tr-lg" : "bottom-1/2 top-[-50%] border-b-[3px] rounded-br-lg"
                                )} />
                            </div>
                        ))}
                    </div>
                )}
                
                {/* --- TRÁI: BÁN KẾT --- */}
                {sfRound && (
                    <div className="flex flex-col justify-around gap-4 w-[240px] px-6 py-4">
                        {leftSf.map((m) => (
                            <div key={m.id} className="relative">
                                {/* Đường nối từ Tứ kết vào */}
                                <div className="absolute -left-[24px] top-1/2 w-[24px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                                <MatchCard match={m} />
                                {/* Đường nối sang Chung kết */}
                                <div className="absolute -right-[24px] top-1/2 w-[24px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                            </div>
                        ))}
                    </div>
                )}
                
                {/* --- CHUNG KẾT (TRUNG TÂM) --- */}
                {finalRound && (
                    <div className="flex flex-col justify-center items-center w-[280px] px-6 py-4 relative z-10">
                        <div className="absolute -top-12 flex flex-col items-center">
                            <Trophy className="size-16 text-amber-400 mb-2 drop-shadow-[0_0_15px_rgba(251,191,36,0.5)]" />
                            <span className="font-black text-xl tracking-wider text-foreground uppercase">CHAMPION</span>
                        </div>
                        <div className="relative w-full">
                            {/* Đường nối từ Bán kết Trái */}
                            <div className="absolute -left-[24px] top-1/2 w-[24px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                            
                            {finalMatch ? (
                                <MatchCard match={finalMatch} isFinal />
                            ) : (
                                <div className="h-20 w-full border-[3px] border-dashed border-slate-300 dark:border-slate-600 rounded-lg flex items-center justify-center text-muted-foreground font-semibold bg-card relative z-20">
                                    Chưa xác định
                                </div>
                            )}

                            {/* Đường nối từ Bán kết Phải */}
                            <div className="absolute -right-[24px] top-1/2 w-[24px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                        </div>
                    </div>
                )}
                
                {/* --- PHẢI: BÁN KẾT --- */}
                {sfRound && (
                    <div className="flex flex-col justify-around gap-4 w-[240px] px-6 py-4">
                        {rightSf.map((m) => (
                            <div key={m.id} className="relative">
                                {/* Đường nối sang Chung kết */}
                                <div className="absolute -left-[24px] top-1/2 w-[24px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                                <MatchCard match={m} isRightSide />
                                {/* Đường nối từ Tứ kết vào */}
                                <div className="absolute -right-[24px] top-1/2 w-[24px] border-t-[3px] border-slate-300 dark:border-slate-600" />
                            </div>
                        ))}
                    </div>
                )}

                {/* --- PHẢI: TỨ KẾT --- */}
                {qfRound && (
                    <div className="flex flex-col justify-around gap-4 w-[240px] px-6 py-4">
                        {rightQf.map((m, i) => (
                            <div key={m.id} className="relative">
                                {/* Đường nối vào Bán kết */}
                                <div className={cn(
                                    "absolute -left-[24px] w-[24px] border-l-[3px] border-slate-300 dark:border-slate-600",
                                    i % 2 === 0 ? "top-1/2 bottom-[-50%] border-t-[3px] rounded-tl-lg" : "bottom-1/2 top-[-50%] border-b-[3px] rounded-bl-lg"
                                )} />
                                <MatchCard match={m} isRightSide />
                            </div>
                        ))}
                    </div>
                )}
            </div>
        </div>
    );
}

function MatchCard({ match, isFinal, isRightSide }) {
    if (!match) return null;
    const home = match.homeTeamId ? findTeam(match.homeTeamId) : null;
    const away = match.awayTeamId ? findTeam(match.awayTeamId) : null;
    
    const homeName = home ? (home.shortName || home.name) : '--';
    const awayName = away ? (away.shortName || away.name) : '--';
    
    const live = match.status === 'live';
    const finished = match.status === 'finished';
    
    const homeWin = finished && (match.homeScore ?? 0) > (match.awayScore ?? 0);
    const awayWin = finished && (match.awayScore ?? 0) > (match.homeScore ?? 0);

    return (
        <div className={cn(
            "bg-card border border-slate-300 dark:border-slate-600 rounded-lg shadow-xl overflow-hidden flex flex-col relative z-20",
            isFinal && "ring-2 ring-amber-500/50 transform scale-110",
            live && "ring-1 ring-red-500/50"
        )}>
            {/* Header / Trạng thái trận đấu */}
            <div className="bg-muted px-2 py-1 flex items-center justify-between border-b border-slate-300 dark:border-slate-600">
                <span className="text-[10px] font-semibold text-muted-foreground">
                    {match.time || match.minute || 'Chưa diễn ra'}
                </span>
                {live && (
                    <span className="flex items-center gap-1 text-[9px] font-bold text-red-500 uppercase tracking-wider animate-pulse">
                        <Radio className="size-3" /> Live
                    </span>
                )}
            </div>
            
            {/* Nội dung trận đấu */}
            <div className="flex flex-col">
                <TeamRow name={homeName} score={match.homeScore} isWinner={homeWin} isRightSide={isRightSide} />
                <div className="h-[1px] bg-border w-full" />
                <TeamRow name={awayName} score={match.awayScore} isWinner={awayWin} isRightSide={isRightSide} />
            </div>
        </div>
    );
}

function TeamRow({ name, score, isWinner, isRightSide }) {
    return (
        <div className={cn(
            "flex items-center justify-between px-3 py-2",
            isWinner ? "bg-accent" : "bg-transparent"
        )}>
            {/* Nếu là cánh phải, điểm số hiển thị trước, tên đội sau (để cân xứng) - hoặc giữ nguyên tùy ý. 
                Thường nhánh đấu 2 bên vẫn để (Tên - Điểm). Ta sẽ giữ chuẩn: Tên - Điểm */}
            <div className="flex items-center gap-2">
                {/* Hình cờ/logo mockup */}
                <div className="size-4 rounded-sm bg-muted overflow-hidden shadow-sm flex items-center justify-center text-[8px] font-bold text-muted-foreground">
                    {name !== '--' ? name.substring(0,1) : '-'}
                </div>
                <span className={cn(
                    "text-xs font-semibold truncate max-w-[90px]",
                    isWinner ? "text-foreground" : "text-muted-foreground"
                )}>
                    {name}
                </span>
            </div>
            <span className={cn(
                "text-xs font-mono w-5 text-center",
                isWinner ? "text-amber-400 font-bold" : "text-muted-foreground",
                score === null && "opacity-0"
            )}>
                {score !== null ? score : '-'}
            </span>
        </div>
    );
}



