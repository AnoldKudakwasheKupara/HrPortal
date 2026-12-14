using System.Security.Claims;
using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Services;

namespace HrPortal.Security
{
    /// <summary>
    /// What an asset viewer sees. The administrator sees the whole
    /// register; an asset viewer sees only this company's share of it:
    /// machines held by people who work here, and unassigned machines
    /// whose Company says this company, with their maintenance and the
    /// IT activity raised by staff here or about those machines.
    /// </summary>
    public static class AssetScope
    {
        public const string Readers = Roles.Administrator + "," + Roles.AssetViewer;

        public static bool CanChange(ClaimsPrincipal user) =>
            user.IsInRole(Roles.Administrator);

        public static IQueryable<Asset> Assets(ApplicationDbContext db, ClaimsPrincipal user)
        {
            if (CanChange(user) || db.CompanyFilter is not int here)
                return db.Assets;

            var name = Brand.Current.ShortName.ToLower();

            return db.Assets.Where(a =>
                a.AssignedToEmployeeId != null
                    ? db.EmployeeCompanies.Any(m => m.EmployeeId == a.AssignedToEmployeeId && m.CompanyId == here)
                    : a.Company != null && a.Company.ToLower().Contains(name));
        }

        public static IQueryable<AssetMaintenance> Maintenance(ApplicationDbContext db, ClaimsPrincipal user)
        {
            if (CanChange(user) || db.CompanyFilter == null)
                return db.AssetMaintenances;

            var assets = Assets(db, user).Select(a => a.Id);

            return db.AssetMaintenances.Where(m => assets.Contains(m.AssetId));
        }

        public static IQueryable<ItActivity> Activities(ApplicationDbContext db, ClaimsPrincipal user)
        {
            if (CanChange(user) || db.CompanyFilter is not int here)
                return db.ItActivities;

            var assets = Assets(db, user).Select(a => a.Id);

            return db.ItActivities.Where(a =>
                (a.RaisedByEmployeeId != null &&
                 db.EmployeeCompanies.Any(m => m.EmployeeId == a.RaisedByEmployeeId && m.CompanyId == here)) ||
                (a.AssetId != null && assets.Contains(a.AssetId.Value)));
        }
    }
}
