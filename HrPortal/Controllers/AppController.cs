using HrPortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrPortal.Controllers
{
    /// <summary>
    /// What lets the portal be installed on a phone: the description
    /// the phone reads, and the page shown when there is no signal.
    /// Both are open to anybody, because a phone asks for them before
    /// anyone has signed in, and neither says anything about a person.
    /// </summary>
    [AllowAnonymous]
    public class AppController : Controller
    {
        private readonly IWebHostEnvironment _environment;

        public AppController(IWebHostEnvironment environment)
        {
            _environment = environment;
        }

        [HttpGet("/manifest.webmanifest")]
        public IActionResult Manifest()
        {
            Response.Headers.CacheControl = "public, max-age=3600";
            Response.Headers.Vary = "Host";

            return new JsonResult(AppManifest.For(Brand.Current))
            {
                ContentType = "application/manifest+json"
            };
        }

        /// <summary>The company's app icon, for notifications, which cannot tell which company they are for.</summary>
        [HttpGet("/app-icon.png")]
        public IActionResult Icon()
        {
            var path = Path.Combine(_environment.WebRootPath ?? string.Empty, "brands", Brand.Current.Key, "app-192.png");

            if (!System.IO.File.Exists(path))
                return NotFound();

            Response.Headers.CacheControl = "public, max-age=86400";
            Response.Headers.Vary = "Host";

            return PhysicalFile(path, "image/png");
        }

        /// <summary>
        /// Kept by the phone when the app is installed and shown in place
        /// of a page that cannot be reached. It carries its own icon and
        /// styles, since nothing else can be fetched at that point.
        /// </summary>
        [HttpGet("/offline")]
        public IActionResult Offline()
        {
            var icon = Path.Combine(
                _environment.WebRootPath ?? string.Empty, "brands", Brand.Current.Key, "app-192.png");

            ViewBag.Icon = System.IO.File.Exists(icon)
                ? "data:image/png;base64," + Convert.ToBase64String(System.IO.File.ReadAllBytes(icon))
                : null;

            return View();
        }
    }
}
