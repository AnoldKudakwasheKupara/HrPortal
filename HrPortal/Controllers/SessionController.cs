using HrPortal.Data;
using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Security;
using HrPortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Controllers
{
    /// <summary>
    /// Lets a page that is being read or filled in, but not
    /// submitted, keep its session open, and carries somebody signed in
    /// on the other company's portal across to this one.
    /// </summary>
    public class SessionController : Controller
    {
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult KeepAlive() => NoContent();

        /// <summary>
        /// Arrives from the other company's portal with a one-time pass.
        /// Somebody who works here too is signed in and taken to the page;
        /// anyone else, or a pass that is used or out of date, gets the
        /// usual sign-in page for it.
        /// </summary>
        [HttpGet]
        [AllowAnonymous]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Handoff(
            string? token,
            [FromServices] PortalHandoffService handoffs,
            [FromServices] CompanyService companies,
            [FromServices] ApplicationDbContext context,
            [FromServices] UserManager<ApplicationUser> users,
            [FromServices] SignInManager<ApplicationUser> signIn,
            [FromServices] ILogger<SessionController> logger)
        {
            var handoff = await handoffs.RedeemAsync(token, await companies.CurrentIdAsync());

            if (handoff == null)
                return LocalRedirect("/Identity/Account/Login");

            var path = PortalHandoffService.SafePath(handoff.ReturnPath);
            var login = "/Identity/Account/Login?ReturnUrl=" + Uri.EscapeDataString(path);

            // Already signed in here as the same person: just go there.
            if (User.Identity?.IsAuthenticated == true &&
                users.GetUserId(User) == handoff.UserId.ToString())
                return LocalRedirect(path);

            var user = await users.FindByIdAsync(handoff.UserId.ToString());

            if (user == null || !await signIn.CanSignInAsync(user) || await users.IsLockedOutAsync(user))
                return LocalRedirect(login);

            if (!await users.IsInRoleAsync(user, Roles.Administrator))
            {
                var employeeId = await context.Employees
                    .Where(e => e.UserId == user.Id)
                    .Select(e => (int?)e.Id)
                    .FirstOrDefaultAsync();

                if (employeeId == null || !await companies.WorksHereAsync(employeeId.Value))
                    return LocalRedirect(login);
            }

            await signIn.SignInAsync(user, isPersistent: false, authenticationMethod: "handoff");

            logger.LogInformation(
                "User {UserId} came across from the other company's portal.", user.Id);

            return LocalRedirect(path);
        }
    }
}
