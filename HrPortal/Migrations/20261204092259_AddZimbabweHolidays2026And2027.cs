using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HrPortal.Migrations
{
    /// <summary>
    /// Zimbabwe's public holidays for 2026 and 2027, so leave across them
    /// is not counted. Under the Public Holidays and Prohibition of
    /// Business Act a holiday on a Sunday is also observed on the Monday,
    /// so those Mondays are listed too. Munhumutapa Day (15 September)
    /// was added by SI 148 of 2026. A date already in the list is left as
    /// it is, so nothing HR entered is duplicated or changed.
    /// </summary>
    public partial class AddZimbabweHolidays2026And2027 : Migration
    {
        public static readonly (string Date, string Name)[] Holidays =
        {
            ("2026-01-01", "New Year's Day"),
            ("2026-02-21", "Robert Gabriel Mugabe National Youth Day"),
            ("2026-04-03", "Good Friday"),
            ("2026-04-04", "Holy Saturday"),
            ("2026-04-06", "Easter Monday"),
            ("2026-04-18", "Independence Day"),
            ("2026-05-01", "Workers' Day"),
            ("2026-05-25", "Africa Day"),
            ("2026-08-10", "Heroes' Day"),
            ("2026-08-11", "Defence Forces Day"),
            ("2026-09-15", "Munhumutapa Day"),
            ("2026-12-22", "Unity Day"),
            ("2026-12-25", "Christmas Day"),
            ("2026-12-26", "Boxing Day"),

            ("2027-01-01", "New Year's Day"),
            ("2027-02-21", "Robert Gabriel Mugabe National Youth Day"),
            ("2027-02-22", "Robert Gabriel Mugabe National Youth Day (observed, falls on a Sunday)"),
            ("2027-03-26", "Good Friday"),
            ("2027-03-27", "Holy Saturday"),
            ("2027-03-29", "Easter Monday"),
            ("2027-04-18", "Independence Day"),
            ("2027-04-19", "Independence Day (observed, falls on a Sunday)"),
            ("2027-05-01", "Workers' Day"),
            ("2027-05-25", "Africa Day"),
            ("2027-08-09", "Heroes' Day"),
            ("2027-08-10", "Defence Forces Day"),
            ("2027-09-15", "Munhumutapa Day"),
            ("2027-12-22", "Unity Day"),
            ("2027-12-25", "Christmas Day"),
            ("2027-12-26", "Boxing Day"),
            ("2027-12-27", "Boxing Day (observed, falls on a Sunday)")
        };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (date, name) in Holidays)
            {
                var safeName = name.Replace("'", "''");

                migrationBuilder.Sql($@"
                    INSERT INTO ""PublicHolidays"" (""Name"", ""Date"", ""Notes"", ""CreatedAt"")
                    SELECT '{safeName}', DATE '{date}', 'Added from the official Zimbabwe public holiday list.', now() AT TIME ZONE 'UTC'
                    WHERE NOT EXISTS (
                        SELECT 1 FROM ""PublicHolidays"" WHERE ""Date""::date = DATE '{date}'
                    );");
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                DELETE FROM ""PublicHolidays""
                WHERE ""Notes"" = 'Added from the official Zimbabwe public holiday list.';");
        }
    }
}
