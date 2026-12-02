using HrPortal.Services;
using Microsoft.AspNetCore.Routing;

namespace HrPortal.Tests.Common
{
    public class PageUsageTests
    {
        [Fact]
        public void A_page_is_counted_by_its_controller_and_action_and_nothing_about_the_person()
        {
            var route = new RouteValueDictionary { ["controller"] = "MyLeave", ["action"] = "Details", ["id"] = "42" };

            Assert.Equal("MyLeave/Details", PageUsageFilter.PageOf(route));
        }

        [Fact]
        public void A_sign_in_page_is_counted_by_its_path()
        {
            var route = new RouteValueDictionary { ["page"] = "/Account/Manage/Passkeys", ["area"] = "Identity" };

            Assert.Equal("Account/Manage/Passkeys", PageUsageFilter.PageOf(route));
        }

        [Fact]
        public void Anything_else_is_not_counted() =>
            Assert.Null(PageUsageFilter.PageOf(new RouteValueDictionary()));
    }
}
