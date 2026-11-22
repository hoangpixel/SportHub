using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.DTOs.Rank;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase4.Verify;
using SportHub.RankSeasons.Phase5.Verify;

namespace SportHub.RankSeasons.Phase6.Verify;

internal sealed class Phase6Suite(string cs,string folder,MatchFixtures journal)
{
    public int Assertions {get;private set;}
    private void Check(bool value,string reason){Assertions++;if(!value)throw new Exception(reason);}
    private AppDbContext Context(params IInterceptor[] extra)=>new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs)
        .AddInterceptors(new FixtureCommitJournal(journal,folder)).AddInterceptors(extra).Options);
    private static RankedMatchService Matches(AppDbContext c)=>new(c,new(c),new TeamEloPolicyV1(new EloRatingService()),TimeProvider.System);
    private async Task<RankSeasonDiagnosticReport> Inspect(int sport)
    {await using var c=Context();return await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync([sport]);}
    private Task<TournamentFixture> Create(string name,bool activate=true)=>new Phase4Suite(cs,folder,journal).Create(name,activate:activate);
    private async Task Start(TournamentFixture f)
    {await using var c=Context();var r=await Matches(c).StartAsync(f.Match,f.Selected,f.Actor);Check(r.Success,"Start: "+r.Code);}
    private async Task Result(TournamentFixture f,MatchResultCommand? cmd=null)
    {await using var c=Context();var r=await Matches(c).RecordResultAsync(f.Match,cmd??new(1,0),f.Actor);Check(r.Success,"Result: "+r.Code);}
    private async Task Close(TournamentFixture f)
    {await using var c=Context();await new RankSeasonRepository(c).TransitionAsync(f.Group.SeasonId,RankSeasonStatus.CLOSING,DateTime.UtcNow);}
    private static SeasonDiagnostic Season(RankSeasonDiagnosticReport r,int id)=>r.Sports.SelectMany(s=>s.Seasons).Single(s=>s.Id==id);
    private static IEnumerable<DiagnosticFinding> Findings(RankSeasonDiagnosticReport r)=>r.Sports.SelectMany(s=>s.Findings
        .Concat(s.UnenrolledRanks.SelectMany(r=>r.Findings)).Concat(s.Matches.SelectMany(m=>m.Findings))
        .Concat(s.Seasons.SelectMany(s=>s.Findings.Concat(s.Ranks.SelectMany(r=>r.Findings)))));
    private static bool Has(RankSeasonDiagnosticReport r,DiagnosticCode code)=>Findings(r).Any(f=>f.Code==code);
    public IEnumerable<(string,Func<Task>)> Cases()
    {
        yield return("A clean fresh/CLOSED snapshot diagnostics",Clean);
        yield return("B valid legacy carry-forward is accepted",Carry);
        yield return("C missing activation proof",MissingProof);
        yield return("D missing enrollment",MissingEnrollment);
        yield return("E unbound legacy Match provenance",MissingSeason);
        yield return("F completed legacy Match missing result sequence",MissingSequence);
        yield return("G broken Elo receipt chain",BrokenChain);
        yield return("H counter baseline mismatch",Counters);
        yield return("I wrong Sport and frozen roster",SportRoster);
        yield return("J empty Season A/B/C remain fail-closed",Empty);
        yield return("K FORFEIT-only evidence is not empty",Forfeit);
        yield return("L pending ranked Match is not empty",Pending);
        yield return("M concurrent result/closing/finalize/rollback",Concurrency);
        yield return("N server-enforced read-only consistent inventory",ReadOnly);
        yield return("O dry-run has no database mutations",DryRun);
        yield return("P readiness/no-data/scope/operational approval boundaries",Readiness);
    }
    private async Task Clean()
    {
        var f=await Create("clean");await Start(f);await Result(f);await Close(f);
        var report=await Inspect(f.Group.SportId);var s=Season(report,f.Group.SeasonId);
        Check(s.EvidenceConsistent && s.CandidateGateEligible && report.Sports.Single().DataReadiness=="EVIDENCE_CONSISTENT","Clean fixture was not recognized.");
        await DiagnosticArtifacts.SaveAsync(Path.Combine(folder,"clean-example"),report);
        await using(var c=Context())
            Check((await new RankSeasonFinalizeService(c,new MatchEvidenceCompletionGate(c,new(c),Matches(c)),TimeProvider.System).FinalizeAsync(f.Group.SeasonId)).Outcome==SeasonFinalizeOutcome.Finalized,"Fixture candidate finalize failed.");
        var closed=Season(await Inspect(f.Group.SportId),f.Group.SeasonId);
        Check(closed.EvidenceConsistent && !closed.CandidateGateEligible && closed.Ranks.All(r=>r.ObservationBasis=="IMMUTABLE_SEASON_SNAPSHOT"),"CLOSED was compared with post-reset live ratings.");
    }
    private async Task Carry()
    {
        var f=await Create("carry",activate:false);
        await using(var c=Context())
        {
            await c.UserSportRanks.Where(r=>r.SportId==f.Group.SportId && r.UserId==f.Selected[0]).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RatingPoints,600).SetProperty(r=>r.RankTier,RankTier.DIAMOND).SetProperty(r=>r.RankedMatches,30).SetProperty(r=>r.Wins,20).SetProperty(r=>r.Losses,10));
            await new SeasonEnrollmentService(c,TimeProvider.System).ActivateAsync(f.Group.SeasonId);
        }
        await Start(f);await Result(f);await Close(f);var report=await Inspect(f.Group.SportId);
        Check(Has(report,DiagnosticCode.LEGACY_BASELINE_OBSERVED) && Season(report,f.Group.SeasonId).CandidateGateEligible &&
            report.Sports.Single().InstallationProfile=="FRESH_OR_EXPLAINED_CARRY_FORWARD","Valid carry-forward was treated as unexplained legacy.");
        await DiagnosticArtifacts.SaveAsync(Path.Combine(folder,"carry-example"),report);
    }
    private async Task MissingProof()
    {
        var g=await journal.Parents.CreateAsync("noproof",[350],cs,Path.Combine(folder,"parents.json"),initialStatus:RankSeasonStatus.UPCOMING,zeroCounters:true);
        await using(var c=Context())await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET Status='ACTIVE',Version=2 WHERE Id={g.SeasonId}");
        var report=await Inspect(g.SportId);
        Check(Has(report,DiagnosticCode.MISSING_ACTIVATION_PROOF) && !Season(report,g.SeasonId).EvidenceConsistent,"Legacy activation proof was fabricated.");
    }
    private async Task MissingEnrollment()
    {
        var f=await Create("noenroll");await Start(f);await Result(f);await Close(f);
        await using(var c=Context())await c.UserSeasonEnrollments.Where(e=>e.SeasonId==f.Group.SeasonId && e.UserId==f.Selected[0]).ExecuteDeleteAsync();
        Check(Has(await Inspect(f.Group.SportId),DiagnosticCode.MISSING_ENROLLMENT),"Missing enrollment was not classified.");
    }
    private async Task<int> LegacyMatch(TournamentFixture f,int? season,bool completed)
    {
        await using var c=Context();await using var tx=await c.Database.BeginTransactionAsync();var sql=new MatchIntegrationRepository(c);
        await using var number=sql.Command("SELECT COALESCE(MAX(match_number),0)+1 FROM matches WHERE round_id=(SELECT round_id FROM matches WHERE id=@match)",("@match",f.Match));
        var next=Convert.ToInt32(await number.ExecuteScalarAsync());
        await sql.ExecuteAsync("""
            INSERT INTO matches(tournament_id,round_id,match_number,tournament_team1_id,tournament_team2_id,status,
              actual_start_at,started_by,start_roster_count,rank_season_id,rank_season_version)
            SELECT tournament_id,round_id,@number,tournament_team1_id,tournament_team2_id,@status,
              UTC_TIMESTAMP(6),@actor,2,@season,@version FROM matches WHERE id=@match
            """,("@number",next),("@status",completed?"COMPLETED":"IN_PROGRESS"),("@actor",f.Actor),
            ("@season",season),("@version",season is null?null:2),("@match",f.Match));
        await using var id=sql.Command("SELECT LAST_INSERT_ID()");var value=Convert.ToInt32(await id.ExecuteScalarAsync());
        // Intentionally incomplete, owned legacy fixture: never fabricate rating receipts.
        journal.Add("matches",value);journal.Save(folder);await tx.CommitAsync();return value;
    }
    private async Task MissingSeason()
    {
        var f=await Create("noseason");var id=await LegacyMatch(f,null,false);await Close(f);
        var report=await Inspect(f.Group.SportId);
        Check(report.Sports.Single().Matches.Single(m=>m.Id==id).Findings.Any(f=>f.Code==DiagnosticCode.MISSING_SEASON_PROVENANCE),"Unbound legacy Match was not classified.");
        Check(Season(report,f.Group.SeasonId).Activity==SeasonActivity.D_PENDING_OR_UNBOUND_ACTIVITY,"Unbound pending activity was called empty.");
        // A residual binding on an otherwise SCHEDULED row is evidence of an incomplete legacy write.
        await using(var c=Context())await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE matches SET rank_season_id={f.Group.SeasonId} WHERE id={f.Match}");
        var scheduled=(await Inspect(f.Group.SportId)).Sports.Single().Matches.Single(m=>m.Id==f.Match);
        Check(scheduled.Findings.Any(f=>f.Code==DiagnosticCode.UNKNOWN_OR_UNVERIFIABLE) && !scheduled.Findings.Any(f=>f.Code==DiagnosticCode.CLEAN),
            "A scheduled Match with residual Season provenance was falsely classified CLEAN.");
    }
    private async Task MissingSequence()
    {
        var f=await Create("noseq");var id=await LegacyMatch(f,f.Group.SeasonId,true);await Close(f);
        var report=await Inspect(f.Group.SportId);
        Check(report.Sports.Single().Matches.Single(m=>m.Id==id).Findings.Any(f=>f.Code==DiagnosticCode.MISSING_RESULT_SEQUENCE),"Missing result sequence was not classified.");
    }
    private async Task BrokenChain()
    {
        var f=await Create("chain");await Start(f);await Result(f);await Close(f);
        await using(var c=Context())await c.UserSportRanks.Where(r=>r.SportId==f.Group.SportId && r.UserId==f.Selected[0]).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RatingPoints,r=>r.RatingPoints+1));
        Check(Has(await Inspect(f.Group.SportId),DiagnosticCode.RECEIPT_CHAIN_MISMATCH),"Broken Elo chain was not classified.");
    }
    private async Task Counters()
    {
        var f=await Create("counters");await Start(f);await Result(f);await Close(f);
        await using(var c=Context())await c.UserSportRanks.Where(r=>r.SportId==f.Group.SportId && r.UserId==f.Selected[0]).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RankedMatches,r=>r.RankedMatches+1));
        Check(Has(await Inspect(f.Group.SportId),DiagnosticCode.COUNTER_BASELINE_MISMATCH),"Counter baseline mismatch was not classified.");
    }
    private async Task SportRoster()
    {
        var f=await Create("wrong");var id=await LegacyMatch(f,f.Group.OtherSeasonId,false);
        var report=await Inspect(f.Group.SportId);
        Check(report.Sports.Single().Matches.Single(m=>m.Id==id).Findings.Any(f=>f.Code==DiagnosticCode.WRONG_SPORT_OR_ROSTER),"Wrong Sport was not classified.");
        var roster=await Create("roster");await Start(roster);await Result(roster);await Close(roster);
        await using(var c=Context())await c.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM tournament_team_members WHERE tournament_team_id={roster.Registrations[0]} AND user_id={roster.Selected[0]}");
        Check(Has(await Inspect(roster.Group.SportId),DiagnosticCode.WRONG_SPORT_OR_ROSTER),"Tampered frozen roster was not classified.");
    }
    private async Task Empty()
    {
        var a=await Create("emptyA");await Close(a);var ar=await Inspect(a.Group.SportId);var sa=Season(ar,a.Group.SeasonId);
        Check(sa.Activity==SeasonActivity.A_ENROLLED_NO_STARTED_MATCH && !sa.CandidateGateEligible && Has(ar,DiagnosticCode.EMPTY_SEASON),"Empty A unsafe.");
        var b=await journal.Parents.CreateAsync("emptyB",[],cs,Path.Combine(folder,"parents.json"),initialStatus:RankSeasonStatus.UPCOMING,zeroCounters:true);
        await using(var c=Context())await new SeasonEnrollmentService(c,TimeProvider.System).ActivateAsync(b.SeasonId);
        await using(var c=Context())await new RankSeasonRepository(c).TransitionAsync(b.SeasonId,RankSeasonStatus.CLOSING,DateTime.UtcNow);
        var sb=Season(await Inspect(b.SportId),b.SeasonId);
        Check(sb.Activity==SeasonActivity.B_NO_ENROLLMENT_NO_STARTED_MATCH && !sb.CandidateGateEligible,"Empty B unsafe.");
        var walk=await Create("emptyC");await Result(walk,new(Kind:"WALKOVER",ForfeitingTeamId:walk.Registrations[7],Reason:"fixture withdrawal"));await Close(walk);
        var cr=await Inspect(walk.Group.SportId);var sc=Season(cr,walk.Group.SeasonId);
        Check(sc.Activity==SeasonActivity.C_WALKOVERS_ONLY_OBSERVED && sc.BoundMatchCount==0 && sc.ObservedUnboundWalkovers==1 && !sc.CandidateGateEligible,"Walkover was assigned fake Season provenance.");
        Check(cr.EmptySeasonPolicyApproved && !cr.ProductionFinalizeEnabled,"Approved VOID policy must remain separate from production finalize.");
        await DiagnosticArtifacts.SaveAsync(Path.Combine(folder,"empty-examples"),cr);
    }
    private async Task Forfeit()
    {
        var f=await Create("forfeit");await Start(f);await Result(f,new(Kind:"FORFEIT",ForfeitingTeamId:f.Registrations[7],Reason:"fixture withdrawal"));await Close(f);
        var report=await Inspect(f.Group.SportId);var s=Season(report,f.Group.SeasonId);
        Check(s.Activity==SeasonActivity.E_FORFEIT_ONLY_WITH_STARTED_MATCH && s.EvidenceConsistent && s.CandidateGateEligible &&
            !Has(report,DiagnosticCode.EMPTY_SEASON),"Valid FORFEIT-only evidence was confused with empty Season.");
    }
    private async Task Pending()
    {
        var f=await Create("pending");await Start(f);await Close(f);var report=await Inspect(f.Group.SportId);var s=Season(report,f.Group.SeasonId);
        Check(s.Activity==SeasonActivity.D_PENDING_OR_UNBOUND_ACTIVITY && Has(report,DiagnosticCode.PENDING_MATCH) && !Has(report,DiagnosticCode.EMPTY_SEASON) &&
            !Has(report,DiagnosticCode.MISSING_RESULT_SEQUENCE) && !s.CandidateGateEligible,"Pending activity was classified as empty/legacy missing sequence.");
    }
    private async Task Concurrency()
    {
        var suite=new Phase5Suite(cs,folder,journal);
        foreach(var prefix in new[]{"L ","M ","N "})
        {await suite.Cases().Single(c=>c.Item1.StartsWith(prefix,StringComparison.Ordinal)).Item2();Check(true,"Phase 5 concurrency/rollback contract regressed.");}
        var f=await Create("readonlyrace");await Start(f);await Result(f);await Close(f);
        await using var owner=Context();await using var tx=await owner.Database.BeginTransactionAsync();
        await RankSeasonWriteLock.AcquireAsync(owner,f.Group.SportId);
        await owner.UserSportRanks.Where(r=>r.SportId==f.Group.SportId && r.UserId==f.Selected[0]).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RatingPoints,r=>r.RatingPoints+1));
        var report=await Inspect(f.Group.SportId).WaitAsync(TimeSpan.FromSeconds(15));
        Check(Season(report,f.Group.SeasonId).CandidateGateEligible,"Read-only snapshot blocked on or read an uncommitted writer.");
        await tx.RollbackAsync();
    }
    private async Task ReadOnly()
    {
        var f=await Create("readonly");await Start(f);await Result(f);await Close(f);
        var before=await Inspect(f.Group.SportId);var schema=await SchemaEvidence.FingerprintAsync(cs);var trace=new SelectTrace();
        await using(var c=Context(trace))
        {
            var report=await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync([f.Group.SportId]);
            Check(report.ReadConsistency=="MYSQL_REPEATABLE_READ_READ_ONLY" && report.EvidenceFingerprint==before.EvidenceFingerprint,"Inspection changed data or lacks a consistent snapshot.");
        }
        Check(trace.Commands.Count>0 && trace.Commands.All(q=>q.TrimStart().StartsWith("SELECT",StringComparison.OrdinalIgnoreCase)) &&
            trace.Commands.All(q=>!q.Contains("FOR UPDATE",StringComparison.OrdinalIgnoreCase) && !q.Contains("FOR SHARE",StringComparison.OrdinalIgnoreCase)),"Inspection issued a write/locking query.");
        await using(var c=Context())
        {
            await c.Database.OpenConnectionAsync();
            await using(var ro=await ReadOnlyInspectionTransaction.BeginAsync(c))
            {
                try{await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE Sports SET Status=Status WHERE Id={f.Group.SportId}");throw new Exception("MySQL read-only transaction permitted a write.");}
                catch(MySqlException e)when(e.Number==1792){Check(true,"Server read-only enforcement");}
            }
            await using var writable=await c.Database.BeginTransactionAsync();
            await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE Sports SET Status=Status WHERE Id={f.Group.SportId}");
            await writable.RollbackAsync();Check(true,"Read-only session characteristics were restored.");
        }
        Check(schema==await SchemaEvidence.FingerprintAsync(cs) && before.EvidenceFingerprint==(await Inspect(f.Group.SportId)).EvidenceFingerprint,"Read-only inventory changed schema/data.");
    }
    private async Task DryRun()
    {
        var f=await Create("dryrun");await Close(f);var before=await Inspect(f.Group.SportId);
        var first=ReconciliationDryRun.Create(before);var second=ReconciliationDryRun.Create(await Inspect(f.Group.SportId));
        Check(!first.DatabaseMutationAuthorized && first.Mode=="READ_ONLY_DRY_RUN" && first.ApprovalStatus=="PROPOSED_NOT_APPROVED" &&
            first.Proposals.Any(p=>p.Code==DiagnosticCode.EMPTY_SEASON),"Dry-run chose or applied a policy.");
        Check(first.EvidenceFingerprint==second.EvidenceFingerprint && first.PlanFingerprint==second.PlanFingerprint,"Dry-run changed data or is not reproducible.");
        var output=Path.Combine(folder,"dry-run-example");await DiagnosticArtifacts.SaveAsync(output,before);
        var json=await File.ReadAllTextAsync(Path.Combine(output,"diagnostics.json"));
        Check(!json.Contains("PasswordHash",StringComparison.OrdinalIgnoreCase) && !json.Contains("Username",StringComparison.OrdinalIgnoreCase) &&
            !json.Contains("@example.test",StringComparison.OrdinalIgnoreCase),"Diagnostics leaked unnecessary PII/credentials.");
    }
    private async Task Readiness()
    {
        int id;
        await using(var c=Context())
        await using(var tx=await c.Database.BeginTransactionAsync())
        {
            var s=new Sport{Name=journal.Parents.Prefix+"_no_data",Status="ACTIVE"};c.Sports.Add(s);await c.SaveChangesAsync();
            journal.Parents.Sports.Add(s.Id,s.Name);journal.Save(folder);id=s.Id;await tx.CommitAsync();
        }
        var report=await Inspect(id);
        Check(report.DataReadiness=="NOT_ESTABLISHED_NO_DATA" && report.Sports.Single().InstallationProfile=="NO_DATA_OBSERVED" && !report.EntireDatabaseScope,
            "Local absence was presented as deployment readiness.");
        Check(report.EmptySeasonPolicyApproved && !report.BackupRestoreRehearsalVerified && !report.ProductionFinalizeEnabled,"Approved VOID policy must not imply clone certification or production finalize.");
        var markdown=RankSeasonDiagnosticMarkdown.Render(report,ReconciliationDryRun.Create(report));
        Check(markdown.Contains("Void/cancel without reset") && markdown.Contains("published 50% reset") && markdown.Contains("NOT EXECUTED"),"Administrative alternatives/rehearsal limitations missing.");
        Check(!await new UnavailableSeasonMatchCompletionGate().IsCompleteAsync(new(1,id,DateTime.UtcNow,DateTime.UtcNow,1)),"Runtime production gate was enabled.");
    }
}
internal sealed class SelectTrace:DbCommandInterceptor
{
    public List<string> Commands {get;}=[];
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c,CommandEventData e,InterceptionResult<DbDataReader> r,CancellationToken t=default){Commands.Add(c.CommandText);return ValueTask.FromResult(r);}
    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand c,CommandEventData e,InterceptionResult<object> r,CancellationToken t=default){Commands.Add(c.CommandText);return ValueTask.FromResult(r);}
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand c,CommandEventData e,InterceptionResult<int> r,CancellationToken t=default){Commands.Add(c.CommandText);return ValueTask.FromResult(r);}
}
