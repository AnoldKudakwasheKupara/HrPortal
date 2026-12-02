namespace HrPortal.Entities
{
    /// <summary>
    /// A phone or computer that asked for notifications, for one person
    /// on one company's portal. The address and keys come from the
    /// phone's own push service; nothing is sent to it but the
    /// portal's notifications, encrypted for that device alone.
    /// </summary>
    public class PushDevice
    {
        public int Id { get; set; }

        public int UserId { get; set; }

        public int CompanyId { get; set; }

        public string Endpoint { get; set; } = string.Empty;

        public string P256dh { get; set; } = string.Empty;

        public string Auth { get; set; } = string.Empty;

        public string? UserAgent { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime? LastSentAt { get; set; }
    }
}
