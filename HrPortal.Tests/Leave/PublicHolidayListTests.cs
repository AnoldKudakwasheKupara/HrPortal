using System.Globalization;
using HrPortal.Migrations;
using HrPortal.Services;

namespace HrPortal.Tests.Leave
{
    public class PublicHolidayListTests
    {
        private static readonly HashSet<DateTime> Holidays = AddZimbabweHolidays2026And2027.Holidays
            .Select(h => DateTime.ParseExact(h.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture))
            .ToHashSet();

        [Fact]
        public void New_years_day_is_not_taken_from_leave_over_the_new_year()
        {
            var days = WorkingCalendar.CountWorkingDays(new DateTime(2026, 12, 28), new DateTime(2027, 1, 5), Holidays);

            Assert.Equal(6, days);
        }

        [Fact]
        public void Every_date_is_listed_once()
        {
            Assert.Equal(AddZimbabweHolidays2026And2027.Holidays.Length, Holidays.Count);
        }

        [Fact]
        public void A_holiday_on_a_sunday_is_also_kept_on_the_monday()
        {
            foreach (var sunday in Holidays.Where(d => d.DayOfWeek == DayOfWeek.Sunday))
                Assert.Contains(sunday.AddDays(1), Holidays);
        }

        [Fact]
        public void Heroes_and_defence_forces_days_are_the_second_monday_of_august_and_the_day_after()
        {
            foreach (var year in new[] { 2026, 2027 })
            {
                var heroes = Enumerable.Range(8, 7).Select(d => new DateTime(year, 8, d)).Single(d => d.DayOfWeek == DayOfWeek.Monday);

                Assert.Contains(heroes, Holidays);
                Assert.Contains(heroes.AddDays(1), Holidays);
            }
        }
    }
}
