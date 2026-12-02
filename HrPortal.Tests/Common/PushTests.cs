using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HrPortal.Controllers;
using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Services;
using HrPortal.Services.Push;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HrPortal.Tests.Common
{
    public class PushTests
    {
        private sealed class FakePushService : HttpMessageHandler
        {
            public List<(HttpRequestMessage Request, byte[] Body)> Received { get; } = new();

            public HttpStatusCode Answer { get; set; } = HttpStatusCode.Created;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Received.Add((request, await request.Content!.ReadAsByteArrayAsync(token)));
                return new HttpResponseMessage(Answer);
            }
        }

        private sealed class Factory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;
            public Factory(HttpMessageHandler handler) => _handler = handler;
            public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
        }

        /// <summary>A phone's side of a subscription: its own key pair and secret.</summary>
        private sealed class Phone : IDisposable
        {
            public ECDiffieHellman Key { get; } = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            public byte[] Secret { get; } = RandomNumberGenerator.GetBytes(16);

            public byte[] PublicKey
            {
                get
                {
                    var p = Key.ExportParameters(false);
                    return new byte[] { 0x04 }.Concat(p.Q.X!).Concat(p.Q.Y!).ToArray();
                }
            }

            /// <summary>Decrypts a message the way a browser does (RFC 8291 and RFC 8188).</summary>
            public string Read(byte[] body)
            {
                var salt = body[..16];
                var idLength = body[20];
                var serverKey = body[21..(21 + idLength)];
                var cipher = body[(21 + idLength)..];

                using var server = ECDiffieHellman.Create(new ECParameters
                {
                    Curve = ECCurve.NamedCurves.nistP256,
                    Q = new ECPoint { X = serverKey[1..33], Y = serverKey[33..65] }
                });

                var shared = Key.DeriveRawSecretAgreement(server.PublicKey);
                var info = Encoding.ASCII.GetBytes("WebPush: info\0").Concat(PublicKey).Concat(serverKey).ToArray();
                var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, Secret, info);
                var cek = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
                var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));

                var plain = new byte[cipher.Length - 16];
                using var aes = new AesGcm(cek, 16);
                aes.Decrypt(nonce, cipher[..^16], cipher[^16..], plain);

                var end = Array.LastIndexOf(plain, (byte)2);
                return Encoding.UTF8.GetString(plain, 0, end);
            }

            public void Dispose() => Key.Dispose();
        }

        private static (ApplicationDbContext Db, PushSender Sender, FakePushService Service, Phone Phone) Setup(int deviceCompany = Company.IntellegoId)
        {
            var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

            db.Employees.Add(new Employee { Id = 7, UserId = 70, FirstName = "Rudo", LastName = "Moyo", Email = "r@x.test", EmployeeNumber = "7", IsActive = true });
            db.Notifications.Add(new Notification { EmployeeId = 7, Title = "Older", Message = "Unread", IsRead = false, CreatedAt = DateTime.UtcNow });

            var phone = new Phone();

            db.PushDevices.Add(new PushDevice
            {
                UserId = 70,
                CompanyId = deviceCompany,
                Endpoint = "https://fcm.googleapis.com/fcm/send/test-device",
                P256dh = WebEncoders.Base64UrlEncode(phone.PublicKey),
                Auth = WebEncoders.Base64UrlEncode(phone.Secret),
                CreatedAt = DateTime.UtcNow
            });

            db.SaveChanges();

            var service = new FakePushService();
            var sender = new PushSender(
                db,
                new Factory(service),
                new PushKeys(db),
                Options.Create(new EmailOptions { FromAddress = "no-reply@example.test" }),
                NullLogger<PushSender>.Instance);

            return (db, sender, service, phone);
        }

        [Fact]
        public async Task A_phone_can_read_what_is_sent_and_tell_it_is_from_the_portal()
        {
            var (db, sender, service, phone) = Setup();

            var sent = await sender.SendAsync(new[] { new PushItem(7, "Leave approved", "LR-2026-0001 was approved.", "/MyLeave/Details/1", Company.IntellegoId) });

            Assert.Equal(1, sent);
            var (request, body) = Assert.Single(service.Received);

            Assert.Equal("https://fcm.googleapis.com/fcm/send/test-device", request.RequestUri!.ToString());
            Assert.Equal("aes128gcm", Assert.Single(request.Content!.Headers.ContentEncoding));

            using var message = JsonDocument.Parse(phone.Read(body));
            Assert.Equal("Leave approved", message.RootElement.GetProperty("title").GetString());
            Assert.Equal("/MyLeave/Details/1", message.RootElement.GetProperty("url").GetString());
            Assert.Equal(1, message.RootElement.GetProperty("count").GetInt32());

            var vapid = request.Headers.Authorization!;
            Assert.Equal("vapid", vapid.Scheme);
            var parts = vapid.Parameter!.Split(',').Select(p => p.Trim().Split('=', 2)).ToDictionary(p => p[0], p => p[1]);
            var token = parts["t"].Split('.');
            var stored = await db.AppSettings.SingleAsync(s => s.Key == PushKeys.PublicSetting);

            Assert.Equal(stored.Value, parts["k"]);

            var key = WebEncoders.Base64UrlDecode(parts["k"]);
            using var verifier = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = key[1..33], Y = key[33..65] }
            });

            Assert.True(verifier.VerifyData(
                Encoding.ASCII.GetBytes(token[0] + "." + token[1]),
                WebEncoders.Base64UrlDecode(token[2]),
                HashAlgorithmName.SHA256));

            using var claims = JsonDocument.Parse(WebEncoders.Base64UrlDecode(token[1]));
            Assert.Equal("https://fcm.googleapis.com", claims.RootElement.GetProperty("aud").GetString());
            Assert.Equal("mailto:no-reply@example.test", claims.RootElement.GetProperty("sub").GetString());
        }

        [Fact]
        public async Task The_same_keys_are_used_every_time()
        {
            var (db, _, _, _) = Setup();
            var keys = new PushKeys(db);

            var first = await keys.GetAsync();
            var again = await keys.GetAsync();

            Assert.Equal(first, again);
            Assert.Equal(65, WebEncoders.Base64UrlDecode(first.Public).Length);
            Assert.Equal(32, WebEncoders.Base64UrlDecode(first.Private).Length);
        }

        [Fact]
        public async Task A_device_the_push_service_has_forgotten_is_forgotten_here_too()
        {
            var (db, sender, service, _) = Setup();
            service.Answer = HttpStatusCode.Gone;

            await sender.SendAsync(new[] { new PushItem(7, "Hello", "Test", null, null) });

            Assert.Empty(db.PushDevices);
        }

        [Fact]
        public async Task A_notification_from_the_other_company_still_reaches_somebody_with_one_device()
        {
            var (_, sender, service, _) = Setup(Company.MmcId);

            await sender.SendAsync(new[] { new PushItem(7, "Hello", "Test", null, Company.IntellegoId) });

            Assert.Single(service.Received);
        }

        [Fact]
        public async Task Nobody_without_a_device_is_sent_anything()
        {
            var (_, sender, service, _) = Setup();

            Assert.Equal(0, await sender.SendAsync(new[] { new PushItem(99, "Hello", "Test", null, null) }));
            Assert.Empty(service.Received);
        }

        [Theory]
        [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
        [InlineData("https://web.push.apple.com/QGuQyavXutnMH", true)]
        [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc", true)]
        [InlineData("https://db5p.notify.windows.com/w/?token=abc", true)]
        [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]
        [InlineData("https://localhost/push", false)]
        [InlineData("https://169.254.169.254/latest", false)]
        [InlineData("https://googleapis.com.evil.test/x", false)]
        [InlineData("https://evilgoogleapis.com/x", false)]
        [InlineData("https://fcm.googleapis.com:8443/x", false)]
        [InlineData("https://user@fcm.googleapis.com/x", false)]
        public void Only_the_browsers_push_services_are_accepted(string endpoint, bool accepted) =>
            Assert.Equal(accepted, PushController.IsPushService(endpoint));
    }
}
