using System.Data;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories;

// This runner never creates/drops databases or changes existing business rows.
try
{
    await using var configured = new AppDbContextFactory().CreateDbContext([]);
    var builder = new MySqlConnectionStringBuilder(configured.Database.GetConnectionString());
    if (!string.Equals(builder.Database, "sporthub", StringComparison.Ordinal))
        throw new InvalidOperationException("Refusing any database whose exact name is not sporthub.");
    Console.WriteLine($"Target: Host={builder.Server}; Port={builder.Port}; Database={builder.Database}");
    await using var connection = new MySqlConnection(builder.ConnectionString);
    await connection.OpenAsync();
    var version = Convert.ToString(await Scalar("SELECT VERSION()"))!;
    if (Convert.ToString(await Scalar("SELECT DATABASE()")) != "sporthub") throw new InvalidOperationException("Wrong database.");
    if (!Version.TryParse(version.Split('-')[0], out var mysqlVersion) || mysqlVersion < new Version(8, 0, 16))
        throw new InvalidOperationException("MySQL 8.0.16+ with enforced CHECK constraints is required.");
    Console.WriteLine($"MySQL={version}; lower_case_table_names={await Scalar("SELECT @@lower_case_table_names")}");
    var tableNames = await Strings("SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_TYPE='BASE TABLE' ORDER BY TABLE_NAME");
    foreach (var table in tableNames)
        Console.WriteLine($"Table {table}: {await Scalar($"SELECT COUNT(*) FROM `{table.Replace("`", "``")}`")} rows");
    var applied = tableNames.Contains("__EFMigrationsHistory", StringComparer.OrdinalIgnoreCase)
        ? await Strings("SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId") : [];
    Console.WriteLine("Migration history: " + (applied.Count == 0 ? "(empty)" : string.Join(", ", applied)));
    var expected = configured.Database.GetMigrations().ToList();
    var historyMatches = applied.SequenceEqual(expected.Take(applied.Count)) && applied.Count <= expected.Count;
    if (args.Contains("--prepare") && tableNames.Count > 0)
    {
        // Never migrate an unreviewed populated/partial lineage automatically.
        await Backup(builder);
        if (!historyMatches || applied.Count != expected.Count)
            throw new InvalidOperationException("Nonempty schema has pending/unknown migrations. Backup saved; review its schema before applying DDL.");
    }
    if (!historyMatches) throw new InvalidOperationException("Migration history is incompatible with the compiled chain.");
    if (args.Contains("--verify"))
    {
        if (!applied.SequenceEqual(expected)) throw new InvalidOperationException("Apply all migrations before verification.");
        if (configured.Database.HasPendingModelChanges()) throw new InvalidOperationException("Pending model changes.");
        await Verify(builder.ConnectionString);
        var indexes = await Strings("SELECT CONCAT(TABLE_NAME,':',INDEX_NAME,':',NON_UNIQUE,':',GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX)) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND LOWER(TABLE_NAME) IN ('rankseasons','userseasonrankresults') GROUP BY TABLE_NAME,INDEX_NAME,NON_UNIQUE ORDER BY TABLE_NAME,INDEX_NAME");
        foreach (var index in indexes) Console.WriteLine("Index " + index);
        var foreignKeys = await Strings("SELECT CONCAT(TABLE_NAME,':',CONSTRAINT_NAME,':',DELETE_RULE) FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND LOWER(TABLE_NAME) IN ('rankseasons','userseasonrankresults') ORDER BY TABLE_NAME,CONSTRAINT_NAME");
        Require(foreignKeys.Count == 3 && foreignKeys.All(f => f.EndsWith(":RESTRICT")), "Three RESTRICT foreign keys");
        foreach (var foreignKey in foreignKeys) Console.WriteLine("FK " + foreignKey);
        Require(Convert.ToInt32(await Scalar("SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND LOWER(TABLE_NAME) IN ('rankseasons','userseasonrankresults') AND CONSTRAINT_TYPE='CHECK'")) == 9, "Nine CHECK constraints");
        Require(Convert.ToInt32(await Scalar("SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME='TR_UserSeasonRankResults_Immutable'")) == 1, "Snapshot immutability trigger");
        Console.WriteLine("MYSQL_TESTED: YES; DATABASE_INITIALIZED: YES");
    }
    return 0;

    async Task<object?> Scalar(string sql)
    {
        await using var command = new MySqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }
    async Task<List<string>> Strings(string sql)
    {
        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var result = new List<string>();
        while (await reader.ReadAsync()) result.Add(reader.GetString(0));
        return result;
    }
}
catch (Exception exception)
{
    // Avoid printing a connection string or connector diagnostics containing credentials.
    Console.Error.WriteLine($"FAIL: {exception.GetType().Name}: " +
        (exception is MySqlException mysql ? $"MySQL error {mysql.Number}" : exception.Message));
    return 1;
}

