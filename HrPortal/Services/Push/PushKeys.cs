using System.Security.Cryptography;
using HrPortal.DbContexts;
using HrPortal.Entities;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Services.Push
{
    /// <summary>
    /// The key pair that tells phones a notification really comes from
    /// this portal. It is made the first time it is needed and kept in
    /// the database, so both companies' portals use the same one and
    /// nobody has to copy it into the hosting settings.
    /// </summary>
    public class PushKeys
    {
        public const string PublicSetting = "Push.VapidPublicKey";
        public const string PrivateSetting = "Push.VapidPrivateKey";

        private readonly ApplicationDbContext _context;

        public PushKeys(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<(string Public, string Private)> GetAsync()
        {
            var found = await ReadAsync();

            if (found != null)
                return found.Value;

            var made = Make();

            _context.AppSettings.Add(new AppSetting { Key = PublicSetting, Value = made.Public, UpdatedAt = DateTime.UtcNow, UpdatedBy = "Portal" });
            _context.AppSettings.Add(new AppSetting { Key = PrivateSetting, Value = made.Private, UpdatedAt = DateTime.UtcNow, UpdatedBy = "Portal" });

            try
            {
                await _context.SaveChangesAsync();
                return made;
            }
            catch (DbUpdateException)
            {
                _context.ChangeTracker.Clear();
                return await ReadAsync() ?? throw new InvalidOperationException("The push keys could not be stored.");
            }
        }

        /// <summary>A new P-256 key pair, written the way browsers and push services expect.</summary>
        public static (string Public, string Private) Make()
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var p = key.ExportParameters(includePrivateParameters: true);

            var point = new byte[65];
            point[0] = 0x04;
            p.Q.X!.CopyTo(point, 1);
            p.Q.Y!.CopyTo(point, 33);

            return (WebEncoders.Base64UrlEncode(point), WebEncoders.Base64UrlEncode(p.D!));
        }

        private async Task<(string Public, string Private)?> ReadAsync()
        {
            var settings = await _context.AppSettings
                .AsNoTracking()
                .Where(s => s.Key == PublicSetting || s.Key == PrivateSetting)
                .ToDictionaryAsync(s => s.Key, s => s.Value);

            return settings.TryGetValue(PublicSetting, out var pub) && !string.IsNullOrEmpty(pub) &&
                   settings.TryGetValue(PrivateSetting, out var priv) && !string.IsNullOrEmpty(priv)
                ? (pub, priv)
                : null;
        }
    }
}
