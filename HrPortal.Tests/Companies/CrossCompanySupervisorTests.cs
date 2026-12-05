using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace HrPortal.Tests.Companies
{
    /// <summary>
    /// A supervisor at one company with somebody at the other reporting
    /// to them: they see and decide that person's requests on their own
    /// portal, and their emails link there.
    /// </summary>
    public class CrossCompanySupervisorTests : IDisposable
    {
        private const int Sam = 1;
        private const int Rudo = 2;
        private const int Stranger = 3;
        private const int Tamara = 4;

        private readonly ApplicationDbContext _db;

        public CrossCompanySupervisorTests()
        {
            _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);

            Add(Sam, Company.IntellegoId, supervisor: null);
            Add(Rudo, Company.MmcId, supervisor: Sam);
            Add(Stranger, Company.MmcId, supervisor: null);
            Add(Tamara, Company.IntellegoId, supervisor: null);
            _db.EmployeeCompanies.Add(new EmployeeCompany { EmployeeId = Tamara, CompanyId = Company.MmcId });

            _db.LeaveRequests.AddRange(
                new LeaveRequest { Id = 1, RequestNumber = "LR-1", EmployeeId = Rudo, LeaveTypeId = 1, Status = LeaveRequestStatus.SupervisorReview },
                new LeaveRequest { Id = 2, RequestNumber = "LR-2", EmployeeId = Stranger, LeaveTypeId = 1, Status = LeaveRequestStatus.SupervisorReview });

            _db.SaveChanges();
        }

        public void Dispose()
        {
            CompanyScope.Enter(null);
            CompanyScope.EnterUser(null);
        }

        private void Add(int id, int company, int? supervisor)
        {
            _db.Employees.Add(new Employee
            {
                Id = id,
                UserId = 100 + id,
                EmployeeNumber = $"E{id}",
                FirstName = $"Person{id}",
                LastName = "Test",
                Email = $"e{id}@test.test",
                IsActive = true,
                HomeCompanyId = company,
                SupervisorId = supervisor
            });

            _db.EmployeeCompanies.Add(new EmployeeCompany { EmployeeId = id, CompanyId = company });
        }

        [Fact]
        public void A_supervisor_sees_only_their_own_reports_requests_from_the_other_company()
        {
            CompanyScope.Enter(Company.IntellegoId);
            CompanyScope.EnterUser(100 + Sam);

            var seen = _db.LeaveRequests.Select(r => r.RequestNumber).ToList();

            Assert.Equal(new[] { "LR-1" }, seen);
        }

        [Fact]
        public void Nobody_else_on_the_portal_sees_them()
        {
            CompanyScope.Enter(Company.IntellegoId);
            CompanyScope.EnterUser(100 + Stranger);

            Assert.Empty(_db.LeaveRequests.ToList());
        }

        [Theory]
        [InlineData(Company.MmcId)]
        [InlineData(Company.IntellegoId)]
        public void Somebody_at_both_companies_gets_the_link_of_the_portal_the_request_was_made_on(int portal)
        {
            var services = new ServiceCollection().BuildServiceProvider();
            var notifications = new NotificationService(
                _db,
                services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<NotificationService>.Instance,
                new ApproverDirectory(_db, new CompanyService(_db)));

            CompanyScope.Enter(portal);

            notifications.Notify(Tamara, "Leave request awaiting your approval", "LR-1", "/LeaveApproval/Details/1");

            var saved = _db.ChangeTracker.Entries<Notification>().Single().Entity;

            Assert.Equal(portal, saved.CompanyId);
        }

        [Fact]
        public void A_notification_links_to_a_portal_the_person_can_sign_in_to()
        {
            var services = new ServiceCollection().BuildServiceProvider();
            var notifications = new NotificationService(
                _db,
                services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<NotificationService>.Instance,
                new ApproverDirectory(_db, new CompanyService(_db)));

            // Rudo applies on the MMC portal; Sam works only at Intellego.
            CompanyScope.Enter(Company.MmcId);

            notifications.Notify(Sam, "Leave request awaiting your approval", "LR-1", "/LeaveApproval/Details/1");
            notifications.Notify(Rudo, "Sent", "LR-1", "/MyLeave/Details/1");

            var saved = _db.ChangeTracker.Entries<Notification>().Select(e => e.Entity).ToList();

            Assert.Equal(Company.IntellegoId, saved.Single(n => n.EmployeeId == Sam).CompanyId);
            Assert.Equal(Company.MmcId, saved.Single(n => n.EmployeeId == Rudo).CompanyId);
        }
    }
}
