using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Security;
using HrPortal.Services.Notifications;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Services
{
    public class NotificationService
    {
        private readonly ApplicationDbContext _context;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<NotificationService> _logger;
        private readonly ApproverDirectory _approvers;

        private readonly List<PendingEmail> _pending = new();

        private readonly List<Push.PushItem> _pendingPush = new();

        private HashSet<int>? _staffHere;

        public NotificationService(
            ApplicationDbContext context,
            IServiceScopeFactory scopeFactory,
            ILogger<NotificationService> logger,
            ApproverDirectory approvers)
        {
            _context = context;
            _scopeFactory = scopeFactory;
            _logger = logger;
            _approvers = approvers;

            _context.SavedChanges += OnSavedChanges;
        }

        /// <summary>
        /// Puts a notification in the person's bell, and emails it
        /// too when it is given a kind. Without one it stays in the
        /// bell: most of what the portal says is progress or a
        /// repeated nudge, and an inbox that gets all of it is one
        /// that stops being read.
        /// </summary>
        public void Notify(
            int employeeId,
            string title,
            string message,
            string? link = null,
            EmailKind? email = null,
            int? companyId = null)
        {
            var company = link == null
                ? null
                : companyId ?? PortalFor(employeeId);

            _context.Notifications.Add(
                new Notification
                {
                    EmployeeId = employeeId,
                    Title = title,
                    Message = message,
                    Link = link,
                    CompanyId = company,
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow
                });

            if (email is EmailKind kind)
                _pending.Add(new PendingEmail(employeeId, title, message, link, kind, company));

            _pendingPush.Add(new Push.PushItem(employeeId, title, message, link, company));
        }

        /// <summary>
        /// The portal a notification's link should open on: this one when
        /// the person works here, otherwise the portal of the company that
        /// employs them, since that is where they can sign in.
        /// </summary>
        private int? PortalFor(int employeeId)
        {
            if (_context.CompanyFilter is not int here || here <= 0)
                return null;

            _staffHere ??= _context.EmployeeCompanies
                .AsNoTracking()
                .Where(m => m.CompanyId == here)
                .Select(m => m.EmployeeId)
                .ToHashSet();

            if (_staffHere.Contains(employeeId))
                return here;

            return _context.Employees
                .AsNoTracking()
                .Where(e => e.Id == employeeId)
                .Select(e => (int?)e.HomeCompanyId)
                .FirstOrDefault() ?? here;
        }

        /// <summary>
        /// Tells everybody who holds the role at the company that
        /// employs the person the request is from, not one person
        /// named on a settings page. A company with two HR officers
        /// has two people who may act, and a request either of them
        /// can decide should reach both.
        /// </summary>
        public async Task NotifyApproverAsync(
            ApprovalRole role,
            int requesterId,
            string title,
            string message,
            string? link = null,
            EmailKind? email = null)
        {
            var approvers = await _approvers.EmployeeIdsForAsync(role, requesterId);

            var home = await _context.Employees
                .Where(e => e.Id == requesterId)
                .Select(e => (int?)e.HomeCompanyId)
                .FirstOrDefaultAsync();

            foreach (var employeeId in approvers)
                Notify(employeeId, title, message, link, email, home);
        }

        private void OnSavedChanges(object? sender, SavedChangesEventArgs e)
        {
            if (_pendingPush.Count > 0)
            {
                var pushes = _pendingPush.ToList();
                _pendingPush.Clear();

                _ = PushAsync(pushes);
            }

            if (_pending.Count == 0)
                return;

            var batch = _pending.ToList();
            _pending.Clear();

            _ = DeliverAsync(batch);
        }

        private async Task DeliverAsync(List<PendingEmail> batch)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();

                var channels = scope.ServiceProvider
                    .GetServices<INotificationChannel>()
                    .Where(c => c.IsEnabled)
                    .ToList();

                if (channels.Count == 0)
                    return;

                var context = scope.ServiceProvider
                    .GetRequiredService<ApplicationDbContext>();

                var employeeIds = batch
                    .Select(p => p.EmployeeId)
                    .Distinct()
                    .ToList();

                var recipients = await context.Employees
                    .AsNoTracking()
                    .Where(emp => employeeIds.Contains(emp.Id))
                    .Select(emp => new
                    {
                        emp.Id,
                        emp.Email,
                        emp.FirstName,
                        Name = emp.FirstName + " " + emp.LastName,
                        HomeKey = emp.HomeCompany.Key
                    })
                    .ToDictionaryAsync(emp => emp.Id);

                var companyKeys = await context.Companies
                    .AsNoTracking()
                    .ToDictionaryAsync(c => c.Id, c => c.Key);

                var mainBase = scope.ServiceProvider
                    .GetRequiredService<Microsoft.Extensions.Options.IOptions<EmailOptions>>()
                    .Value.PortalBaseUrl;

                var outbound = new List<OutboundNotification>();

                foreach (var item in batch)
                {
                    if (!recipients.TryGetValue(item.EmployeeId, out var to))
                        continue;

                    outbound.Add(new OutboundNotification(
                        item.EmployeeId,
                        to.Email,
                        to.Name,
                        to.FirstName,
                        item.Title,
                        item.Message,
                        PortalLinks.For(
                            item.CompanyId is int c && companyKeys.TryGetValue(c, out var key) ? key : null,
                            item.Link,
                            mainBase),
                        item.Kind,
                        // The email wears the colours of the portal its
                        // link opens, so an MMC link never arrives in an
                        // Intellego email.
                        item.CompanyId is int linked && companyKeys.TryGetValue(linked, out var linkedKey)
                            ? linkedKey
                            : to.HomeKey));
                }

                if (outbound.Count == 0)
                    return;

                foreach (var channel in channels)
                {
                    try
                    {
                        var report = await channel.DeliverAsync(outbound);

                        if (!report.AllDelivered)
                        {
                            _logger.LogWarning(
                                "The {Channel} channel delivered " +
                                "{Delivered} of {Total} notification(s); " +
                                "{Failed} failed.",
                                channel.Name,
                                report.Delivered,
                                outbound.Count,
                                report.Failed);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(
                            ex,
                            "The {Channel} channel could not deliver " +
                            "{Count} notification(s).",
                            channel.Name,
                            outbound.Count);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Could not deliver {Count} notification(s).",
                    batch.Count);
            }
        }

        /// <summary>
        /// Puts the notifications on the phones of anybody who turned
        /// them on. A phone that cannot be reached does not hold up the
        /// page, and the bell still has every notification.
        /// </summary>
        private async Task PushAsync(List<Push.PushItem> batch)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();

                await scope.ServiceProvider
                    .GetRequiredService<Push.PushSender>()
                    .SendAsync(batch);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not put {Count} notification(s) on phones.", batch.Count);
            }
        }

        private sealed record PendingEmail(
            int EmployeeId,
            string Title,
            string Message,
            string? Link,
            EmailKind Kind,
            int? CompanyId);
    }
}
