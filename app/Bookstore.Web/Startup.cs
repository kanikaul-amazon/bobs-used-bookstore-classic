using Microsoft.AspNetCore.Owin;

using Microsoft.AspNetCore.Builder;

namespace Bookstore.Web
{
    public class Startup
    {
        public void Configure(IApplicationBuilder app)
        {
// LoggingSetup.ConfigureLogging(); // TODO: Configure NLog in Program.cs using NLog.Web.AspNetCore

            // Configuration is now handled in Program.cs through IConfiguration dependency injection
// DependencyInjection is now configured in Program.cs using builder.Services
// TODO: Configure Authentication in Program.cs using builder.Services.AddAuthentication() and app.UseAuthentication()
        }
    }
}
