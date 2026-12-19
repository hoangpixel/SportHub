using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Repositories;

namespace SportHub.API.Data.Seed;

public static class DevelopmentQaSeedCommand
{
    public const string Flag = "--seed-qa-workflows";
    internal const string AdminUsername = "qa_admin";

    public static string Validate(IConfiguration config, IHostEnvironment environment, string[] args)
    {
        if (!environment.IsDevelopment() || args.Count(arg => arg == Flag) != 1 ||
            args.Contains(DevelopmentDemoAccountsCommand.Flag) || args.Contains(DevelopmentDemo2026Command.Flag))
            throw new InvalidOperationException("Run the QA seed command by itself in Development.");

        var connection = config.GetConnectionString("DefaultConnection");
        var target = DevelopmentDemo2026Command.RequireConnection(connection);
        if (target.Server is not ("localhost" or "127.0.0.1" or "::1") ||
            !target.Database.StartsWith("sporthub_qa_", StringComparison.Ordinal) ||
            target.Database.Length is < 13 or > 48 ||
            !target.Database.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'))
            throw new InvalidOperationException("Select a dedicated local MySQL database named sporthub_qa_<name>.");

        var password = config["QaSeed:Password"];
        if (string.IsNullOrWhiteSpace(password) || password.Length is < 12 or > 128)
            throw new InvalidOperationException("Configure QaSeed:Password with 12–128 characters.");
        return connection!;
    }

    public static async Task<int> RunAsync(IConfiguration config, IHostEnvironment environment, string[] args,
        CancellationToken token = default)
    {
        var step = "configuration";
        try
        {
            var connection = Validate(config, environment, args);
            var target = new MySqlConnectionStringBuilder(connection);
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection).Options);
            step = "migrations";
            await db.Database.OpenConnectionAsync(token);
            await StartupMigrationVerifier.VerifyAsync(db.Database, token);

            step = "QA database lock";
            var sql = new MatchIntegrationRepository(db);
            await using (var command = sql.Command("SELECT GET_LOCK(CONCAT('sporthub_qa:', DATABASE()), 0) WHERE DATABASE()=@database",
                ("@database", target.Database)))
            {
                var acquired = await command.ExecuteScalarAsync(token);
                if (acquired is null or DBNull || Convert.ToInt32(acquired) != 1)
                    throw new InvalidOperationException("Could not verify and lock the QA database.");
            }

            await using var transaction = await db.Database.BeginTransactionAsync(token);
            step = "initial data check";
            if (await db.Users.AnyAsync(user => user.Username == AdminUsername && user.Email == "qa_admin@example.test", token))
            {
                Console.WriteLine("QA dataset already installed. Existing test progress was preserved.");
                return 0;
            }

            if (await db.Users.AnyAsync(token) || await db.Sports.AnyAsync(token) || await db.Venues.AnyAsync(token))
                throw new InvalidOperationException("Choose a new QA schema with migrations applied and no business data.");

            var seed = new DevelopmentQaWorkflowSeeder(db, TimeProvider.System, token);
            step = "accounts, venues, slots and teams";
            await seed.SeedCatalogueAsync(config["QaSeed:Password"]!);
            step = "contracts and staff scope";
            await seed.SeedContractsAsync();
            step = "bookings, payments, reviews and support";
            await seed.SeedCustomerWorkflowsAsync();
            step = "tournaments and rank seasons";
            await seed.SeedCompetitionAsync();
            step = "commit";
            await transaction.CommitAsync(token);
            Console.WriteLine($"QA dataset installed in {target.Database}. Sign in with qa_admin or a QA account from the workflow guide.");
            return 0;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            if (step is "configuration" or "initial data check" && error is InvalidOperationException)
                Console.Error.WriteLine(error.Message);
            else
            {
                var databaseError = (error as MySqlException ?? error.InnerException as MySqlException)?.Number;
                Console.Error.WriteLine($"QA seed stopped at {step} ({error.GetType().Name}, MySQL {databaseError?.ToString() ?? "n/a"}).");
            }
            return 1;
        }
    }
}
