using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Services;
using HrPortal.ViewModels;
using HrPortal.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HrPortal.Controllers
{
    [Authorize]
    public class MyLeaveController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly LeaveWorkflowService _workflow;
        private readonly CurrentUserService _currentUser;
        private readonly IAuthorizationService _authorization;

        private readonly LeaveApplicationPdfService _pdf;

        private readonly LeaveBalanceService _balances;

        public MyLeaveController(
            ApplicationDbContext context,
            LeaveWorkflowService workflow,
            LeaveBalanceService balances,
            CurrentUserService currentUser,
            IAuthorizationService authorization,
            LeaveApplicationPdfService pdf)
        {
            _balances = balances;
            _context = context;
            _workflow = workflow;
            _currentUser = currentUser;
            _authorization = authorization;
            _pdf = pdf;
        }

        public async Task<IActionResult> Index(string? show, int page = 1)
        {
            var employeeId = await _currentUser.GetEmployeeIdAsync();

            if (employeeId == null)
                return View("NoEmployeeRecord");

            var model = new MyLeaveIndexViewModel
            {
                Requests = await _context.LeaveRequests
                    .Include(r => r.LeaveType)
                    .Where(r => r.EmployeeId == employeeId.Value)
                    .OrderByDescending(r => r.SubmittedAt)
                    .ToListAsync(),

                Balances = await _context.LeaveBalances
                    .Include(b => b.LeaveType)
                    .Where(b =>
                        b.EmployeeId == employeeId.Value &&
                        b.Year == DateTime.Today.Year)
                    .OrderBy(b => b.LeaveType.Name)
                    .ToListAsync()
            };

            foreach (var balance in model.Balances.Where(b => b.LeaveType.MonthlyAccrualDays > 0))
            {
                model.Statement.AddRange(
                    await _balances.StatementAsync(employeeId.Value, balance.LeaveTypeId));
            }

            var year = DateTime.Today.Year;

            model.Show = MyLeaveList.Normalise(show);
            model.Page = MyLeaveList.Page(model.Requests, model.Show, page);
            model.InProgress = model.Requests.Count(r => !LeaveWorkflowService.IsFinal(r.Status));
            model.ApprovedThisYear = model.Requests.Count(r =>
                r.Status == LeaveRequestStatus.Approved && r.StartDate.Year == year);
            model.DaysTakenThisYear = MyLeaveList.DaysTaken(model.Requests, year);
            model.NextLeave = MyLeaveList.Next(model.Requests, DateTime.Today);

            return View(model);
        }

        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var request = await LoadAuthorizedRequest(
                id.Value,
                Operations.View);

            if (request == null)
                return NotFound();

            ViewBag.Balance = await _balances.FindBalanceAsync(
                request.EmployeeId,
                request.LeaveTypeId,
                request.StartDate.Year);

            return View(request);
        }


        public async Task<IActionResult> Form(int? id)
        {
            if (id == null)
                return NotFound();

            var request = await LoadAuthorizedRequest(
                id.Value,
                Operations.View);

            if (request == null)
                return NotFound();

            return File(
                await _pdf.RenderAsync(request),
                "application/pdf",
                $"Leave application - {request.RequestNumber}.pdf");
        }
        /// <summary>
        /// What a request would come to while it is being filled in: the
        /// working days, the balance it would leave, anything that would
        /// stop it, and which colleagues in the department are already
        /// away then. Only approved leave is shown, by name alone.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Preview(int leaveTypeId, DateTime? start, DateTime? end, int? id)
        {
            var employee = await _currentUser.GetEmployeeAsync();

            if (employee == null || start == null || end == null || leaveTypeId <= 0)
                return Json(new { ready = false });

            if (Math.Abs((end.Value - start.Value).TotalDays) > 366)
                return Json(new { ready = true, problems = new[] { "Choose dates within a year of each other." } });

            var check = await _workflow.ValidateRequestAsync(employee.Id, leaveTypeId, start.Value, end.Value, id);

            var held = (await _balances.CurrentAsync(employee.Id, DateTime.Today))
                .FirstOrDefault(d => d.Type.Id == leaveTypeId)?.Balance;

            var own = id == null
                ? 0m
                : await _context.LeaveRequests
                    .Where(r => r.Id == id && r.EmployeeId == employee.Id &&
                                (r.Status == LeaveRequestStatus.SupervisorReview ||
                                 r.Status == LeaveRequestStatus.Submitted ||
                                 r.Status == LeaveRequestStatus.HRReview))
                    .Select(r => r.NumberOfDays)
                    .FirstOrDefaultAsync();

            var away = await _context.LeaveRequests
                .AsNoTracking()
                .Where(r =>
                    r.EmployeeId != employee.Id &&
                    r.Employee.DepartmentId == employee.DepartmentId &&
                    r.Employee.IsActive &&
                    r.Status == LeaveRequestStatus.Approved &&
                    r.StartDate <= end.Value &&
                    r.EndDate >= start.Value)
                .Select(r => r.Employee.FirstName + " " + r.Employee.LastName)
                .Distinct()
                .OrderBy(n => n)
                .Take(8)
                .ToListAsync();

            // Public holidays on weekdays inside the dates: they are not
            // counted, and saying so reassures the person applying.
            var holidays = (await _context.PublicHolidays
                    .AsNoTracking()
                    .Where(h => h.Date >= start.Value.Date && h.Date <= end.Value.Date)
                    .OrderBy(h => h.Date)
                    .Select(h => new { h.Date, h.Name })
                    .ToListAsync())
                .Where(h => h.Date.DayOfWeek != DayOfWeek.Saturday && h.Date.DayOfWeek != DayOfWeek.Sunday)
                .Select(h => new { date = h.Date.ToString("ddd d MMM"), name = h.Name })
                .ToList();

            decimal? left = held == null ? null : held.RemainingDays + own;

            return Json(new
            {
                ready = true,
                days = check.NumberOfDays,
                left,
                after = left == null ? (decimal?)null : left - check.NumberOfDays,
                problems = check.Errors.Select(e => e.Message).ToArray(),
                away,
                holidays
            });
        }

        public async Task<IActionResult> Create()
        {
            var employeeId = await _currentUser.GetEmployeeIdAsync();

            if (employeeId == null)
                return View("NoEmployeeRecord");

            await LoadApplicationContext();

            return View(new MyLeaveRequestViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            MyLeaveRequestViewModel model)
        {
            var employeeId = await _currentUser.GetEmployeeIdAsync();

            if (employeeId == null)
                return View("NoEmployeeRecord");

            var validation = await _workflow.ValidateRequestAsync(
                employeeId.Value,
                model.LeaveTypeId,
                model.StartDate,
                model.EndDate,
                null);

            var numberOfDays = validation.NumberOfDays;

            foreach (var error in validation.Errors)
                ModelState.AddModelError(error.Field, error.Message);

            if (!ModelState.IsValid)
            {
                await LoadApplicationContext();
                return View(model);
            }

            var request = new LeaveRequest
            {
                RequestNumber =
                    await _workflow.GenerateRequestNumberAsync(),
                EmployeeId = employeeId.Value,
                LeaveTypeId = model.LeaveTypeId,
                StartDate = model.StartDate,
                EndDate = model.EndDate,
                NumberOfDays = numberOfDays,
                Reason = model.Reason?.Trim(),
                Status = LeaveRequestStatus.Draft,
                SubmittedAt = DateTime.UtcNow
            };

            _context.LeaveRequests.Add(request);

            await _context.SaveChangesAsync();

            await _workflow.SubmitAsync(
                request,
                employeeId.Value,
                model.Reason,
                isResubmission: false);

            TempData["Success"] =
                $"Leave request {request.RequestNumber} sent to " +
                $"{LeaveWorkflowService.WaitingOn(request.Status)} for approval.";

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
                return NotFound();

            var request = await LoadAuthorizedRequest(
                id.Value,
                Operations.Manage);

            if (request == null)
                return NotFound();

            if (!LeaveWorkflowService.IsWithEmployee(request.Status))
            {
                TempData["Error"] =
                    "This request is with the approvers and cannot " +
                    "be changed.";

                return RedirectToAction(
                    nameof(Details),
                    new { id });
            }

            await LoadApplicationContext();

            return View(new MyLeaveRequestViewModel
            {
                Id = request.Id,
                RequestNumber = request.RequestNumber,
                LeaveTypeId = request.LeaveTypeId,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                Reason = request.Reason
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id,
            MyLeaveRequestViewModel model)
        {
            if (id != model.Id)
                return NotFound();

            var employeeId = await _currentUser.GetEmployeeIdAsync();

            if (employeeId == null)
                return View("NoEmployeeRecord");

            var request = await LoadAuthorizedRequest(
                id,
                Operations.Manage);

            if (request == null)
                return NotFound();

            if (!LeaveWorkflowService.IsWithEmployee(request.Status))
            {
                TempData["Error"] =
                    "This request is with the approvers and cannot " +
                    "be changed.";

                return RedirectToAction(nameof(Details), new { id });
            }

            var validation = await _workflow.ValidateRequestAsync(
                employeeId.Value,
                model.LeaveTypeId,
                model.StartDate,
                model.EndDate,
                id);

            var numberOfDays = validation.NumberOfDays;

            foreach (var error in validation.Errors)
                ModelState.AddModelError(error.Field, error.Message);

            if (!ModelState.IsValid)
            {
                await LoadApplicationContext();
                return View(model);
            }

            request.LeaveTypeId = model.LeaveTypeId;
            request.StartDate = model.StartDate;
            request.EndDate = model.EndDate;
            request.NumberOfDays = numberOfDays;
            request.Reason = model.Reason?.Trim();

            await _workflow.SubmitAsync(
                request,
                employeeId.Value,
                model.Reason,
                isResubmission: true);

            TempData["Success"] =
                $"Leave request {request.RequestNumber} sent again to " +
                $"{LeaveWorkflowService.WaitingOn(request.Status)} for approval.";

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id)
        {
            var employeeId = await _currentUser.GetEmployeeIdAsync();

            if (employeeId == null)
                return View("NoEmployeeRecord");

            var request = await LoadAuthorizedRequest(
                id,
                Operations.Manage);

            if (request == null)
                return NotFound();

            if (LeaveWorkflowService.IsFinal(request.Status))
            {
                TempData["Error"] =
                    "This request has already been decided and " +
                    "cannot be cancelled.";

                return RedirectToAction(nameof(Index));
            }

            await _workflow.CancelAsync(
                request,
                employeeId.Value,
                "Cancelled by the employee.");

            TempData["Success"] =
                "Leave request cancelled.";

            return RedirectToAction(nameof(Index));
        }

        private async Task<LeaveRequest?> LoadAuthorizedRequest(
            int id,
            OperationAuthorizationRequirement operation)
        {
            var request = await _context.LeaveRequests
                .Include(r => r.LeaveType)
                .Include(r => r.Employee)
                    .ThenInclude(e => e.Department)
                .Include(r => r.History)
                    .ThenInclude(h => h.ActionedByEmployee)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (request == null)
                return null;

            var result = await _authorization.AuthorizeAsync(
                User,
                request,
                operation);

            return result.Succeeded ? request : null;
        }

        /// <summary>
        /// What the application form shows besides the fields: the
        /// leave types to pick from, who is applying, and their days
        /// taken, accrued and remaining, which the paper form carries
        /// at the foot of the leave type boxes.
        /// </summary>
        private async Task LoadApplicationContext()
        {
            var employee = await _currentUser.GetEmployeeAsync();

            var intern = employee?.EmploymentType == EmploymentType.Intern;

            var leaveTypes = await _context.LeaveTypes
                .Where(l => l.IsActive && !(intern && l.MonthlyAccrualDays > 0))
                .OrderBy(l => l.Name)
                .ToListAsync();

            ViewBag.LeaveTypes =
                new SelectList(
                    leaveTypes,
                    "Id",
                    "Name");

            ViewBag.Applicant = employee;

            ViewBag.LeaveDays = new LeaveDaysPanel(
                "Your leave days",
                employee == null
                    ? new List<LeaveDays>()
                    : await _balances.CurrentAsync(employee.Id, DateTime.Today));
        }
    }
}
