
    using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NLog;
using NLog.Web;

    namespace Bookstore
    {
        public class Program
        {
            public static void Main(string[] args)
            {
                var logger = LogManager.Setup().LoadConfigurationFromAppSettings().GetCurrentClassLogger();
                try
                {
                    var builder = WebApplication.CreateBuilder(args);

                    // Configure NLog
                    builder.Logging.ClearProviders();
                    builder.Host.UseNLog();

                    // Store configuration in static ConfigurationManager
                    ConfigurationManager.Configuration = builder.Configuration;

                    // Add services to the container (formerly ConfigureServices)
                    builder.Services.AddControllersWithViews();

                    // Configure connection strings and settings from Web.config
                    // Connection string: BookstoreDatabaseConnection
                    // AppSettings migrated from Web.config
                    //Added Services

                    var app = builder.Build();

                    // Configure error handling middleware to replace Application_Error
                    app.Use(async (context, next) =>
                    {
                        try
                        {
                            await next();
                        }
                        catch (Exception ex)
                        {
                            var errorLogger = LogManager.GetCurrentClassLogger();
                            errorLogger.Error(ex);
                            throw;
                        }
                    });

                    // Configure the HTTP request pipeline (formerly Configure method)
                    if (app.Environment.IsDevelopment())
                    {
                        app.UseDeveloperExceptionPage();
                    }
                    else
                    {
                        app.UseExceptionHandler("/Home/Error");
                        // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                        app.UseHsts();
                    }

                    app.UseHttpsRedirection();
                    app.UseStaticFiles();

                    //Added Middleware

                    app.UseRouting();

                    app.UseAuthorization();

                    app.MapControllerRoute(
                        name: "default",
                        pattern: "{controller=Home}/{action=Index}/{id?}");

                    app.Run();
                }
                catch (Exception ex)
                {
                    logger.Error(ex, "Stopped program because of exception");
                    throw;
                }
                finally
                {
                    LogManager.Shutdown();
                }
            }
        }

        public class ConfigurationManager
        {
            public static IConfiguration Configuration { get; set; }
        }
    }