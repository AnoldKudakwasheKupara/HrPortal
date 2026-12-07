using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Services;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Tests.Companies
{
    /// <summary>
    /// The one-time pass that carries somebody signed in on one portal
    /// across to the other company's portal.
    /// </summary>
    public class PortalHandoffTests
    {
        private readonly ApplicationDbContext _db = new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

        private PortalHandoffService Service => new(_db);

        [Fact]
        public async Task A_pass_lets_the_person_into_the_portal_it_was_made_for_once()
        {
            var token = await Service.CreateAsync(7, Company.MmcId, "/LeaveApproval/Details/29");

            var first = await Service.RedeemAsync(token, Company.MmcId);
            var second = await Service.RedeemAsync(token, Company.MmcId);

            Assert.NotNull(first);
            Assert.Equal(7, first!.UserId);
            Assert.Equal("/LeaveApproval/Details/29", first.ReturnPath);
            Assert.Null(second);
        }

        [Fact]
        public async Task A_pass_does_not_work_on_the_other_portal()
        {
            var token = await Service.CreateAsync(7, Company.MmcId, "/");

            Assert.Null(await Service.RedeemAsync(token, Company.IntellegoId));
        }

        [Fact]
        public async Task A_pass_runs_out_after_a_minute()
        {
            var token = await Service.CreateAsync(7, Company.MmcId, "/");

            var saved = await _db.PortalHandoffs.SingleAsync();
            saved.ExpiresAt = DateTime.UtcNow.AddSeconds(-1);
            await _db.SaveChangesAsync();

            Assert.Null(await Service.RedeemAsync(token, Company.MmcId));
        }

        [Fact]
        public async Task Only_a_hash_of_the_pass_is_kept()
        {
            var token = await Service.CreateAsync(7, Company.MmcId, "/");

            var saved = await _db.PortalHandoffs.SingleAsync();

            Assert.NotEqual(token, saved.TokenHash);
            Assert.DoesNotContain(token, saved.TokenHash);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("made-up")]
        public async Task An_unknown_pass_lets_nobody_in(string? token)
        {
            await Service.CreateAsync(7, Company.MmcId, "/");

            Assert.Null(await Service.RedeemAsync(token, Company.MmcId));
        }

        [Theory]
        [InlineData("https://elsewhere.example/steal", "/")]
        [InlineData("//elsewhere.example", "/")]
        [InlineData("/\\elsewhere.example", "/")]
        [InlineData("/MyLeave", "/MyLeave")]
        public void A_pass_only_ever_leads_to_a_page_on_the_portal(string path, string expected)
        {
            Assert.Equal(expected, PortalHandoffService.SafePath(path));
        }
    }
}
