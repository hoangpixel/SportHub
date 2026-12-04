using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddOpenPlayGuestParticipants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            AddColumnIfMissing(migrationBuilder, "Bookings", "open_play_level", "varchar(30) NULL", "varchar(30)");
            AddColumnIfMissing(migrationBuilder, "Bookings", "open_play_title", "varchar(100) NULL", "varchar(100)");

            migrationBuilder.Sql("""
                CREATE TABLE IF NOT EXISTS `booking_participants` (
                  `id` int NOT NULL AUTO_INCREMENT,
                  `booking_id` int NOT NULL,
                  `user_id` int DEFAULT NULL,
                  `guest_name` varchar(150) DEFAULT NULL,
                  `guest_phone` varchar(20) DEFAULT NULL,
                  `added_by_user_id` int DEFAULT NULL,
                  `status` varchar(30) NOT NULL DEFAULT 'JOINED',
                  `joined_at` datetime(6) NOT NULL,
                  `left_at` datetime(6) DEFAULT NULL,
                  PRIMARY KEY (`id`),
                  UNIQUE KEY `uq_booking_participants_1` (`booking_id`, `user_id`),
                  KEY `ix_booking_participants_2` (`booking_id`),
                  KEY `ix_booking_participants_3` (`user_id`),
                  KEY `ix_booking_participants_4` (`status`),
                  KEY `ix_booking_participants_added_by_user_id` (`added_by_user_id`),
                  CONSTRAINT `fk_booking_participants_booking_id` FOREIGN KEY (`booking_id`) REFERENCES `Bookings` (`Id`) ON DELETE RESTRICT,
                  CONSTRAINT `fk_booking_participants_user_id` FOREIGN KEY (`user_id`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT,
                  CONSTRAINT `fk_booking_participants_added_by_user_id` FOREIGN KEY (`added_by_user_id`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT,
                  CONSTRAINT `ck_booking_participants_identity` CHECK (
                    (`user_id` IS NOT NULL AND `guest_name` IS NULL AND `guest_phone` IS NULL)
                    OR (`user_id` IS NULL AND `guest_name` IS NOT NULL AND `guest_phone` IS NOT NULL AND `added_by_user_id` IS NOT NULL)
                  )
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
                """, suppressTransaction: true);

            migrationBuilder.Sql("ALTER TABLE `booking_participants` MODIFY COLUMN `user_id` int NULL", suppressTransaction: true);
            migrationBuilder.Sql("ALTER TABLE `booking_participants` MODIFY COLUMN `joined_at` datetime(6) NOT NULL, MODIFY COLUMN `left_at` datetime(6) NULL", suppressTransaction: true);
            AddColumnIfMissing(migrationBuilder, "booking_participants", "guest_name", "varchar(150) NULL", "varchar(150)");
            AddColumnIfMissing(migrationBuilder, "booking_participants", "guest_phone", "varchar(20) NULL", "varchar(20)");
            AddColumnIfMissing(migrationBuilder, "booking_participants", "added_by_user_id", "int NULL", "int");
            AddIndexIfMissing(migrationBuilder, "uq_booking_participants_1", "`booking_id`, `user_id`", unique: true);
            AddIndexIfMissing(migrationBuilder, "ix_booking_participants_2", "`booking_id`");
            AddIndexIfMissing(migrationBuilder, "ix_booking_participants_3", "`user_id`");
            AddIndexIfMissing(migrationBuilder, "ix_booking_participants_4", "`status`");
            AddIndexIfMissing(migrationBuilder, "ix_booking_participants_added_by_user_id", "`added_by_user_id`");
            AddForeignKeyIfMissing(migrationBuilder, "booking_id", "Bookings", "Id");
            AddForeignKeyIfMissing(migrationBuilder, "user_id", "Users", "Id");
            AddForeignKeyIfMissing(migrationBuilder, "added_by_user_id", "Users", "Id");
            AddIdentityCheckIfMissing(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Open Play participant history may contain Guest data and cannot be safely downgraded.");
        }

        private static void AddColumnIfMissing(MigrationBuilder migrationBuilder, string table, string column,
            string definition, string columnType)
        {
            migrationBuilder.Sql($"""
                SET @sporthub_openplay_sql = IF(
                  (SELECT COUNT(*) FROM information_schema.columns
                   WHERE table_schema = DATABASE() AND LOWER(table_name) = LOWER('{table}') AND column_name = '{column}') = 0,
                  'ALTER TABLE `{table}` ADD COLUMN `{column}` {definition}',
                  IF((SELECT COUNT(*) FROM information_schema.columns
                      WHERE table_schema = DATABASE() AND LOWER(table_name) = LOWER('{table}')
                        AND column_name = '{column}' AND LOWER(column_type) = '{columnType}' AND is_nullable = 'YES') = 1,
                    'SELECT 1',
                    'SELECT * FROM `__openplay_bad_column__`'));
                """, suppressTransaction: true);
            PrepareAndRun(migrationBuilder);
        }

        private static void AddIndexIfMissing(MigrationBuilder migrationBuilder, string index, string columns, bool unique = false)
        {
            var columnList = columns.Replace("`", string.Empty).Replace(" ", string.Empty);
            var uniqueness = unique ? " AND MIN(non_unique) = 0" : " AND MIN(non_unique) = 1";
            var columnCount = columnList.Split(',').Length;
            migrationBuilder.Sql($"""
                SET @sporthub_openplay_sql = IF(
                  (SELECT COUNT(*) FROM (
                    SELECT index_name FROM information_schema.statistics
                    WHERE table_schema = DATABASE() AND table_name = 'booking_participants'
                    GROUP BY index_name
                    HAVING GROUP_CONCAT(column_name ORDER BY seq_in_index SEPARATOR ',') = '{columnList}'{uniqueness}
                      AND COUNT(*) = {columnCount}
                      AND SUM(sub_part IS NOT NULL) = 0
                      AND MIN(index_type) = 'BTREE'
                  ) AS existing_indexes) = 0,
                  'CREATE {(unique ? "UNIQUE " : string.Empty)}INDEX `{index}` ON `booking_participants` ({columns})',
                  'SELECT 1');
                """, suppressTransaction: true);
            PrepareAndRun(migrationBuilder);
        }

        private static void AddForeignKeyIfMissing(MigrationBuilder migrationBuilder, string column, string table, string referencedColumn)
        {
            migrationBuilder.Sql($"""
                SET @sporthub_openplay_sql = IF(
                  (SELECT COUNT(DISTINCT constraint_name) FROM information_schema.key_column_usage
                   WHERE constraint_schema = DATABASE() AND table_name = 'booking_participants'
                     AND column_name = '{column}' AND referenced_table_name IS NOT NULL) = 0,
                  'ALTER TABLE `booking_participants` ADD CONSTRAINT `fk_booking_participants_{column}` FOREIGN KEY (`{column}`) REFERENCES `{table}` (`{referencedColumn}`) ON DELETE RESTRICT',
                  IF(
                    (SELECT COUNT(DISTINCT k.constraint_name)
                     FROM information_schema.key_column_usage k
                     JOIN information_schema.referential_constraints r
                       ON r.constraint_schema = k.constraint_schema
                      AND r.constraint_name = k.constraint_name
                      AND r.table_name = k.table_name
                     WHERE k.constraint_schema = DATABASE() AND k.table_name = 'booking_participants'
                       AND k.column_name = '{column}' AND LOWER(k.referenced_table_name) = LOWER('{table}')
                       AND LOWER(k.referenced_column_name) = LOWER('{referencedColumn}')
                       AND r.delete_rule = 'RESTRICT') = 1
                    AND
                    (SELECT COUNT(DISTINCT constraint_name) FROM information_schema.key_column_usage
                     WHERE constraint_schema = DATABASE() AND table_name = 'booking_participants'
                       AND column_name = '{column}' AND referenced_table_name IS NOT NULL) = 1,
                    'SELECT 1',
                    'SELECT * FROM `__openplay_bad_fk__`'));
                """, suppressTransaction: true);
            PrepareAndRun(migrationBuilder);
        }

        private static void AddIdentityCheckIfMissing(MigrationBuilder migrationBuilder)
        {
            const string check = "(((`user_id` is not null) and (`guest_name` is null) and (`guest_phone` is null)) or " +
                "((`user_id` is null) and (`guest_name` is not null) and (`guest_phone` is not null) and (`added_by_user_id` is not null)))";
            var normalizedCheck = check.Replace("`", string.Empty).Replace(" ", string.Empty).ToLowerInvariant();
            migrationBuilder.Sql($"""
                SET @sporthub_openplay_sql = IF(
                  (SELECT COUNT(*) FROM information_schema.table_constraints
                   WHERE constraint_schema = DATABASE() AND table_name = 'booking_participants'
                     AND constraint_name = 'ck_booking_participants_identity') = 0,
                  'ALTER TABLE `booking_participants` ADD CONSTRAINT `ck_booking_participants_identity` CHECK ((`user_id` IS NOT NULL AND `guest_name` IS NULL AND `guest_phone` IS NULL) OR (`user_id` IS NULL AND `guest_name` IS NOT NULL AND `guest_phone` IS NOT NULL AND `added_by_user_id` IS NOT NULL))',
                  IF((SELECT COUNT(*) FROM information_schema.table_constraints t
                      JOIN information_schema.check_constraints c
                        ON c.constraint_schema = t.constraint_schema AND c.constraint_name = t.constraint_name
                      WHERE t.constraint_schema = DATABASE() AND t.table_name = 'booking_participants'
                        AND t.constraint_name = 'ck_booking_participants_identity' AND t.constraint_type = 'CHECK'
                        AND LOWER(REPLACE(REPLACE(c.check_clause, '`', ''), ' ', '')) = '{normalizedCheck}') = 1,
                    'SELECT 1',
                    'SELECT * FROM `__openplay_bad_check__`'));
                """, suppressTransaction: true);
            PrepareAndRun(migrationBuilder);
        }

        private static void PrepareAndRun(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("PREPARE sporthub_openplay_stmt FROM @sporthub_openplay_sql", suppressTransaction: true);
            migrationBuilder.Sql("EXECUTE sporthub_openplay_stmt", suppressTransaction: true);
            migrationBuilder.Sql("DEALLOCATE PREPARE sporthub_openplay_stmt", suppressTransaction: true);
        }
    }
}
