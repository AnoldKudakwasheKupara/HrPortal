using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Services;
using HrPortal.Services.Push;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Controllers
{
    /// <summary>
    /// Turns notifications on and off for the phone or computer asking.
    /// The address a device gives is where the portal will send to, so
    /// only the browsers' own push services are accepted.
    /// </summary>
    [Authorize]
    public class PushController : Controller
    {
        public const int MaxDevicesEach = 10;

        private static readonly string[] PushServices =
        {
            ".googleapis.com",
            ".push.apple.com",
            ".push.services.mozilla.com",
            ".notify.windows.com"
        };

        private readonly ApplicationDbContext _context;
        private readonly PushKeys _keys;
        private readonly CurrentUserService _currentUser;

        public PushController(ApplicationDbContext context, PushKeys keys, CurrentUserService currentUser)
        {
            _context = context;
            _keys = keys;
            _currentUser = currentUser;
        }

        public sealed class DeviceKeys
        {
            public string? P256dh { get; set; }
            public string? Auth { get; set; }
        }

        public sealed class Device
        {
            public string? Endpoint { get; set; }
            public DeviceKeys? Keys { get; set; }
        }

        [HttpGet]
        public async Task<IActionResult> Key()
        {
            Response.Headers.CacheControl = "no-store";
            return Content((await _keys.GetAsync()).Public, "text/plain");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Subscribe([FromBody] Device? device)
        {
            var userId = _currentUser.GetUserId();

            if (userId == null)
                return Forbid();

            if (device?.Endpoint == null || device.Keys?.P256dh == null || device.Keys.Auth == null ||
                !IsPushService(device.Endpoint) || !IsKey(device.Keys.P256dh, 65) || !IsKey(device.Keys.Auth, 16))
            {
                return BadRequest();
            }

            var existing = await _context.PushDevices.FirstOrDefaultAsync(d => d.Endpoint == device.Endpoint);
            var company = CompanyScope.Current ?? CompanyScope.IdFor(Brand.Main.Key) ?? Company.IntellegoId;

            if (existing == null)
            {
                existing = new PushDevice { Endpoint = device.Endpoint, CreatedAt = DateTime.UtcNow };
                _context.PushDevices.Add(existing);
            }

            existing.UserId = userId.Value;
            existing.CompanyId = company;
            existing.P256dh = device.Keys.P256dh;
            existing.Auth = device.Keys.Auth;
            existing.UserAgent = Truncate(Request.Headers.UserAgent.ToString(), 300);

            await _context.SaveChangesAsync();

            var extra = await _context.PushDevices
                .Where(d => d.UserId == userId.Value)
                .OrderByDescending(d => d.CreatedAt)
                .Skip(MaxDevicesEach)
                .ToListAsync();

            if (extra.Count > 0)
            {
                _context.PushDevices.RemoveRange(extra);
                await _context.SaveChangesAsync();
            }

            return NoContent();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Unsubscribe([FromBody] Device? device)
        {
            var userId = _currentUser.GetUserId();

            if (userId == null || device?.Endpoint == null)
                return BadRequest();

            var mine = await _context.PushDevices
                .Where(d => d.Endpoint == device.Endpoint && d.UserId == userId.Value)
                .ToListAsync();

            _context.PushDevices.RemoveRange(mine);
            await _context.SaveChangesAsync();

            return NoContent();
        }

        public static bool IsPushService(string endpoint) =>
            endpoint.Length <= 2000 &&
            Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps &&
            uri.IsDefaultPort &&
            string.IsNullOrEmpty(uri.UserInfo) &&
            PushServices.Any(s => ("." + uri.Host).EndsWith(s, StringComparison.OrdinalIgnoreCase));

        private static bool IsKey(string value, int bytes)
        {
            if (value.Length > 200)
                return false;

            try
            {
                var decoded = WebEncoders.Base64UrlDecode(value);
                return decoded.Length == bytes && (bytes != 65 || decoded[0] == 0x04);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private static string? Truncate(string? text, int max) =>
            string.IsNullOrEmpty(text) ? null : text.Length > max ? text[..max] : text;
    }
}
