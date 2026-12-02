using HrPortal.DbContexts;
using HrPortal.Entities;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace HrPortal.Services
{
    public class AuditService
    {
        private readonly ApplicationDbContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public AuditService(
            ApplicationDbContext context,
            IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        public const string Created = "Created";
        public const string Updated = "Updated";
        public const string Activated = "Activated";
        public const string Deactivated = "Deactivated";
        public const string Deleted = "Deleted";
        public const string RoleChanged = "Role Changed";
        public const string PasswordReset = "Password Reset";
        public const string LeaveSubmitted = "Leave Submitted";
        public const string LeaveApproved = "Leave Approved";
        public const string LeaveRejected = "Leave Rejected";
        public const string LeaveReturned = "Leave Returned";
        public const string LeaveCancelled = "Leave Cancelled";
        public const string TrainingAssigned = "Training Assigned";
        public const string TrainingCompleted = "Training Completed";
        public const string DocumentUploaded = "Document Uploaded";
        public const string ProviderFormSubmitted = "Provider Form Submitted";
        public const string ProviderFormCompleted = "Provider Form Completed";
        public const string ProviderFormReturned = "Provider Form Returned";
        public const string ProviderFormSent = "Provider Form Sent";
        public const string PasskeyAdded = "Passkey Added";
        public const string PasskeyRemoved = "Passkey Removed";
        public const string PersonalDetailsViewed = "Personal Details Viewed";
        public const string BackupDownloaded = "Backup Downloaded";
        public const string VaultOpened = "Vault Opened";
        public const string VaultUnlockFailed = "Vault Unlock Failed";
        public const string VaultPasswordViewed = "Vault Password Viewed";
        public const string LeaveBalancesUploaded = "Leave Balances Uploaded";
        public const string SanctionsUploaded = "Sanctions Document Uploaded";
        public const string SanctionsCompared = "Sanctions Documents Compared";
        public const string SanctionsScreened = "Sanctions Screening Run";
        public const string SanctionsMatterRecorded = "Sanctions Matter Recorded";
        public const string SanctionsNoteAdded = "Sanctions Note Added";
        public const string SanctionsFinalised = "Sanctions Review Finalised";
        public const string SanctionsReportDownloaded = "Sanctions Report Downloaded";
        public const string SanctionsReportVerified = "Sanctions Report Verified";
        public const string SanctionsClientsImported = "Sanctions Clients Imported";

        public async Task LogAsync(
            string action,
            string entityName,
            string? entityId = null,
            string? description = null)
        {
            var entry = new AuditLog
            {
                EmployeeId = await GetCurrentEmployeeId(),
                Action = action,
                EntityName = entityName,
                EntityId = entityId,
                Description = description,
                Timestamp = DateTime.UtcNow,
                IpAddress = GetIpAddress()
            };

            _context.AuditLogs.Add(entry);

            await _context.SaveChangesAsync();
        }

        private async Task<int?> GetCurrentEmployeeId()
        {
            var user = _httpContextAccessor.HttpContext?.User;

            var userIdValue = user?.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(userIdValue, out var userId))
                return null;

            var employee = await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.UserId == userId);

            return employee?.Id;
        }

        private string? GetIpAddress()
        {
            var address = _httpContextAccessor
                .HttpContext?
                .Connection
                .RemoteIpAddress;

            return address?.ToString();
        }
    }
}
