namespace HrPortal.Entities
{
    /// <summary>
    /// Something a member of staff told the portal's keepers: a problem
    /// they hit or an idea, with the page they were on.
    /// </summary>
    public class Feedback
    {
        public int Id { get; set; }

        public int? EmployeeId { get; set; }

        public int CompanyId { get; set; }

        public string Page { get; set; } = string.Empty;

        public string Message { get; set; } = string.Empty;

        public bool IsIdea { get; set; }

        public string? Device { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime? ResolvedAt { get; set; }

        public Employee? Employee { get; set; }
    }

    /// <summary>
    /// How often a page was opened on a day, on one company's portal.
    /// Only the count is kept, never who opened it.
    /// </summary>
    public class PageUsage
    {
        public int Id { get; set; }

        public DateTime Day { get; set; }

        public int CompanyId { get; set; }

        public string Page { get; set; } = string.Empty;

        public int Views { get; set; }
    }
}
