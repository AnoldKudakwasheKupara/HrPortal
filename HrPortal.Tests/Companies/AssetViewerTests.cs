using System.Security.Claims;
using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Security;
using HrPortal.Services;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Tests.Companies
{
    /// <summary>
    /// An asset viewer sees their company's share of the register and
    /// its maintenance and IT activity; the administrator sees it all.
    /// </summary>
    public class AssetViewerTests : IDisposable
    {
        private const int Intellego = Company.IntellegoId;
        private const int Mmc = Company.MmcId;

        private readonly ApplicationDbContext _db = new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

        public AssetViewerTests()
        {
            // 1 works at Intellego, 2 at MMC, 3 at both.
            _db.EmployeeCompanies.AddRange(
                new EmployeeCompany { EmployeeId = 1, CompanyId = Intellego },
                new EmployeeCompany { EmployeeId = 2, CompanyId = Mmc },
                new EmployeeCompany { EmployeeId = 3, CompanyId = Intellego },
                new EmployeeCompany { EmployeeId = 3, CompanyId = Mmc });

            _db.Assets.AddRange(
                new Asset { Id = 10, DeviceModel = "Held at Intellego", AssignedToEmployeeId = 1 },
                new Asset { Id = 11, DeviceModel = "Held at MMC", AssignedToEmployeeId = 2 },
                new Asset { Id = 12, DeviceModel = "Held by both", AssignedToEmployeeId = 3 },
                new Asset { Id = 13, DeviceModel = "Spare Intellego", Company = "Intellego IC" },
                new Asset { Id = 14, DeviceModel = "Spare MMC", Company = "MMC Capital" },
                new Asset { Id = 15, DeviceModel = "Spare unknown" });

            _db.AssetMaintenances.AddRange(
                new AssetMaintenance { Id = 20, AssetId = 10 },
                new AssetMaintenance { Id = 21, AssetId = 11 });

            _db.ItActivities.AddRange(
                new ItActivity { Id = 30, Summary = "Intellego person", RaisedByEmployeeId = 1 },
                new ItActivity { Id = 31, Summary = "MMC person", RaisedByEmployeeId = 2 },
                new ItActivity { Id = 32, Summary = "About an Intellego spare", RaisedByOther = "Visitor", AssetId = 13 },
                new ItActivity { Id = 33, Summary = "Nobody", RaisedByOther = "Visitor" });

            _db.SaveChanges();

            CompanyScope.Enter(Intellego);
        }

        public void Dispose() => CompanyScope.Enter(null);

        private static ClaimsPrincipal As(string role) =>
            new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, role) }, "test"));

        [Fact]
        public void An_asset_viewer_sees_the_machines_of_people_who_work_here_and_this_companys_spares()
        {
            var seen = AssetScope.Assets(_db, As(Roles.AssetViewer)).Select(a => a.Id).OrderBy(i => i).ToList();

            Assert.Equal(new[] { 10, 12, 13 }, seen);
        }

        [Fact]
        public void An_asset_viewer_sees_only_the_maintenance_of_those_machines()
        {
            var seen = AssetScope.Maintenance(_db, As(Roles.AssetViewer)).Select(m => m.Id).ToList();

            Assert.Equal(new[] { 20 }, seen);
        }

        [Fact]
        public void An_asset_viewer_sees_IT_activity_raised_by_staff_here_or_about_those_machines()
        {
            var seen = AssetScope.Activities(_db, As(Roles.AssetViewer)).Select(a => a.Id).OrderBy(i => i).ToList();

            Assert.Equal(new[] { 30, 32 }, seen);
        }

        [Fact]
        public void The_administrator_still_sees_everything_and_is_the_only_one_who_changes_it()
        {
            Assert.Equal(6, AssetScope.Assets(_db, As(Roles.Administrator)).Count());
            Assert.Equal(4, AssetScope.Activities(_db, As(Roles.Administrator)).Count());
            Assert.True(AssetScope.CanChange(As(Roles.Administrator)));
            Assert.False(AssetScope.CanChange(As(Roles.AssetViewer)));
        }
    }
}
