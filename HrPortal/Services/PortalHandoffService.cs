using System.Security.Cryptography;
using System.Text;
using HrPortal.DbContexts;
using HrPortal.Entities;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Services
{
    /// <summary>
    /// Passes somebody signed in on one portal across to the other
    /// company's portal without a second sign-in. The pass is random,
    /// stored only as a hash, tied to the person and the portal, good
    /// for one use within a minute, and the receiving portal still makes
    /// its usual checks before letting them in.
    /// </summary>
    public class PortalHandoffService
    {
        public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

        private readonly ApplicationDbContext _context;

        public PortalHandoffService(ApplicationDbContext context)
        {
            _context = context;
        }

        public static string Hash(string token) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        /// <summary>
        /// Makes a pass for the person to open <paramref name="path"/> on
        /// the given company's portal. Returns the pass to put in the link.
        /// </summary>
        public async Task<string> CreateAsync(int userId, int companyId, string path)
        {
            var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var now = DateTime.UtcNow;

            _context.PortalHandoffs.Add(new PortalHandoff
            {
                TokenHash = Hash(token),
                UserId = userId,
                CompanyId = companyId,
                ReturnPath = SafePath(path),
                CreatedAt = now,
                ExpiresAt = now.Add(Lifetime)
            });

            // Old passes are of no further use.
            _context.PortalHandoffs.RemoveRange(await _context.PortalHandoffs
                .Where(h => h.ExpiresAt < now.AddDays(-1))
                .Take(100)
                .ToListAsync());

            await _context.SaveChangesAsync();

            return token;
        }

        /// <summary>
        /// Uses up a pass for this company's portal. Null when it is
        /// unknown, used, out of date or meant for the other portal.
        /// </summary>
        public async Task<PortalHandoff?> RedeemAsync(string? token, int companyId)
        {
            if (string.IsNullOrWhiteSpace(token) || token.Length > 100)
                return null;

            var hash = Hash(token);
            var now = DateTime.UtcNow;

            var handoff = await _context.PortalHandoffs
                .FirstOrDefaultAsync(h => h.TokenHash == hash);

            if (handoff == null || handoff.UsedAt != null || handoff.ExpiresAt < now || handoff.CompanyId != companyId)
                return null;

            handoff.UsedAt = now;
            await _context.SaveChangesAsync();

            return handoff;
        }

        /// <summary>Only a path on the same portal, never another site.</summary>
        public static string SafePath(string? path) =>
            !string.IsNullOrEmpty(path) && path.StartsWith('/') && !path.StartsWith("//") && !path.StartsWith("/\\") && path.Length <= 500
                ? path
                : "/";
    }
}
