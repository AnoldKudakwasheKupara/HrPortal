namespace HrPortal.Entities
{
    /// <summary>
    /// A one-time pass that carries somebody already signed in on one
    /// company's portal across to the other company's portal, so a link
    /// between them does not ask for the password again. Only a hash of
    /// the pass is kept; it lasts a minute and works once.
    /// </summary>
    public class PortalHandoff
    {
        public int Id { get; set; }

        public string TokenHash { get; set; } = string.Empty;

        public int UserId { get; set; }

        /// <summary>The company whose portal the pass is for.</summary>
        public int CompanyId { get; set; }

        /// <summary>The page to open there, a path on that portal.</summary>
        public string ReturnPath { get; set; } = "/";

        public DateTime CreatedAt { get; set; }

        public DateTime ExpiresAt { get; set; }

        public DateTime? UsedAt { get; set; }
    }
}