static void Require(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}

static async Task Backup(MySqlConnectionStringBuilder builder)
{
    var directory = Path.Combine(Directory.GetCurrentDirectory(), ".local-database", "rank-seasons-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"));
    Directory.CreateDirectory(directory);
    var path = Path.Combine(directory, "sporthub.sql");
    var start = new ProcessStartInfo("mysqldump") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
    foreach (var argument in new[] { "--protocol=TCP", "--host=" + builder.Server, "--port=" + builder.Port,
        "--user=" + builder.UserID, "--single-transaction", "--routines", "--triggers", "--events", "--no-tablespaces", "--set-gtid-purged=OFF", "--result-file=" + path, "sporthub" }) start.ArgumentList.Add(argument);
    start.Environment["MYSQL_PWD"] = builder.Password;
    using var process = Process.Start(start)!;
    var errors = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    await errors; // Do not echo connector/credential diagnostics.
    if (process.ExitCode != 0 || !File.Exists(path) || new FileInfo(path).Length == 0)
        throw new InvalidOperationException("Backup failed; schema changes are prohibited.");
    Console.WriteLine("Backup saved: " + path);
}

static async Task Verify(string connectionString)
{
    AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connectionString).Options);
    var now = DateTime.UtcNow;
    var prefix = "rs_p1_" + Guid.NewGuid().ToString("N");
    var sports = new[] { new Sport { Name = prefix + "_Badminton" }, new Sport { Name = prefix + "_Football" } };
    var user = new User { Username = prefix, Email = prefix + "@example.test", PasswordHash = "FIXTURE_NOT_A_LOGIN" };
    var userId = 0;
    var sportIds = new List<int>();
    try
    {
        await using (var context = Context())
        {
            context.Users.Add(user);
            context.Sports.AddRange(sports);
            await context.SaveChangesAsync();
            userId = user.Id;
            sportIds.AddRange(sports.Select(s => s.Id));
            Console.WriteLine($"Fixture {prefix}: User={userId}; Sports={string.Join(',', sportIds)}");
        }
        RankSeason Season(int sport, int number = 1, int day = 0) =>
            new(sport, number, prefix + "_S" + number, now.AddDays(day), now.AddDays(day + 30), now);
        var seasons = new List<RankSeason>();
        foreach (var sport in sports)
        {
            await using var context = Context();
            var repository = new RankSeasonRepository(context);
            var season = await repository.CreateAsync(Season(sport.Id));
            seasons.Add(season);
            await repository.TransitionAsync(season.Id, RankSeasonStatus.ACTIVE, now);
            Console.WriteLine($"Fixture Season={season.Id}; Sport={sport.Id}");
        }
        await using (var context = Context())
        {
            Require(await context.RankSeasons.CountAsync(s => sportIds.Contains(s.SportId) && s.Status == RankSeasonStatus.ACTIVE) == 2,
                "A: Badminton and Football have independent ACTIVE Season 1");
            var loaded = await context.RankSeasons.AsNoTracking().SingleAsync(s => s.Id == seasons[0].Id);
            Require(loaded.StartAt.Kind == DateTimeKind.Utc && loaded.CreatedAt.Kind == DateTimeKind.Utc, "UTC timestamps round trip");
        }
        await RejectedInsert(c => c.RankSeasons.Add(Season(sports[0].Id, 1, 60)), 1062, "B: unique sport/season number");
        await using (var context = Context())
        {
            try { await new RankSeasonRepository(context).CreateAsync(Season(sports[0].Id, 2, 1)); throw new Exception("Overlap accepted"); }
            catch (InvalidOperationException exception) when (exception.Message.Contains("overlap")) { Console.WriteLine("PASS C: domain overlap rejected"); }
        }
        var second = Season(sports[0].Id, 2, 30);
        await using (var context = Context()) await new RankSeasonRepository(context).CreateAsync(second);
        await using (var context = Context()) await new RankSeasonRepository(context).TransitionAsync(seasons[0].Id, RankSeasonStatus.CLOSING, now);
        await ExpectSqlError(1062, "C: database rejects ACTIVE while another season is CLOSING",
            $"UPDATE RankSeasons SET Status='ACTIVE' WHERE Id={second.Id}");
        await using (var context = Context())
        {
            var snapshot = new UserSeasonRankResult(seasons[0].Id, userId, 351, RankTier.GOLD, 1, 3, 1, 1, 1, now);
            context.UserSeasonRankResults.Add(snapshot);
            await context.SaveChangesAsync();
            Console.WriteLine($"Fixture Snapshot={snapshot.Id}; Season={snapshot.SeasonId}; User={snapshot.UserId}");
        }
        await RejectedInsert(c => c.UserSeasonRankResults.Add(new(seasons[0].Id, userId, 400, RankTier.PLATINUM, 2, 0, 0, 0, 0, now)), 1062, "D: unique season/user snapshot");
        await ExpectSqlError(1644, "D: direct snapshot UPDATE rejected by trigger",
            $"UPDATE UserSeasonRankResults SET FinalRating=400,NextSeasonInitialRating=200 WHERE SeasonId={seasons[0].Id} AND UserId={userId}");
        // A negative integer cannot be an auto-generated positive parent ID.
        await ExpectSqlError(1452, "E: season FK rejects missing sport",
            $"INSERT INTO RankSeasons (SportId,SeasonNumber,Name,StartAt,EndAt,CreatedAt) SELECT -1,1,'{prefix}_invalid',StartAt,EndAt,CreatedAt FROM RankSeasons WHERE Id={second.Id}");
        await ExpectSqlError(1452, "E: snapshot FK rejects missing user",
            $"INSERT INTO UserSeasonRankResults (SeasonId,UserId,FinalRating,FinalTier,FinalPosition,RankedMatches,Wins,Losses,Draws,NextSeasonInitialRating,ArchivedAt) SELECT SeasonId,-1,FinalRating,FinalTier,2,RankedMatches,Wins,Losses,Draws,NextSeasonInitialRating,ArchivedAt FROM UserSeasonRankResults WHERE UserId={userId}");
        await ExpectSqlError(1452, "E: snapshot FK rejects missing season",
            $"INSERT INTO UserSeasonRankResults (SeasonId,UserId,FinalRating,FinalTier,FinalPosition,RankedMatches,Wins,Losses,Draws,NextSeasonInitialRating,ArchivedAt) SELECT -1,UserId,FinalRating,FinalTier,1,RankedMatches,Wins,Losses,Draws,NextSeasonInitialRating,ArchivedAt FROM UserSeasonRankResults WHERE UserId={userId}");
        await ExpectSqlError(1451, "E: historical user deletion restricted", $"DELETE FROM Users WHERE Id={userId}");
        await ExpectSqlError(1451, "E: historical season deletion restricted", $"DELETE FROM RankSeasons WHERE Id={seasons[0].Id}");
        await ExpectSqlError(1451, "E: sport deletion restricted", $"DELETE FROM Sports WHERE Id={sports[0].Id}");
        foreach (var assignment in new[] { "SeasonNumber=0", "EndAt=StartAt", "ResetRatio=0.75", "Status='INVALID'", "Status='CLOSED'" })
            await ExpectSqlError(3819, "CHECK " + assignment, $"UPDATE RankSeasons SET {assignment} WHERE Id={second.Id}");
        foreach (var (matches, wins, losses, draws, position) in new[]
                 { (-1, 0, 0, 0, 1), (0, -1, 0, 0, 1), (0, 0, -1, 0, 1), (0, 0, 0, -1, 1), (0, 0, 0, 0, 0) })
            await ExpectSqlError(3819, $"Snapshot CHECK counters/position ({matches},{wins},{losses},{draws},{position})",
                $"INSERT INTO UserSeasonRankResults (SeasonId,UserId,FinalRating,FinalTier,FinalPosition,RankedMatches,Wins,Losses,Draws,NextSeasonInitialRating,ArchivedAt) SELECT {second.Id},UserId,FinalRating,FinalTier,{position},{matches},{wins},{losses},{draws},NextSeasonInitialRating,ArchivedAt FROM UserSeasonRankResults WHERE UserId={userId}");
        foreach (var (rating, expected) in new[] { (350, 175), (351, 175), (400, 200), (1000, 500) })
            Require(SeasonRatingCalculator.Calculate(rating) == expected, $"F: reset {rating} -> {expected}");
        Require(RankTierCalculator.Calculate(175) == RankTier.BRONZE && RankTierCalculator.Calculate(500) == RankTier.EMERALD,
            "F: tier recalculated using existing thresholds");

        // Two requests race on an empty interval set for Football. The parent row lock serializes them.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Race(int number)
        {
            await using var context = Context();
            await gate.Task;
            try { await new RankSeasonRepository(context).CreateAsync(Season(sports[1].Id, number, 60)); return true; }
            catch (InvalidOperationException exception) when (exception.Message.Contains("overlap")) { return false; }
        }
        var firstRace = Race(2);
        var secondRace = Race(3);
        gate.SetResult();
        Require((await Task.WhenAll(firstRace, secondRace)).Count(success => success) == 1, "Concurrency: one overlapping create succeeds");
        await using (var first = Context())
        await using (var stale = Context())
        {
            var currentSeason = await first.RankSeasons.SingleAsync(s => s.Id == seasons[1].Id);
            var staleSeason = await stale.RankSeasons.SingleAsync(s => s.Id == seasons[1].Id);
            currentSeason.TransitionTo(RankSeasonStatus.CLOSING, now);
            await first.SaveChangesAsync();
            staleSeason.TransitionTo(RankSeasonStatus.CLOSING, now);
            try { await stale.SaveChangesAsync(); throw new Exception("Stale update accepted"); }
            catch (DbUpdateConcurrencyException) { Console.WriteLine("PASS Version rejects stale season update"); }
        }
        async Task<bool> ArchiveDuplicate(int position)
        {
            await using var context = Context();
            context.UserSeasonRankResults.Add(new(second.Id, userId, 351, RankTier.GOLD, position, 0, 0, 0, 0, now));
            try { await context.SaveChangesAsync(); return true; }
            catch (DbUpdateException exception) when (exception.InnerException is MySqlException { Number: 1062 }) { return false; }
        }
        Require((await Task.WhenAll(ArchiveDuplicate(1), ArchiveDuplicate(2))).Count(success => success) == 1,
            "Concurrency: one snapshot insert succeeds for same season/user");
        // Direct concurrent writers still cannot occupy the same sport twice.
        RankSeason candidate1;
        RankSeason candidate2;
        await using (var context = Context())
        {
            var repository = new RankSeasonRepository(context);
            candidate1 = await repository.CreateAsync(Season(sports[0].Id, 10, 120));
            candidate2 = await repository.CreateAsync(Season(sports[0].Id, 11, 150));
        }
        // Close only this isolated fixture to test slot release; it has no live rank to reset.
        await using (var context = Context())
        await using (var transaction = await context.Database.BeginTransactionAsync())
        {
            var old = await context.RankSeasons.SingleAsync(s => s.Id == seasons[0].Id);
            old.TransitionTo(RankSeasonStatus.CLOSED, now);
            await context.SaveChangesAsync();
            await transaction.CommitAsync(); // This fixture has no live rank to reset.
        }
        async Task<bool> ActivateDirect(int id)
        {
            await using var context = Context();
            try { await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET Status='ACTIVE' WHERE Id={id}"); return true; }
            catch (MySqlException exception) when (exception.Number == 1062) { return false; }
        }
        Require((await Task.WhenAll(ActivateDirect(candidate1.Id), ActivateDirect(candidate2.Id))).Count(success => success) == 1,
            "Concurrency: database unique occupied slot rejects second ACTIVE");
        await using (var context = Context())
        {
            var result = await context.UserSeasonRankResults.SingleAsync(r => r.UserId == userId && r.SeasonId == seasons[0].Id);
            Require(result.FinalRating == 351 && result.NextSeasonInitialRating == 175 && result.FinalTier == RankTier.GOLD,
                "Snapshot unchanged after duplicate/update attempts");
            // Read-only checks of shared entities; no live ranking points are written.
            await context.Users.AsNoTracking().Take(1).ToListAsync();
            await context.Sports.AsNoTracking().Take(1).ToListAsync();
            await context.UserSportRanks.AsNoTracking().Take(1).ToListAsync();
            Require(!context.Database.HasPendingModelChanges() && !(await context.Database.GetPendingMigrationsAsync()).Any(),
                "G: migration chain and model consistent");
        }
    }
    finally
    {
        await using var cleanup = Context();
        await using var transaction = await cleanup.Database.BeginTransactionAsync();
        // Every delete is restricted to this invocation's recorded parent IDs and prefix.
        if (sportIds.Count > 0)
        {
            var seasonIds = await cleanup.RankSeasons.Where(s => sportIds.Contains(s.SportId) && s.Name.StartsWith(prefix))
                .Select(s => s.Id).ToListAsync();
            var snapshotIds = await cleanup.UserSeasonRankResults.Where(r => seasonIds.Contains(r.SeasonId) && r.UserId == userId)
                .Select(r => r.Id).ToListAsync();
            Console.WriteLine($"Cleanup recorded IDs: User={userId}; Sports={string.Join(',', sportIds)}; Seasons={string.Join(',', seasonIds)}; Snapshots={string.Join(',', snapshotIds)}");
            await cleanup.UserSeasonRankResults.Where(r => seasonIds.Contains(r.SeasonId) && r.UserId == userId).ExecuteDeleteAsync();
            await cleanup.RankSeasons.Where(s => seasonIds.Contains(s.Id)).ExecuteDeleteAsync();
            await cleanup.Sports.Where(s => sportIds.Contains(s.Id) && s.Name.StartsWith(prefix)).ExecuteDeleteAsync();
        }
        if (userId > 0) await cleanup.Users.Where(u => u.Id == userId && u.Username == prefix).ExecuteDeleteAsync();
        await transaction.CommitAsync();
        Require(!await cleanup.Users.AnyAsync(u => u.Username == prefix)
            && !await cleanup.Sports.AnyAsync(s => s.Name.StartsWith(prefix))
            && !await cleanup.RankSeasons.AnyAsync(s => s.Name.StartsWith(prefix)), "Fixture cleanup complete: " + prefix);
    }

    async Task RejectedInsert(Action<AppDbContext> add, int error, string name)
    {
        await using var context = Context();
        await using var transaction = await context.Database.BeginTransactionAsync();
        add(context);
        try { await context.SaveChangesAsync(); throw new InvalidOperationException("Unexpected successful insert: " + name); }
        catch (DbUpdateException exception) when (exception.InnerException is MySqlException mysql && mysql.Number == error)
        { Console.WriteLine("PASS " + name); }
        finally { await transaction.RollbackAsync(); }
    }

    async Task ExpectSqlError(int error, string name, string sql)
    {
        await using var context = Context();
        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            // SQL contains only internally generated numeric IDs, a GUID prefix and fixed expressions.
            await context.Database.ExecuteSqlRawAsync(sql);
            throw new InvalidOperationException("Unexpected successful SQL: " + name);
        }
        catch (MySqlException exception) when (exception.Number == error) { Console.WriteLine("PASS " + name); }
        finally { await transaction.RollbackAsync(); }
    }
}
