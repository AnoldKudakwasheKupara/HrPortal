using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Security;
using HrPortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Controllers
{
    /// <summary>
    /// Anybody can tell the portal's keepers what is awkward or what
    /// they would like; administrators read it alongside how often
    /// each page is used.
    /// </summary>
    [Authorize]
    public class FeedbackController : Controller
    {
        public const int MaxLength = 2000;

        private readonly ApplicationDbContext _context;
        private readonly CurrentUserService _currentUser;
        private readonly NotificationService _notifications;

        public FeedbackController(
            ApplicationDbContext context,
            CurrentUserService currentUser,
            NotificationService notifications)
        {
            _context = context;
            _currentUser = currentUser;
            _notifications = notifications;
        }

        public IActionResult Create(string? from)
        {
            ViewBag.From = Url.IsLocalUrl(from) ? from : null;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string? message, string? from, bool idea = false)
        {
            message = message?.Trim();

            if (string.IsNullOrEmpty(message))
            {
                ModelState.AddModelError("message", "Write what happened or what you would like.");
            }
            else if (message.Length > MaxLength)
            {
                ModelState.AddModelError("message", $"Keep it to {MaxLength} characters.");
            }

            var page = Url.IsLocalUrl(from) ? from! : "/";

            if (!ModelState.IsValid)
            {
                ViewBag.From = page;
                ViewBag.Message = message;
                return View();
            }

            var employeeId = await _currentUser.GetEmployeeIdAsync();
            var company = CompanyScope.Current ?? CompanyScope.IdFor(Brand.Main.Key) ?? Company.IntellegoId;
            var agent = Request.Headers.UserAgent.ToString();

            _context.Feedback.Add(new Feedback
            {
                EmployeeId = employeeId,
                CompanyId = company,
                Page = page.Length > 300 ? page[..300] : page,
                Message = message!,
                IsIdea = idea,
                Device = agent.Length > 300 ? agent[..300] : agent,
                CreatedAt = DateTime.UtcNow
            });

            var admins = await _context.Employees
                .Where(e => e.UserId != null && e.IsActive &&
                            _context.UserIdsWithRole(new[] { Roles.Administrator }, null).Contains(e.UserId!.Value))
                .Select(e => e.Id)
                .ToListAsync();

            var who = await _currentUser.GetDisplayNameAsync() ?? "Somebody";

            foreach (var admin in admins.Where(a => a != employeeId))
            {
                _notifications.Notify(
                    admin,
                    idea ? "New idea for the portal" : "Problem reported on the portal",
                    $"{who}: {(message!.Length > 140 ? message[..137] + "..." : message)}",
                    "/Feedback");
            }

            await _context.SaveChangesAsync();

            TempData["Success"] = "Thank you. Your message has been sent to the people who look after the portal.";

            return Url.IsLocalUrl(from) ? LocalRedirect(from!) : RedirectToAction("Index", "Home");
        }

        [Authorize(Roles = Roles.AdminOnly)]
        public async Task<IActionResult> Index(int days = 30)
        {
            days = Math.Clamp(days, 1, 365);
            var since = DateTime.UtcNow.Date.AddDays(-days + 1);
            var here = _context.CompanyFilter;

            ViewBag.Days = days;

            ViewBag.Usage = await _context.PageUsage
                .AsNoTracking()
                .Where(u => u.Day >= since && (here == null || u.CompanyId == here))
                .GroupBy(u => u.Page)
                .Select(g => new PageCount(g.Key, g.Sum(u => u.Views)))
                .OrderByDescending(p => p.Views)
                .Take(25)
                .ToListAsync();

            return View(await _context.Feedback
                .AsNoTracking()
                .Include(f => f.Employee)
                .Where(f => here == null || f.CompanyId == here)
                .OrderBy(f => f.ResolvedAt != null)
                .ThenByDescending(f => f.CreatedAt)
                .Take(200)
                .ToListAsync());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = Roles.AdminOnly)]
        public async Task<IActionResult> Resolve(int id)
        {
            var item = await _context.Feedback.FirstOrDefaultAsync(f => f.Id == id);

            if (item == null)
                return NotFound();

            item.ResolvedAt = item.ResolvedAt == null ? DateTime.UtcNow : null;
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }
    }

    public sealed record PageCount(string Page, int Views);
}
