using System.Text.Json;
using HrPortal.Services;

namespace HrPortal.Tests.Branding
{
    public class AppManifestTests
    {
        private static readonly string Project = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "HrPortal"));

        private static JsonElement Of(Brand brand) =>
            JsonSerializer.SerializeToElement(AppManifest.For(brand));

        private static Brand Mmc() => new()
        {
            Key = "mmc",
            PortalName = "My MMC",
            ShortName = "MMC Capital",
            Colors = new BrandColors { Primary = "#102147" }
        };

        [Fact]
        public void Each_company_installs_under_its_own_name_colour_and_icons()
        {
            var mmc = Of(Mmc());

            Assert.Equal("My MMC", mmc.GetProperty("name").GetString());
            Assert.Equal("#102147", mmc.GetProperty("theme_color").GetString());
            Assert.All(mmc.GetProperty("icons").EnumerateArray(), icon =>
                Assert.StartsWith("/brands/mmc/", icon.GetProperty("src").GetString()));

            var intellego = Of(new Brand());

            Assert.Equal("My Intellego", intellego.GetProperty("name").GetString());
            Assert.All(intellego.GetProperty("icons").EnumerateArray(), icon =>
                Assert.StartsWith("/brands/intellego/", icon.GetProperty("src").GetString()));
        }

        [Fact]
        public void It_opens_full_screen_at_the_dashboard_with_the_icons_phones_ask_for()
        {
            var manifest = Of(new Brand());

            Assert.Equal("standalone", manifest.GetProperty("display").GetString());
            Assert.Equal("/?source=app", manifest.GetProperty("start_url").GetString());

            var icons = manifest.GetProperty("icons").EnumerateArray().ToList();

            Assert.Contains(icons, i => i.GetProperty("sizes").GetString() == "192x192");
            Assert.Contains(icons, i => i.GetProperty("sizes").GetString() == "512x512");
            Assert.Contains(icons, i => i.GetProperty("purpose").GetString() == "maskable");
        }

        [Theory]
        [InlineData("?source=app", true)]
        [InlineData("", false)]
        public async Task The_app_opens_on_the_sign_in_form_and_the_website_on_the_introduction(string query, bool signIn)
        {
            var home = new HrPortal.Controllers.HomeController(null!, null!, null!)
            {
                ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext
                {
                    HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext
                    {
                        Request = { QueryString = new Microsoft.AspNetCore.Http.QueryString(query) }
                    }
                }
            };

            var result = await home.Index();

            if (signIn)
                Assert.Equal("/Identity/Account/Login", Assert.IsType<Microsoft.AspNetCore.Mvc.LocalRedirectResult>(result).Url);
            else
                Assert.Equal("Landing", Assert.IsType<Microsoft.AspNetCore.Mvc.ViewResult>(result).ViewName);
        }

        [Theory]
        [InlineData("intellego")]
        [InlineData("mmc")]
        public void The_icons_named_are_there_and_the_size_they_say(string key)
        {
            var brand = key == "mmc" ? Mmc() : new Brand();

            foreach (var icon in Of(brand).GetProperty("icons").EnumerateArray())
            {
                var file = Path.Combine(Project, "wwwroot", icon.GetProperty("src").GetString()!.TrimStart('/'));
                var bytes = File.ReadAllBytes(file);
                var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16));

                Assert.Equal(icon.GetProperty("sizes").GetString(), $"{width}x{width}");
            }
        }

        [Fact]
        public void The_offline_helper_keeps_nothing_but_the_offline_page()
        {
            var worker = File.ReadAllText(Path.Combine(Project, "wwwroot", "sw.js"));

            Assert.Contains("\"/offline\"", worker);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(worker, @"cache\.add\("));
            Assert.DoesNotContain("cache.put", worker);
            Assert.DoesNotContain("addAll", worker);
        }
    }
}
