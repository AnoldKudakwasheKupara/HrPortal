using System.Net;
using System.Text.Json;
using HrPortal.DbContexts;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HrPortal.Services.Push
{
    /// <summary>One notification to put on somebody's phones.</summary>
    public sealed record PushItem(int EmployeeId, string Title, string Message, string? Link, int? CompanyId);

    /// <summary>
    /// Puts the portal's notifications on the phones people turned them
    /// on for. A notification about one company goes to the devices that
    /// asked on that company's portal, so tapping it opens the right one;
    /// somebody with no device there still gets it on the others.
    /// </summary>
    public class PushSender
    {
        public const string ClientName = "push";

        private readonly ApplicationDbContext _context;
        private readonly IHttpClientFactory _http;
        private readonly PushKeys _keys;
        private readonly EmailOptions _email;
        private readonly ILogger<PushSender> _logger;

        public PushSender(
            ApplicationDbContext context,
            IHttpClientFactory http,
            PushKeys keys,
            IOptions<EmailOptions> email,
            ILogger<PushSender> logger)
        {
            _context = context;
            _http = http;
            _keys = keys;
            _email = email.Value;
            _logger = logger;
        }

        public async Task<int> SendAsync(IReadOnlyCollection<PushItem> items, CancellationToken cancellation = default)
        {
            var employeeIds = items.Select(i => i.EmployeeId).Distinct().ToList();

            var users = await _context.Employees
                .AsNoTracking()
                .Where(e => employeeIds.Contains(e.Id) && e.UserId != null && e.IsActive)
                .ToDictionaryAsync(e => e.Id, e => e.UserId!.Value, cancellation);

            if (users.Count == 0)
                return 0;

            var userIds = users.Values.ToList();

            var devices = await _context.PushDevices
                .Where(d => userIds.Contains(d.UserId))
                .ToListAsync(cancellation);

            if (devices.Count == 0)
                return 0;

            var unread = await _context.Notifications
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(n => employeeIds.Contains(n.EmployeeId) && !n.IsRead)
                .GroupBy(n => n.EmployeeId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, cancellation);

            var (publicKey, privateKey) = await _keys.GetAsync();

            using var vapid = new VapidAuthentication(publicKey, privateKey) { Subject = Subject() };

            var client = new PushServiceClient(_http.CreateClient(ClientName))
            {
                DefaultAuthentication = vapid,
                AutoRetryAfter = false
            };

            var sent = 0;
            var gone = new List<Entities.PushDevice>();

            foreach (var item in items)
            {
                if (!users.TryGetValue(item.EmployeeId, out var userId))
                    continue;

                var mine = devices.Where(d => d.UserId == userId && !gone.Contains(d)).ToList();
                var here = mine.Where(d => item.CompanyId == null || d.CompanyId == item.CompanyId).ToList();

                var payload = JsonSerializer.Serialize(new
                {
                    title = item.Title,
                    body = item.Message.Length > 300 ? item.Message[..297] + "..." : item.Message,
                    url = string.IsNullOrWhiteSpace(item.Link) ? "/MyNotifications" : item.Link,
                    count = unread.GetValueOrDefault(item.EmployeeId)
                });

                foreach (var device in here.Count > 0 ? here : mine)
                {
                    var subscription = new PushSubscription { Endpoint = device.Endpoint };
                    subscription.SetKey(PushEncryptionKeyName.P256DH, device.P256dh);
                    subscription.SetKey(PushEncryptionKeyName.Auth, device.Auth);

                    try
                    {
                        await client.RequestPushMessageDeliveryAsync(
                            subscription,
                            new PushMessage(payload) { TimeToLive = 24 * 60 * 60, Urgency = PushMessageUrgency.Normal },
                            cancellation);

                        device.LastSentAt = DateTime.UtcNow;
                        sent++;
                    }
                    catch (PushServiceClientException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                    {
                        gone.Add(device);
                    }
                    catch (Exception ex) when (ex is PushServiceClientException or HttpRequestException or TaskCanceledException)
                    {
                        _logger.LogWarning(ex, "A notification could not be put on device {Device}.", device.Id);
                    }
                }
            }

            _context.PushDevices.RemoveRange(gone);
            await _context.SaveChangesAsync(cancellation);

            if (gone.Count > 0)
                _logger.LogInformation("Forgot {Count} device(s) that no longer take notifications.", gone.Count);

            return sent;
        }

        private string Subject()
        {
            if (!string.IsNullOrWhiteSpace(_email.FromAddress))
                return "mailto:" + _email.FromAddress;

            var site = PortalLinks.BaseFor(Brand.Main.Key, _email.PortalBaseUrl);

            return site != null && site.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? site
                : "mailto:no-reply@localhost";
        }
    }
}
