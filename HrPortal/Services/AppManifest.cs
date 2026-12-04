namespace HrPortal.Services
{
    /// <summary>
    /// What a phone needs to install a company's portal as an app: its
    /// name, colours and icons. Each company's portal describes itself,
    /// so the MMC portal installs as My MMC with MMC's icon.
    /// </summary>
    public static class AppManifest
    {
        public static readonly string[] Icons =
        {
            "app-180.png",
            "app-192.png",
            "app-512.png",
            "app-maskable-512.png"
        };

        public static object For(Brand brand) => new
        {
            id = "/",
            name = brand.PortalName,
            short_name = brand.PortalName,
            description = $"The {brand.ShortName} staff portal: leave, loans, courses, forms and notifications.",
            start_url = "/?source=app",
            scope = "/",
            display = "standalone",
            orientation = "portrait",
            background_color = "#ffffff",
            theme_color = brand.Colors.Primary,
            icons = new object[]
            {
                Icon(brand, "app-192.png", "192x192", "any"),
                Icon(brand, "app-512.png", "512x512", "any"),
                Icon(brand, "app-maskable-512.png", "512x512", "maskable")
            }
        };

        private static object Icon(Brand brand, string file, string sizes, string purpose) => new
        {
            src = $"/brands/{brand.Key}/{file}",
            sizes,
            type = "image/png",
            purpose
        };
    }
}
