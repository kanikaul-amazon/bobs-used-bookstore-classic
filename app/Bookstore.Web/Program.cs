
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
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;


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

                    // Store configuration in static ConfigurationManager
                    ConfigurationManager.Configuration = builder.Configuration;

                    // Add connection strings from Web.config
                    builder.Configuration.GetSection("ConnectionStrings");

                    // Add app settings from Web.config
                    builder.Configuration.GetSection("AppSettings");

                    // Configure NLog
                    builder.Logging.ClearProviders();
                    builder.Host.UseNLog();

                    // Add services to the container (formerly ConfigureServices)
                    builder.Services.AddControllersWithViews();
                    //Added Services

                    var app = builder.Build();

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

                    // Global error handling (from Application_Error)
                    app.UseExceptionHandler(errorApp =>
                    {
                        errorApp.Run(async context =>
                        {
                            var exceptionHandlerPathFeature = context.Features.Get<IExceptionHandlerPathFeature>();
                            var ex = exceptionHandlerPathFeature?.Error;

                            if (ex != null)
                            {
                                var errorLogger = LogManager.GetCurrentClassLogger();
                                errorLogger.Error(ex);
                            }

                            context.Response.StatusCode = 500;
                            await context.Response.WriteAsync("An error occurred.");
                        });
                    });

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