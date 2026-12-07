using HrPortal.DbContexts;
using HrPortal.Services;
using HrPortal.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Controllers
{
    [Authorize]
    public class MyNotificationsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly CurrentUserService _currentUser;
        private readonly EmailOptions _email;
        private readonly PortalHandoffService _handoffs;

        public MyNotificationsController(
            ApplicationDbContext context,
            CurrentUserService currentUser,
            Microsoft.Extensions.Options.IOptions<EmailOptions> email,
            PortalHandoffService handoffs)
        {
            _context = context;
            _currentUser = currentUser;
            _email = email.Value;
            _handoffs = handoffs;
        }

        public async Task<IActionResult> Index(string? show, int page = 1)
        {
            var employeeId = await _currentUser.GetEmployeeIdAsync();

            if (employeeId == null)
                return View("NoEmployeeRecord");

            var mine = _context.Notifications
                .AsNoTracking()
                .Where(n => n.EmployeeId == employeeId.Value);

            var group = NotificationsIndexViewModel.Normalise(show);
            var weekAgo = DateTime.UtcNow.AddDays(-7);

            var shown = group switch
            {
                NotificationsIndexViewModel.Unread => mine.Where(n => !n.IsRead),
                NotificationsIndexViewModel.Read => mine.Where(n => n.IsRead),
                _ => mine
            };

            return View(new NotificationsIndexViewModel
            {
                Show = group,
                Total = await mine.CountAsync(),
                UnreadCount = await mine.CountAsync(n => !n.IsRead),
                ThisWeek = await mine.CountAsync(n => n.CreatedAt >= weekAgo),
                Page = await shown
                    .OrderByDescending(n => n.CreatedAt)
                    .ThenByDescending(n => n.Id)
                    .ToPagedResultAsync(page, PagedList.DefaultPageSize)
            });
        }

        public async Task<IActionResult> Open(int id)
        {
            var employeeId = await _currentUser.GetEmployeeIdAsync();

            if (employeeId == null)
                return View("NoEmployeeRecord");

            var notification = await _context.Notifications
                .FirstOrDefaultAsync(n =>
                    n.Id == id &&
                    n.EmployeeId == employeeId.Value);

            if (notification == null)
                return NotFound();

            if (!notification.IsRead)
            {
                notification.IsRead = true;
                await _context.SaveChangesAsync();
            }

            if (!string.IsNullOrWhiteSpace(notification.Link) &&
                Url.IsLocalUrl(notification.Link))
            {
                // Only send somebody to the other company's portal when
                // they work there and can sign in; otherwise open it on
                // this one, where a supervisor still sees their reports.
                if (notification.CompanyId is int company && company != _context.CompanyFilter &&
                    await _context.EmployeeCompanies.AnyAsync(m => m.EmployeeId == employeeId.Value && m.CompanyId == company))
                {
                    var key = await _context.Companies
                        .Where(c => c.Id == company)
                        .Select(c => c.Key)
                        .FirstOrDefaultAsync();

                    var there = PortalLinks.BaseFor(key, _email.PortalBaseUrl);

                    // The other portal has its own sign-in, so carry them
                    // across with a one-time pass rather than asking for
                    // their password again.
                    if (there != null &&
                        int.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var userId))
                    {
                        var token = await _handoffs.CreateAsync(userId, company, notification.Link);
                        return Redirect($"{there}/Session/Handoff?token={Uri.EscapeDataString(token)}");
                    }
                }

                return Redirect(notification.Link);
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkRead(int id)
        {
            var employeeId = await _currentUser.GetEmployeeIdAsync();

            if (employeeId == null)
                return View("NoEmployeeRecord");

            var notification = await _context.Notifications
                .FirstOrDefaultAsync(n =>
                    n.Id == id &&
                    n.EmployeeId == employeeId.Value);

            if (notification == null)
                return NotFound();

            notification.IsRead = true;

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllRead()
        {
            var employeeId = await _currentUser.GetEmployeeIdAsync();

            if (employeeId == null)
                return View("NoEmployeeRecord");

            var unread = await _context.Notifications
                .Where(n =>
                    n.EmployeeId == employeeId.Value &&
                    !n.IsRead)
                .ToListAsync();

            if (unread.Count == 0)
                return RedirectToAction(nameof(Index));

            foreach (var notification in unread)
            {
                notification.IsRead = true;
            }

            await _context.SaveChangesAsync();

            TempData["Success"] =
                $"{unread.Count} notification(s) marked as read.";

            return RedirectToAction(nameof(Index));
        }
    }
}
