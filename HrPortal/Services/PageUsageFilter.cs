using HrPortal.DbContexts;
using HrPortal.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace HrPortal.Services
{
    /// <summary>
    /// Counts the pages people open, a day at a time, so the next
    /// improvements go where staff actually spend their time. Only the
    /// page and the number are kept: not who, not when in the day.
    /// </summary>
    public class PageUsageFilter : IAsyncResultFilter
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<PageUsageFilter> _logger;

        public PageUsageFilter(ApplicationDbContext context, ILogger<PageUsageFilter> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
        {
            await next();

            var http = context.HttpContext;

            if (!HttpMethods.IsGet(http.Request.Method) ||
                http.User.Identity?.IsAuthenticated != true ||
                http.Response.StatusCode != StatusCodes.Status200OK ||
                context.Result is not (ViewResult or Microsoft.AspNetCore.Mvc.RazorPages.PageResult) ||
                !_context.Database.IsRelational())
            {
                return;
            }

            var page = PageOf(context.RouteData.Values);

            if (page == null)
                return;

            var company = CompanyScope.Current ?? CompanyScope.IdFor(Brand.Main.Key) ?? Company.IntellegoId;
            var day = DateTime.UtcNow.Date;

            try
            {
                await _context.Database.ExecuteSqlInterpolatedAsync($@"
                    INSERT INTO ""PageUsage"" (""Day"", ""CompanyId"", ""Page"", ""Views"")
                    VALUES ({day}, {company}, {page}, 1)
                    ON CONFLICT (""Day"", ""CompanyId"", ""Page"")
                    DO UPDATE SET ""Views"" = ""PageUsage"".""Views"" + 1");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not count a view of {Page}.", page);
            }
        }

        /// <summary>"MyLeave/Create", or the Identity page's path.</summary>
        public static string? PageOf(RouteValueDictionary route)
        {
            if (route["page"] is string razorPage)
                return Trim("Account" + razorPage.Replace("/Account", string.Empty));

            return route["controller"] is string controller && route["action"] is string action
                ? Trim($"{controller}/{action}")
                : null;
        }

        private static string Trim(string page) => page.Length > 120 ? page[..120] : page;
    }
}
