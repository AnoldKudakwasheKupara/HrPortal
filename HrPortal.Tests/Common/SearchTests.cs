using System.Security.Claims;
using HrPortal.Controllers;
using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Security;
using HrPortal.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Tests.Common
{
    public class SearchTests
    {
        private sealed class Links : IUrlHelper
        {
            public ActionContext ActionContext { get; } = new();

            public string? Action(UrlActionContext context) =>
                $"/{context.Controller}/{context.Action}";

            public string? Content(string? contentPath) => contentPath;

            public bool IsLocalUrl(string? url) => true;

            public string? Link(string? routeName, object? values) => null;

            public string? RouteUrl(UrlRouteContext routeContext) => null;
        }

        private static ApplicationDbContext Database()
        {
            var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

            var ops = new Department { Id = 1, Name = "Operations", IsActive = true };
            var annual = new LeaveType { Id = 1, Name = "Annual Leave" };

            db.Departments.Add(ops);
            db.LeaveTypes.Add(annual);

            db.Employees.AddRange(
                new Employee { Id = 1, UserId = 10, FirstName = "Rudo", LastName = "Moyo", Email = "rudo@x.test", EmployeeNumber = "1", IsActive = true, Department = ops },
                new Employee { Id = 2, UserId = 20, FirstName = "Tafara", LastName = "Dube", Email = "tafara@x.test", EmployeeNumber = "2", IsActive = true, Department = ops });

            db.LeaveRequests.AddRange(
                new LeaveRequest { Id = 1, RequestNumber = "LR-2026-0001", EmployeeId = 1, LeaveType = annual, StartDate = new DateTime(2026, 12, 7), EndDate = new DateTime(2026, 12, 8), Reason = "Family visit" },
                new LeaveRequest { Id = 2, RequestNumber = "LR-2026-0002", EmployeeId = 2, LeaveType = annual, StartDate = new DateTime(2026, 12, 14), EndDate = new DateTime(2026, 12, 15), Reason = "Medical appointment" });

            db.SaveChanges();

            return db;
        }

        private static async Task<List<SearchHit>> Search(ApplicationDbContext db, int userId, string q, params string[] roles)
        {
            var claims = roles.Select(r => new Claim(ClaimTypes.Role, r))
                .Append(new Claim(ClaimTypes.NameIdentifier, userId.ToString()));
            var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
            var http = new DefaultHttpContext { User = user };

            var controller = new SearchController(db, new CurrentUserService(db, new HttpContextAccessor { HttpContext = http }))
            {
                ControllerContext = new ControllerContext { HttpContext = http },
                Url = new Links()
            };

            var result = Assert.IsType<ViewResult>(await controller.Index(q));

            return Assert.IsType<List<SearchHit>>(result.Model);
        }

        [Fact]
        public async Task A_request_number_finds_only_the_persons_own_request()
        {
            var hits = await Search(Database(), 10, "LR-2026");

            var hit = Assert.Single(hits, h => h.Group == "Your requests");
            Assert.StartsWith("LR-2026-0001", hit.Title);
        }

        [Fact]
        public async Task The_reason_on_someone_elses_request_is_never_searched()
        {
            var hits = await Search(Database(), 10, "medical");

            Assert.DoesNotContain(hits, h => h.Group == "Your requests");
        }

        [Fact]
        public async Task A_colleague_is_found_by_name()
        {
            var hits = await Search(Database(), 10, "tafara");

            var hit = Assert.Single(hits, h => h.Group == "People");
            Assert.Equal("Tafara Dube", hit.Title);
        }

        [Fact]
        public async Task Hr_pages_are_only_offered_to_those_who_can_open_them()
        {
            var staff = await Search(Database(), 10, "employees");
            var hr = await Search(Database(), 10, "employees", Roles.HrOfficer);

            Assert.DoesNotContain(staff, h => h.Group == "Pages" && h.Title == "Employees");
            Assert.Contains(hr, h => h.Group == "Pages" && h.Title == "Employees");
        }

        [Fact]
        public async Task One_letter_searches_nothing()
        {
            Assert.Empty(await Search(Database(), 10, "a"));
        }
    }
}
