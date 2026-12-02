using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Security;
using HrPortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Controllers
{
    public sealed record SearchHit(string Group, string Icon, string Title, string? Detail, string Url);

    /// <summary>
    /// One box that finds pages, people, documents, policies and the
    /// person's own requests. It only ever finds what the same person
    /// could open from the menu: documents and policies by their
    /// audience, requests only their own.
    /// </summary>
    [Authorize]
    public class SearchController : Controller
    {
        private const int Each = 8;

        private readonly ApplicationDbContext _context;
        private readonly CurrentUserService _currentUser;

        public SearchController(ApplicationDbContext context, CurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        private sealed record Destination(string Title, string Keywords, string Icon, string Controller, string Action, Func<System.Security.Claims.ClaimsPrincipal, bool> Allowed);

        private static readonly Destination[] Destinations =
        {
            new("Request leave", "leave holiday time off vacation apply", "fa-plane-departure", "MyLeave", "Create", _ => true),
            new("My leave", "leave balance days requests", "fa-calendar-days", "MyLeave", "Index", _ => true),
            new("Team calendar", "away calendar who off absent", "fa-calendar-week", "TeamCalendar", "Index", _ => true),
            new("Apply for a loan", "loan money advance borrow", "fa-hand-holding-dollar", "MyLoans", "Create", _ => true),
            new("My loans", "loan repayment", "fa-hand-holding-dollar", "MyLoans", "Index", _ => true),
            new("Apply for a course", "course study exam programme training", "fa-user-graduate", "MyCourses", "Create", _ => true),
            new("My forms", "nyaradzo minerva funeral pension form sign", "fa-file-signature", "MyForms", "Index", _ => true),
            new("My training", "training course materials feedback", "fa-graduation-cap", "MyTraining", "Index", _ => true),
            new("My to-do list", "tasks todo to-do", "fa-list-check", "Todo", "Index", _ => true),
            new("My profile", "profile next of kin details record", "fa-id-badge", "MyProfile", "Index", _ => true),
            new("My assets", "laptop phone equipment assets", "fa-laptop", "MyAssets", "Index", _ => true),
            new("Notifications", "alerts bell messages", "fa-bell", "MyNotifications", "Index", _ => true),
            new("Staff directory", "people colleagues phone email directory", "fa-address-book", "Directory", "Index", _ => true),
            new("Documents", "forms templates files repository", "fa-folder-open", "Repository", "Index", _ => true),
            new("Policies", "policy rules handbook", "fa-scale-balanced", "Policy", "Index", _ => true),
            new("Weekly reports", "report week", "fa-file-contract", "WeeklyReport", "Index", _ => true),
            new("Send feedback", "feedback problem idea suggestion", "fa-comment-dots", "Feedback", "Create", _ => true),
            new("Help and support", "help support contact", "fa-circle-question", "Help", "Index", _ => true),
            new("Employees", "staff employees records hr", "fa-users", "Employee", "Index", u => u.IsInRole(Roles.HrOfficer) || u.IsInRole(Roles.Administrator)),
            new("Leave review", "approve leave hr review", "fa-inbox", "LeaveApproval", "Index", u => u.IsInRole(Roles.HrOfficer)),
            new("Leave balances", "balances days upload", "fa-scale-balanced", "LeaveBalance", "Index", u => u.IsInRole(Roles.HrOfficer) || u.IsInRole(Roles.RecordsViewer)),
            new("Final approval", "approve leave director", "fa-stamp", "LeaveApproval", "FinalApproval", u => u.IsInRole(Roles.Md)),
            new("Provider forms", "nyaradzo minerva forms hr", "fa-file-signature", "ProviderForm", "Index", u => u.IsInRole(Roles.HrOfficer)),
            new("Reports", "reports audit numbers", "fa-chart-column", "Reports", "Index", u => u.IsInRole(Roles.HrOfficer) || u.IsInRole(Roles.Md) || u.IsInRole(Roles.Administrator)),
            new("Roles and access", "roles access permissions", "fa-user-shield", "Role", "Index", u => u.IsInRole(Roles.Administrator)),
            new("Feedback and usage", "feedback usage", "fa-comments", "Feedback", "Index", u => u.IsInRole(Roles.Administrator))
        };

        public async Task<IActionResult> Index(string? q)
        {
            q = q?.Trim();
            ViewBag.Query = q;

            if (string.IsNullOrEmpty(q) || q.Length < 2)
                return View(new List<SearchHit>());

            if (q.Length > 80)
                q = q[..80];

            var term = q.ToLowerInvariant();
            var hits = new List<SearchHit>();

            hits.AddRange(Destinations
                .Where(d => d.Allowed(User) && (d.Title.ToLowerInvariant().Contains(term) ||
                                                d.Keywords.Split(' ').Any(k => k.StartsWith(term) || term.StartsWith(k))))
                .Take(Each)
                .Select(d => new SearchHit("Pages", d.Icon, d.Title, null, Url.Action(d.Action, d.Controller)!)));

            var people = await _context.StaffHere
                .AsNoTracking()
                .Where(e => e.IsActive &&
                            ((e.FirstName + " " + e.LastName).ToLower().Contains(term) ||
                             (e.JobTitle != null && e.JobTitle.ToLower().Contains(term)) ||
                             e.Email.ToLower().Contains(term)))
                .OrderBy(e => e.FirstName)
                .Take(Each)
                .Select(e => new { e.FirstName, e.LastName, e.JobTitle, Department = e.Department.Name })
                .ToListAsync();

            hits.AddRange(people.Select(p => new SearchHit(
                "People", "fa-user", $"{p.FirstName} {p.LastName}",
                string.Join(", ", new[] { p.JobTitle, p.Department }.Where(x => !string.IsNullOrEmpty(x))),
                Url.Action("Index", "Directory", new { search = $"{p.FirstName} {p.LastName}" })!)));

            var audiences = AudienceRules.Visible(User);

            var documents = await _context.RepositoryDocuments
                .AsNoTracking()
                .Where(d => d.Folder.IsActive && audiences.Contains(d.Folder.Audience) &&
                            (d.Title.ToLower().Contains(term) || d.OriginalFileName.ToLower().Contains(term)))
                .OrderByDescending(d => d.UploadedAt)
                .Take(Each)
                .Select(d => new { d.Title, Folder = d.Folder.Name })
                .ToListAsync();

            hits.AddRange(documents.Select(d => new SearchHit(
                "Documents", "fa-file-lines", d.Title, d.Folder,
                Url.Action("Index", "Repository", new { search = d.Title })!)));

            var policies = await _context.Policies
                .AsNoTracking()
                .Where(p => p.Status == PolicyStatus.Active && audiences.Contains(p.Audience) &&
                            (p.Title.ToLower().Contains(term) || (p.Reference != null && p.Reference.ToLower().Contains(term))))
                .OrderBy(p => p.Title)
                .Take(Each)
                .Select(p => new { p.Id, p.Title, p.Category })
                .ToListAsync();

            hits.AddRange(policies.Select(p => new SearchHit(
                "Policies", "fa-scale-balanced", p.Title, p.Category, Url.Action("Details", "Policy", new { id = p.Id })!)));

            var me = await _currentUser.GetEmployeeIdAsync();

            if (me != null)
            {
                var leave = await _context.LeaveRequests.AsNoTracking()
                    .Where(r => r.EmployeeId == me && (r.RequestNumber.ToLower().Contains(term) || (r.Reason != null && r.Reason.ToLower().Contains(term)) || r.LeaveType.Name.ToLower().Contains(term)))
                    .OrderByDescending(r => r.StartDate).Take(Each)
                    .Select(r => new { r.Id, r.RequestNumber, Type = r.LeaveType.Name, r.StartDate, r.EndDate })
                    .ToListAsync();

                hits.AddRange(leave.Select(r => new SearchHit(
                    "Your requests", "fa-calendar-days", $"{r.RequestNumber}, {r.Type}",
                    r.StartDate.Date == r.EndDate.Date ? r.StartDate.ToString("d MMM yyyy") : $"{r.StartDate:d MMM} – {r.EndDate:d MMM yyyy}",
                    Url.Action("Details", "MyLeave", new { id = r.Id })!)));

                var loans = await _context.LoanApplications.AsNoTracking()
                    .Where(l => l.EmployeeId == me && (l.ApplicationNumber.ToLower().Contains(term) || l.Purpose.ToLower().Contains(term)))
                    .OrderByDescending(l => l.CreatedAt).Take(Each)
                    .Select(l => new { l.Id, l.ApplicationNumber, l.Purpose })
                    .ToListAsync();

                hits.AddRange(loans.Select(l => new SearchHit(
                    "Your requests", "fa-hand-holding-dollar", $"{l.ApplicationNumber}, loan",
                    l.Purpose.Length > 60 ? l.Purpose[..60] + "..." : l.Purpose,
                    Url.Action("Details", "MyLoans", new { id = l.Id })!)));

                var courses = await _context.CourseApplications.AsNoTracking()
                    .Where(c => c.EmployeeId == me && (c.ApplicationNumber.ToLower().Contains(term) || c.ProgramIntended.ToLower().Contains(term)))
                    .OrderByDescending(c => c.CreatedAt).Take(Each)
                    .Select(c => new { c.Id, c.ApplicationNumber, c.ProgramIntended })
                    .ToListAsync();

                hits.AddRange(courses.Select(c => new SearchHit(
                    "Your requests", "fa-user-graduate", $"{c.ApplicationNumber}, course", c.ProgramIntended,
                    Url.Action("Details", "MyCourses", new { id = c.Id })!)));
            }

            return View(hits);
        }
    }
}
