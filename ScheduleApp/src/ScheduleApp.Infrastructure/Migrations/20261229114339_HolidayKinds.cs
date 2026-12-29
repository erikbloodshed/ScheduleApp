using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScheduleApp.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261229114339_HolidayKinds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // What the rows there already have: the law's premiums, and every holiday paid as it was until now, as a regular one.
        migrationBuilder.AddColumn<decimal>(
            name: "special_day_on_rest_day_premium_percentage",
            table: "payroll_policies",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0.50m);

        migrationBuilder.AddColumn<decimal>(
            name: "special_day_premium_percentage",
            table: "payroll_policies",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0.30m);

        migrationBuilder.AddColumn<string>(
            name: "kind",
            table: "holidays",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "Regular");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "special_day_on_rest_day_premium_percentage",
            table: "payroll_policies");

        migrationBuilder.DropColumn(
            name: "special_day_premium_percentage",
            table: "payroll_policies");

        migrationBuilder.DropColumn(
            name: "kind",
            table: "holidays");
    }
}
