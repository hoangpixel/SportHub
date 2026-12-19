using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class RepairOpenPlayBookingColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            ValidateExistingColumns(migrationBuilder);
            AddColumnIfMissing(migrationBuilder, "booking_type",
                "varchar(30) NOT NULL DEFAULT 'PRIVATE'", "varchar(30)", "NO", "PRIVATE");
            AddColumnIfMissing(migrationBuilder, "min_players", "int NULL", "int", "YES", null);
            AddColumnIfMissing(migrationBuilder, "max_players", "int NULL", "int", "YES", null);
            AddColumnIfMissing(migrationBuilder, "join_deadline", "datetime(6) NULL", "datetime(6)", "YES", null);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Booking/Open Play history may depend on these fields; downgrade is not supported.");
        }

        private static void AddColumnIfMissing(MigrationBuilder migrationBuilder, string column,
            string definition, string columnType, string isNullable, string defaultValue)
        {
            var alter = $"ALTER TABLE `Bookings` ADD COLUMN `{column}` {definition}".Replace("'", "''", StringComparison.Ordinal);
            var defaultCondition = defaultValue is null
                ? "column_default IS NULL"
                : $"column_default = '{defaultValue.Replace("'", "''", StringComparison.Ordinal)}'";
            var mismatch = $"SELECT * FROM `__sporthub_schema_mismatch_{column}__`";
            migrationBuilder.Sql($"""
                SET @sporthub_booking_repair_sql = IF(
                  (SELECT COUNT(*) FROM information_schema.columns
                   WHERE table_schema = DATABASE() AND LOWER(table_name) = 'bookings'
                     AND LOWER(column_name) = LOWER('{column}')) = 0,
                  '{alter}',
                  IF((SELECT COUNT(*) FROM information_schema.columns
                      WHERE table_schema = DATABASE() AND LOWER(table_name) = 'bookings'
                        AND LOWER(column_name) = LOWER('{column}')
                        AND LOWER(column_type) = '{columnType}'
                        AND is_nullable = '{isNullable}'
                        AND {defaultCondition}) = 1,
                    'SELECT 1',
                    '{mismatch}'));
                """, suppressTransaction: true);
            migrationBuilder.Sql("PREPARE sporthub_booking_repair_stmt FROM @sporthub_booking_repair_sql", suppressTransaction: true);
            migrationBuilder.Sql("EXECUTE sporthub_booking_repair_stmt", suppressTransaction: true);
            migrationBuilder.Sql("DEALLOCATE PREPARE sporthub_booking_repair_stmt", suppressTransaction: true);
        }

        private static void ValidateExistingColumns(MigrationBuilder migrationBuilder)
        {
            var incompatible = string.Join(" OR ", new[]
            {
                ColumnMismatch("booking_type", "varchar(30)", "NO", "PRIVATE"),
                ColumnMismatch("min_players", "int", "YES", null),
                ColumnMismatch("max_players", "int", "YES", null),
                ColumnMismatch("join_deadline", "datetime(6)", "YES", null)
            });

            migrationBuilder.Sql($"""
                SET @sporthub_booking_repair_sql = IF(
                  {incompatible},
                  'SELECT * FROM `__sporthub_schema_incompatible_booking_columns__`',
                  'SELECT 1');
                """, suppressTransaction: true);
            migrationBuilder.Sql("PREPARE sporthub_booking_repair_stmt FROM @sporthub_booking_repair_sql", suppressTransaction: true);
            migrationBuilder.Sql("EXECUTE sporthub_booking_repair_stmt", suppressTransaction: true);
            migrationBuilder.Sql("DEALLOCATE PREPARE sporthub_booking_repair_stmt", suppressTransaction: true);
        }

        private static string ColumnMismatch(string column, string columnType, string isNullable, string defaultValue)
        {
            var defaultCondition = defaultValue is null
                ? "column_default IS NULL"
                : $"column_default = '{defaultValue.Replace("'", "''", StringComparison.Ordinal)}'";
            return $"""
                EXISTS (SELECT 1 FROM information_schema.columns
                        WHERE table_schema = DATABASE() AND LOWER(table_name) = 'bookings'
                          AND LOWER(column_name) = LOWER('{column}')
                          AND NOT (LOWER(column_type) = '{columnType}'
                                   AND is_nullable = '{isNullable}'
                                   AND {defaultCondition}))
                """;
        }
    }
}
