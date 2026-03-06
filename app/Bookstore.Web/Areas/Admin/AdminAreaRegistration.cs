using Microsoft.AspNetCore.Mvc;


namespace Bookstore.Web.Areas
{
    // Note: Area registration in ASP.NET Core is handled through endpoint routing in Program.cs or Startup.cs
    // Use: endpoints.MapAreaControllerRoute("Admin_default", "Admin", "{controller=Home}/{action=Index}/{id?}");
    public class AdminAreaRegistration
    {
        public string AreaName
        {
            get
            {
                return "Admin";
            }
        }
    }
}
