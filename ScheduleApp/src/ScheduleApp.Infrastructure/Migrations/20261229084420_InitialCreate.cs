using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ScheduleApp.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261229084420_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:CollationDefinition:case_insensitive", "und-u-ks-level2,und-u-ks-level2,icu,False")
            .Annotation("Npgsql:CollationSchemasResolved", true);

        migrationBuilder.CreateTable(
            name: "attendance_logs",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                employee_id = table.Column<int>(type: "integer", nullable: false),
                timestamp = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                punch_type = table.Column<int>(type: "integer", nullable: false),
                source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                device_serial_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "case_insensitive"),
                imported_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_attendance_logs", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "attendance_policies",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                clock_in_buffer_before = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                clock_in_buffer_after = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                clock_out_buffer_before = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                clock_out_buffer_after = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                flexible_segment_clock_in_buffer = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                flexible_segment_clock_out_buffer = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                flexible_minimum_break_gap = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                duplicate_punch_minutes = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                flexible_overnight_max_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                clock_out_grace_period = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                late_in_early_out_grace_minutes = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                cap_early_clock_in = table.Column<bool>(type: "boolean", nullable: false),
                strict_overtime_from_shift_end = table.Column<bool>(type: "boolean", nullable: false),
                night_diff_start = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                night_diff_end = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                use_excel_formula = table.Column<bool>(type: "boolean", nullable: false),
                default_work_time_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_attendance_policies", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "day_punch_pairings",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                employee_id = table.Column<int>(type: "integer", nullable: false),
                date = table.Column<DateOnly>(type: "date", nullable: false),
                edited_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                edited_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_day_punch_pairings", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "departments",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                sort_order = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_departments", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "holidays",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                date = table.Column<DateOnly>(type: "date", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_holidays", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "manual_attendance_logs",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                employee_id = table.Column<int>(type: "integer", nullable: false),
                timestamp = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                punch_type = table.Column<int>(type: "integer", nullable: false),
                reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, collation: "case_insensitive"),
                entered_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_manual_attendance_logs", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "payroll_adjustments",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                employee_id = table.Column<int>(type: "integer", nullable: false),
                period_start = table.Column<DateOnly>(type: "date", nullable: false),
                period_end = table.Column<DateOnly>(type: "date", nullable: false),
                type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, collation: "case_insensitive"),
                entered_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payroll_adjustments", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "payroll_policies",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                standard_hours_per_day = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                overtime_rate_percentage = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                night_diff_rate_percentage = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                rest_day_premium_percentage = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                rest_day_overtime_rate_percentage = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                holiday_premium_percentage = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                net_pay_rounding_multiple = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                company_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payroll_policies", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "payroll_runs",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                period_start = table.Column<DateOnly>(type: "date", nullable: false),
                period_end = table.Column<DateOnly>(type: "date", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payroll_runs", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "payroll_undertime_waivers",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                employee_id = table.Column<int>(type: "integer", nullable: false),
                period_start = table.Column<DateOnly>(type: "date", nullable: false),
                period_end = table.Column<DateOnly>(type: "date", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payroll_undertime_waivers", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "punch_clock_settings",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                address = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                port = table.Column<int>(type: "integer", nullable: false),
                comm_key = table.Column<int>(type: "integer", nullable: false),
                transport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_punch_clock_settings", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "save_keys",
            columns: table => new
            {
                key = table.Column<Guid>(type: "uuid", nullable: false),
                contents = table.Column<byte[]>(type: "bytea", nullable: false),
                result = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false, collation: "case_insensitive"),
                saved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_save_keys", x => x.key);
            });

        migrationBuilder.CreateTable(
            name: "security_settings",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                session_hours = table.Column<int>(type: "integer", nullable: false),
                auto_lock_minutes = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_security_settings", x => x.id);
                table.CheckConstraint("CK_SecuritySettings_AutoLockMinutes", "auto_lock_minutes BETWEEN 0 AND 240");
                table.CheckConstraint("CK_SecuritySettings_SessionHours", "session_hours BETWEEN 1 AND 168");
            });

        migrationBuilder.CreateTable(
            name: "users",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                user_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                full_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                password_hash = table.Column<byte[]>(type: "bytea", maxLength: 64, nullable: false),
                password_salt = table.Column<byte[]>(type: "bytea", maxLength: 64, nullable: false),
                password_iterations = table.Column<int>(type: "integer", nullable: false),
                password_changed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                is_administrator = table.Column<bool>(type: "boolean", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "day_punch_pairing_slots",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                day_punch_pairing_id = table.Column<int>(type: "integer", nullable: false),
                punch_id = table.Column<int>(type: "integer", nullable: false),
                is_manual_punch = table.Column<bool>(type: "boolean", nullable: false),
                segment_index = table.Column<int>(type: "integer", nullable: false),
                role = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_day_punch_pairing_slots", x => x.id);
                table.ForeignKey(
                    name: "fk_day_punch_pairing_slots_day_punch_pairings_day_punch_pairin",
                    column: x => x.day_punch_pairing_id,
                    principalTable: "day_punch_pairings",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "employees",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                pin = table.Column<int>(type: "integer", nullable: false),
                department_id = table.Column<int>(type: "integer", nullable: true),
                is_blacklisted = table.Column<bool>(type: "boolean", nullable: false),
                qualifies_for_overtime = table.Column<bool>(type: "boolean", nullable: false),
                qualifies_for_night_diff = table.Column<bool>(type: "boolean", nullable: false),
                apply_overtime_rate_percentage_by_default = table.Column<bool>(type: "boolean", nullable: false),
                employee_type = table.Column<int>(type: "integer", nullable: false),
                daily_rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                monthly_rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                clock_in_buffer_before_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                clock_in_buffer_after_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                clock_out_buffer_before_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                clock_out_buffer_after_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                default_work_time_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                exempt_from_undertime_deduction = table.Column<bool>(type: "boolean", nullable: false),
                rest_day_work_premium_percentage = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                qualifies_for_rest_day_pay = table.Column<bool>(type: "boolean", nullable: false),
                default_leave_is_paid = table.Column<bool>(type: "boolean", nullable: false),
                default_sss = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                default_phil_health = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                default_pag_ibig = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                holiday_premium_percentage = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                qualifies_for_premium_pay = table.Column<bool>(type: "boolean", nullable: false),
                default_premium_pay = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                default_allowance = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                default_cash_advance = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_employees", x => x.id);
                table.UniqueConstraint("ak_employees_pin", x => x.pin);
                table.ForeignKey(
                    name: "fk_employees_departments_department_id",
                    column: x => x.department_id,
                    principalTable: "departments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "payroll_run_employees",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                payroll_run_id = table.Column<int>(type: "integer", nullable: false),
                employee_id = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payroll_run_employees", x => x.id);
                table.ForeignKey(
                    name: "fk_payroll_run_employees_payroll_runs_payroll_run_id",
                    column: x => x.payroll_run_id,
                    principalTable: "payroll_runs",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_access_rights",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                user_id = table.Column<int>(type: "integer", nullable: false),
                area = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                can_view = table.Column<bool>(type: "boolean", nullable: false),
                can_edit = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_access_rights", x => x.id);
                table.ForeignKey(
                    name: "fk_user_access_rights_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_sessions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                token_hash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                user_id = table.Column<int>(type: "integer", nullable: false),
                pc_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                last_seen_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                ends_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                ended_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_sessions", x => x.id);
                table.ForeignKey(
                    name: "fk_user_sessions_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "schedule_entries",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                employee_id = table.Column<int>(type: "integer", nullable: false),
                schedule_type = table.Column<int>(type: "integer", nullable: false),
                date = table.Column<DateOnly>(type: "date", nullable: false),
                work_time_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                time_in = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                is_paid_leave = table.Column<bool>(type: "boolean", nullable: true),
                restricted_time_in = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                restricted_time_out = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                clock_in_buffer_before_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                clock_in_buffer_after_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                clock_out_buffer_before_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                clock_out_buffer_after_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                overtime_eligible_override = table.Column<bool>(type: "boolean", nullable: true),
                night_diff_eligible_override = table.Column<bool>(type: "boolean", nullable: true),
                apply_overtime_rate_percentage_override = table.Column<bool>(type: "boolean", nullable: true),
                overtime_rate_percentage_override = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                night_diff_rate_percentage_override = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_schedule_entries", x => x.id);
                table.ForeignKey(
                    name: "fk_schedule_entries_employees_employee_id",
                    column: x => x.employee_id,
                    principalTable: "employees",
                    principalColumn: "pin",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "flexible_segments",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                schedule_entry_id = table.Column<int>(type: "integer", nullable: false),
                time_in = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                time_out = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                clock_in_buffer_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                clock_out_buffer_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_flexible_segments", x => x.id);
                table.ForeignKey(
                    name: "fk_flexible_segments_schedule_entries_schedule_entry_id",
                    column: x => x.schedule_entry_id,
                    principalTable: "schedule_entries",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_attendance_logs_employee_id_timestamp_punch_type",
            table: "attendance_logs",
            columns: new[] { "employee_id", "timestamp", "punch_type" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_attendance_logs_timestamp",
            table: "attendance_logs",
            column: "timestamp");

        migrationBuilder.CreateIndex(
            name: "ix_day_punch_pairing_slots_day_punch_pairing_id",
            table: "day_punch_pairing_slots",
            column: "day_punch_pairing_id");

        migrationBuilder.CreateIndex(
            name: "ix_day_punch_pairings_employee_id_date",
            table: "day_punch_pairings",
            columns: new[] { "employee_id", "date" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_departments_name",
            table: "departments",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_employees_department_id",
            table: "employees",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_flexible_segments_schedule_entry_id",
            table: "flexible_segments",
            column: "schedule_entry_id");

        migrationBuilder.CreateIndex(
            name: "ix_holidays_date",
            table: "holidays",
            column: "date",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_manual_attendance_logs_timestamp",
            table: "manual_attendance_logs",
            column: "timestamp");

        migrationBuilder.CreateIndex(
            name: "ix_payroll_adjustments_employee_id_period_start_period_end",
            table: "payroll_adjustments",
            columns: new[] { "employee_id", "period_start", "period_end" });

        migrationBuilder.CreateIndex(
            name: "ix_payroll_run_employees_payroll_run_id_employee_id",
            table: "payroll_run_employees",
            columns: new[] { "payroll_run_id", "employee_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_payroll_runs_created_at",
            table: "payroll_runs",
            column: "created_at");

        migrationBuilder.CreateIndex(
            name: "ix_payroll_undertime_waivers_employee_id_period_start_period_e",
            table: "payroll_undertime_waivers",
            columns: new[] { "employee_id", "period_start", "period_end" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_save_keys_saved_at",
            table: "save_keys",
            column: "saved_at");

        migrationBuilder.CreateIndex(
            name: "ix_schedule_entries_date",
            table: "schedule_entries",
            column: "date");

        migrationBuilder.CreateIndex(
            name: "ix_schedule_entries_employee_id_date",
            table: "schedule_entries",
            columns: new[] { "employee_id", "date" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_access_rights_user_id_area",
            table: "user_access_rights",
            columns: new[] { "user_id", "area" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_sessions_token_hash",
            table: "user_sessions",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_sessions_user_id",
            table: "user_sessions",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_users_user_name",
            table: "users",
            column: "user_name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "attendance_logs");

        migrationBuilder.DropTable(
            name: "attendance_policies");

        migrationBuilder.DropTable(
            name: "day_punch_pairing_slots");

        migrationBuilder.DropTable(
            name: "flexible_segments");

        migrationBuilder.DropTable(
            name: "holidays");

        migrationBuilder.DropTable(
            name: "manual_attendance_logs");

        migrationBuilder.DropTable(
            name: "payroll_adjustments");

        migrationBuilder.DropTable(
            name: "payroll_policies");

        migrationBuilder.DropTable(
            name: "payroll_run_employees");

        migrationBuilder.DropTable(
            name: "payroll_undertime_waivers");

        migrationBuilder.DropTable(
            name: "punch_clock_settings");

        migrationBuilder.DropTable(
            name: "save_keys");

        migrationBuilder.DropTable(
            name: "security_settings");

        migrationBuilder.DropTable(
            name: "user_access_rights");

        migrationBuilder.DropTable(
            name: "user_sessions");

        migrationBuilder.DropTable(
            name: "day_punch_pairings");

        migrationBuilder.DropTable(
            name: "schedule_entries");

        migrationBuilder.DropTable(
            name: "payroll_runs");

        migrationBuilder.DropTable(
            name: "users");

        migrationBuilder.DropTable(
            name: "employees");

        migrationBuilder.DropTable(
            name: "departments");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:CollationDefinition:case_insensitive", "und-u-ks-level2,und-u-ks-level2,icu,False")
            .OldAnnotation("Npgsql:CollationSchemasResolved", true);
    }
}
