using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Security;
using HrPortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Controllers
{
    public sealed record CalendarPerson(int Id, string Name, string? Department, bool IsMe);

    public sealed record CalendarLeave(int EmployeeId, DateTime Start, DateTime End, decimal Days, bool Pending, int? RequestId);

    public sealed class TeamCalendarModel
    {
        public DateTime Month { get; init; }
        public List<CalendarPerson> People { get; init; } = new();
        public List<CalendarLeave> Leave { get; init; } = new();
        public IReadOnlySet<DateTime> Holidays { get; init; } = new HashSet<DateTime>();
        public bool WholeCompany { get; init; }
        public List<(int Id, string Name)> Departments { get; init; } = new();
        public int? DepartmentId { get; init; }
    }

    /// <summary>
    /// Who is away when. Everybody sees their own department's approved
    /// leave, by name and dates only. HR, directors and the leave,
    /// records and leave calendar viewers see the whole company and leave still waiting
    /// for a decision; a supervisor also sees the people who report to
    /// them, waiting leave included.
    /// </summary>
    [Authorize]
    public class TeamCalendarController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly CurrentUserService _currentUser;
        private readonly WorkingCalendar _calendar;

        public TeamCalendarController(ApplicationDbContext context, CurrentUserService currentUser, WorkingCalendar calendar)
        {
            _context = context;
            _currentUser = currentUser;
            _calendar = calendar;
        }

        public async Task<IActionResult> Index(int? year, int? month, int? department)
        {
            var me = await _currentUser.GetEmployeeAsync();

            if (me == null)
                return View("NoEmployeeRecord");

            var today = DateTime.Today;
            var first = new DateTime(
                Math.Clamp(year ?? today.Year, 2000, 2100),
                Math.Clamp(month ?? today.Month, 1, 12),
                1);
            var last = first.AddMonths(1).AddDays(-1);

            var whole = User.IsInRole(Roles.HrOfficer) || User.IsInRole(Roles.Md) ||
                        User.IsInRole(Roles.LeaveViewer) || User.IsInRole(Roles.RecordsViewer) ||
                        User.IsInRole(Roles.LeaveCalendarViewer);

            var staff = _context.StaffHere.AsNoTracking().Where(e => e.IsActive);

            var shown = whole
                ? (department == null ? staff : staff.Where(e => e.DepartmentId == department))
                : staff.Where(e => e.DepartmentId == me.DepartmentId || e.SupervisorId == me.Id || e.Id == me.Id);

            var people = await shown
                .OrderBy(e => e.FirstName).ThenBy(e => e.LastName)
                .Select(e => new { e.Id, Name = e.FirstName + " " + e.LastName, Department = e.Department.Name, e.SupervisorId })
                .ToListAsync();

            var ids = people.Select(p => p.Id).ToList();
            var mine = people.Where(p => p.SupervisorId == me.Id).Select(p => p.Id).ToHashSet();

            var waiting = new[]
            {
                LeaveRequestStatus.SupervisorReview, LeaveRequestStatus.Submitted, LeaveRequestStatus.HRReview,
                LeaveRequestStatus.HRApproved, LeaveRequestStatus.MDReview
            };

            var leave = await _context.LeaveRequests
                .AsNoTracking()
                .Where(r => ids.Contains(r.EmployeeId) &&
                            r.StartDate <= last && r.EndDate >= first &&
                            (r.Status == LeaveRequestStatus.Approved || waiting.Contains(r.Status)))
                .Select(r => new { r.Id, r.EmployeeId, r.StartDate, r.EndDate, r.NumberOfDays, r.Status })
                .ToListAsync();

            var visible = leave
                .Where(r => r.Status == LeaveRequestStatus.Approved || whole || mine.Contains(r.EmployeeId) || r.EmployeeId == me.Id)
                .Select(r => new CalendarLeave(
                    r.EmployeeId,
                    r.StartDate.Date,
                    r.EndDate.Date,
                    r.NumberOfDays,
                    r.Status != LeaveRequestStatus.Approved,
                    r.EmployeeId == me.Id ? r.Id : null))
                .OrderBy(l => l.Start)
                .ToList();

            var departments = whole
                ? (await _context.DepartmentsHere.AsNoTracking().OrderBy(d => d.Name).Select(d => new { d.Id, d.Name }).ToListAsync())
                    .Select(d => (d.Id, d.Name)).ToList()
                : new List<(int, string)>();

            return View(new TeamCalendarModel
            {
                Month = first,
                People = people.Select(p => new CalendarPerson(p.Id, p.Name, p.Department, p.Id == me.Id)).ToList(),
                Leave = visible,
                Holidays = await _calendar.HolidaysAsync(first, last),
                WholeCompany = whole,
                Departments = departments,
                DepartmentId = department
            });
        }
    }
}
