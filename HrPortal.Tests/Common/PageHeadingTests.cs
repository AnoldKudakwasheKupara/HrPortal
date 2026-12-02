using System.Text.RegularExpressions;

namespace HrPortal.Tests.Common
{
    /// <summary>
    /// Screen readers jump to a page's main heading, so the title at the
    /// top of every page is an h1, and card headings under it never skip
    /// a level.
    /// </summary>
    public class PageHeadingTests
    {
        private static readonly string Project = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "HrPortal"));

        private static IEnumerable<string> Views() =>
            Directory.EnumerateFiles(Path.Combine(Project, "Views"), "*.cshtml", SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles(Path.Combine(Project, "Areas"), "*.cshtml", SearchOption.AllDirectories));

        [Fact]
        public void Every_page_title_is_the_main_heading()
        {
            var title = new Regex("class=\"(page-head|page-head-simple|page-head report-head|icon-head[^\"]*)\"");

            var missing = Views()
                .Where(v => title.IsMatch(File.ReadAllText(v)) && !File.ReadAllText(v).Contains("<h1"))
                .Select(v => Path.GetRelativePath(Project, v))
                .ToList();

            Assert.Empty(missing);
        }

        [Fact]
        public void Card_headings_do_not_skip_from_the_title_to_h3()
        {
            var skipping = Views()
                .Select(v => (View: v, Text: File.ReadAllText(v)))
                .Where(v => v.Text.Contains("<h1") && !v.Text.Contains("<h2") && v.Text.Contains("<h3 class=\"panel-head"))
                .Select(v => Path.GetRelativePath(Project, v.View))
                .ToList();

            Assert.Empty(skipping);
        }
    }
}
