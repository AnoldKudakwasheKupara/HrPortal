using HrPortal.Data;
using HrPortal.DbContexts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HrPortal.Tests.Common
{
    public class PasskeySchemaTests
    {
        /// <summary>The model as the portal builds it, with the same Identity schema.</summary>
        private static ApplicationDbContext Context()
        {
            var services = new ServiceCollection();

            services.AddLogging();
            services.AddDbContext<ApplicationDbContext>(o => o.UseNpgsql("Host=unused"));
            services
                .AddIdentityCore<ApplicationUser>(o => o.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
                .AddRoles<IdentityRole<int>>()
                .AddEntityFrameworkStores<ApplicationDbContext>();

            return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<ApplicationDbContext>();
        }

        [Fact]
        public void Passkeys_have_a_table()
        {
            using var db = Context();

            Assert.NotNull(db.Model.FindEntityType(typeof(IdentityUserPasskey<int>)));
        }

        [Theory]
        [InlineData(typeof(IdentityUserToken<int>), "LoginProvider")]
        [InlineData(typeof(IdentityUserToken<int>), "Name")]
        [InlineData(typeof(IdentityUserLogin<int>), "LoginProvider")]
        [InlineData(typeof(IdentityUserLogin<int>), "ProviderKey")]
        [InlineData(typeof(ApplicationUser), "PhoneNumber")]
        public void Existing_sign_in_columns_keep_the_length_they_were_made_with(Type entity, string property)
        {
            using var db = Context();

            Assert.Null(db.Model.FindEntityType(entity)!.FindProperty(property)!.GetMaxLength());
        }
    }
}
