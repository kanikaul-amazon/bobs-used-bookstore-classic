using System;
using Microsoft.AspNetCore.Builder;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Amazon.Rekognition;
using Amazon.S3;
using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;
using Autofac;
using Autofac.Extensions.DependencyInjection;
using Bookstore.Common;
using Bookstore.Data;
using Bookstore.Data.FileServices;
using Bookstore.Data.ImageResizeService;
using Bookstore.Data.ImageValidationServices;
using Bookstore.Data.Repositories;
using Bookstore.Domain;
using Bookstore.Domain.Addresses;
using Bookstore.Domain.Books;
using Bookstore.Domain.Carts;
using Bookstore.Domain.Customers;
using Bookstore.Domain.Offers;
using Bookstore.Domain.Orders;
using Bookstore.Domain.ReferenceData;
using Bookstore.Web.Helpers;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using NLog;
using NLog.AWS.Logger;
using NLog.Config;
using NLog.Targets;
using NLog.Web;

namespace Bookstore.Web;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // ----------------------------------------------------------------
        // 1. CONFIGURATION — Load AWS SSM parameters when running in AWS
        //    (migrated from App_Start/ConfigurationSetup.cs)
        // ----------------------------------------------------------------
        ConfigureAwsParameterStore(builder.Configuration);

        // ----------------------------------------------------------------
        // 2. LOGGING — NLog with AWS CloudWatch or local Debugger target
        //    (migrated from App_Start/LoggingSetup.cs)
        // ----------------------------------------------------------------
        ConfigureNLog(builder.Configuration);
        builder.Logging.ClearProviders();
        builder.Host.UseNLog();

        // ----------------------------------------------------------------
        // 3. AUTOFAC — Replace built-in DI container with Autofac
        //    (migrated from App_Start/DependencyInjectionSetup.cs)
        // ----------------------------------------------------------------
        builder.Host.UseServiceProviderFactory(new AutofacServiceProviderFactory());
        builder.Host.ConfigureContainer<ContainerBuilder>((context, containerBuilder) =>
            RegisterAutofacServices(containerBuilder, builder.Configuration));

        // ----------------------------------------------------------------
        // 4. MVC SERVICES
        //    (migrated from Global.asax.cs — AreaRegistration / FilterConfig)
        // ----------------------------------------------------------------
        builder.Services.AddControllersWithViews(options =>
        {
            // Global HandleError + Authorize filters (migrated from FilterConfig.cs)
            options.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter());
        });

        // Register areas (equivalent of AreaRegistration.RegisterAllAreas())
        // Areas are discovered automatically by AddControllersWithViews in ASP.NET Core.

        // ----------------------------------------------------------------
        // 5. AUTHENTICATION
        //    (migrated from App_Start/AuthenticationSetup.cs)
        // ----------------------------------------------------------------
        ConfigureAuthentication(builder.Services, builder.Configuration);

        // ----------------------------------------------------------------
        // 6. BUILD THE APPLICATION
        // ----------------------------------------------------------------
        var app = builder.Build();

        // ----------------------------------------------------------------
        // 7. MIDDLEWARE PIPELINE
        //    (migrated from Startup.cs Configure() + Global.asax.cs Application_Error)
        // ----------------------------------------------------------------
        if (app.Environment.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }
        else
        {
            // Equivalent of Global.asax Application_Error — logs unhandled exceptions
            app.UseExceptionHandler("/Home/Error");
            app.UseHsts();
        }

        app.UseHttpsRedirection();

        // Serve static files from wwwroot (replaces BundleConfig / Content / Scripts)
        app.UseStaticFiles();

        app.UseRouting();

        app.UseAuthentication();

        // Local authentication middleware — active when not using AWS Cognito
        if (app.Configuration["Services:Authentication"] != "aws")
        {
            app.UseMiddleware<LocalAuthenticationMiddleware>();
        }

        app.UseAuthorization();

        // ----------------------------------------------------------------
        // 8. ROUTING — Default + Admin area route
        //    (migrated from App_Start/RouteConfig.cs)
        // ----------------------------------------------------------------

        // Admin area route
        app.MapControllerRoute(
            name: "areas",
            pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}"
        );

        // Default route — equivalent of:
        //   routes.MapRoute("Default", "{controller}/{action}/{id}",
        //       defaults: { controller="Home", action="Index", id=UrlParameter.Optional },
        //       namespaces: new[]{ "Bookstore.Web.Controllers" })
        app.MapControllerRoute(
            name: "Default",
            pattern: "{controller=Home}/{action=Index}/{id?}"
        );

        app.Run();
    }

    // ====================================================================
    // CONFIGURATION SETUP
    // Migrated from App_Start/ConfigurationSetup.cs — loads AWS SSM params
    // at startup when each service is configured to run in "aws" mode.
    // ====================================================================
    private static void ConfigureAwsParameterStore(IConfiguration configuration)
    {
        var rootPath = "/" + Constants.AppName;
        const string databasePath = "/Database";
        const string authenticationPath = "/Authentication";
        const string fileServicePath = "/Files";

        if (configuration["Services:Database"] == "aws")
        {
            using var client = new AmazonSimpleSystemsManagementClient();
            var request = new GetParameterRequest
            {
                Name = $"{rootPath}{databasePath}/ConnectionStrings/BookstoreDatabaseConnection"
            };
            var response = client.GetParameterAsync(request).Result;
            // Inject retrieved value back into configuration so it is accessible
            // via IConfiguration["ConnectionStrings:BookstoreDatabaseConnection"]
            Environment.SetEnvironmentVariable(
                "ConnectionStrings__BookstoreDatabaseConnection",
                response.Parameter.Value);
        }

        if (configuration["Services:Authentication"] == "aws")
        {
            using var client = new AmazonSimpleSystemsManagementClient();
            var request = new GetParametersByPathRequest
            {
                Path = $"{rootPath}{authenticationPath}/",
                Recursive = true
            };
            var response = client.GetParametersByPathAsync(request).Result;
            foreach (var parameter in response.Parameters)
            {
                // Map /BobsBookstore/Authentication/Cognito/LocalClientId
                // → environment variable Authentication__Cognito__LocalClientId
                var envKey = parameter.Name
                    .Replace($"{rootPath}/", string.Empty)
                    .Replace("/", "__");
                Environment.SetEnvironmentVariable(envKey, parameter.Value);
            }
        }

        if (configuration["Services:FileService"] == "aws")
        {
using var client = new AmazonSimpleSystemsManagementClient();
            var request = new GetParametersByPathRequest
            {
                Path = $"{rootPath}{fileServicePath}/",
                Recursive = true
            };
            var response = client.GetParametersByPathAsync(request).Result;
            foreach (var parameter in response.Parameters)
            {
                var envKey = parameter.Name
                    .Replace($"{rootPath}/", string.Empty)
                    .Replace("/", "__");
                Environment.SetEnvironmentVariable(envKey, parameter.Value);
            }
        }
    }

    // ====================================================================
    // LOGGING SETUP
    // Migrated from App_Start/LoggingSetup.cs — NLog with conditional
    // AWS CloudWatch target or local Debugger target.
    // ====================================================================
    private static void ConfigureNLog(IConfiguration configuration)
    {
        var config = new LoggingConfiguration();

        NLog.Targets.Target loggingTarget;

        if (configuration["Services:LoggingService"] == "aws")
        {
            loggingTarget = new AWSTarget { LogGroup = Constants.AppName };
        }
        else
        {
            loggingTarget = new DebuggerTarget("debugger");
        }

        config.AddTarget("logging", loggingTarget);
        config.LoggingRules.Add(new LoggingRule("*", NLog.LogLevel.Info, loggingTarget));

        LogManager.Configuration = config;
    }

    // ====================================================================
    // AUTOFAC SERVICE REGISTRATIONS
    // Migrated from App_Start/DependencyInjectionSetup.cs — registers all
    // services, repositories, DbContext, and conditional AWS/local services.
    // ====================================================================
    private static void RegisterAutofacServices(
        ContainerBuilder containerBuilder,
        IConfiguration configuration)
    {
        // Domain services
        containerBuilder.RegisterType<BookService>().As<IBookService>();
        containerBuilder.RegisterType<OrderService>().As<IOrderService>();
        containerBuilder.RegisterType<ReferenceDataService>().As<IReferenceDataService>();
        containerBuilder.RegisterType<OfferService>().As<IOfferService>();
        containerBuilder.RegisterType<CustomerService>().As<ICustomerService>();
        containerBuilder.RegisterType<AddressService>().As<IAddressService>();
        containerBuilder.RegisterType<ShoppingCartService>().As<IShoppingCartService>();
        containerBuilder.RegisterType<ImageResizeService>().As<IImageResizeService>();

        // DbContext — InstancePerLifetimeScope replaces OWIN InstancePerRequest
        var connectionString = configuration.GetConnectionString("BookstoreDatabaseConnection");
        containerBuilder
            .RegisterType<ApplicationDbContext>()
            .WithParameter("connectionString", connectionString)
            .InstancePerLifetimeScope();

        // Repositories
        containerBuilder.RegisterType<CustomerRepository>().As<ICustomerRepository>();
        containerBuilder.RegisterType<AddressRepository>().As<IAddressRepository>();
        containerBuilder.RegisterType<BookRepository>().As<IBookRepository>();
        containerBuilder.RegisterType<OfferRepository>().As<IOfferRepository>();
        containerBuilder.RegisterType<ShoppingCartRepository>().As<IShoppingCartRepository>();
        containerBuilder.RegisterType<OrderRepository>().As<IOrderRepository>();
        containerBuilder.RegisterType<ReferenceDataRepository>().As<IReferenceDataRepository>();

        containerBuilder
            .RegisterGeneric(typeof(PaginatedList<>))
            .As(typeof(IPaginatedList<>))
            .InstancePerLifetimeScope();

        // Conditional: File service — AWS S3 or local disk
        if (configuration["Services:FileService"] == "aws")
        {
            containerBuilder.RegisterType<AmazonS3Client>().As<IAmazonS3>();
            containerBuilder.RegisterType<S3FileService>().As<IFileService>();
        }
        else
        {
            // webRootPath resolved at container-build time via IWebHostEnvironment
            containerBuilder
                .Register(ctx =>
                {
                    var env = ctx.Resolve<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>();
                    var webRootPath = System.IO.Path.Combine(env.WebRootPath, "Content");
                    return new LocalFileService(webRootPath);
                })
                .As<IFileService>()
                .SingleInstance();
        }

        // Conditional: Image validation — AWS Rekognition or local pass-through
        if (configuration["Services:ImageValidationService"] == "aws")
        {
            containerBuilder.RegisterType<AmazonRekognitionClient>().As<IAmazonRekognition>();
            containerBuilder.RegisterType<RekognitionImageValidationService>().As<IImageValidationService>();
        }
        else
        {
            containerBuilder.RegisterType<LocalImageValidationService>().As<IImageValidationService>();
        }

        // Local authentication middleware (only registered when not using AWS Cognito)
        if (configuration["Services:Authentication"] != "aws")
        {
            containerBuilder.RegisterType<LocalAuthenticationMiddleware>().AsSelf().InstancePerLifetimeScope();
        }
    }

    // ====================================================================
    // AUTHENTICATION SETUP
    // Migrated from App_Start/AuthenticationSetup.cs — OWIN cookie +
    // OpenIdConnect (Cognito) or local middleware depending on configuration.
    // ====================================================================
    private static void ConfigureAuthentication(
        IServiceCollection services,
        IConfiguration configuration)
    {
        if (configuration["Services:Authentication"] == "aws")
        {
            ConfigureCognitoAuthentication(services, configuration);
        }
        else
        {
            // Local authentication — cookie scheme only; the
            // LocalAuthenticationMiddleware handles sign-in logic.
            services
                .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie(options =>
                {
                    options.LoginPath = "/Authentication/Login";
                });
        }
    }

    private static void ConfigureCognitoAuthentication(
        IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
            })
            .AddCookie()
            .AddOpenIdConnect(options =>
            {
                // ClientId: prefer AppRunner client ID in production; fall back to local.
                options.ClientId =
                    configuration["Authentication:Cognito:AppRunnerClientId"]
                    ?? configuration["Authentication:Cognito:LocalClientId"];

                // Cognito OIDC discovery document endpoint
                options.MetadataAddress =
                    configuration["Authentication:Cognito:MetadataAddress"];

                // Authorization-code flow (equivalent of OpenIdConnectResponseType.Code)
                options.ResponseType = "code";

                options.Scope.Clear();
                options.Scope.Add("openid");
                options.Scope.Add("profile");

                options.SaveTokens = true;
                options.UseTokenLifetime = false;
                options.GetClaimsFromUserInfoEndpoint = true;

                // Preserve Cognito claim-type mappings
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    NameClaimType = "cognito:username",
                    RoleClaimType = "cognito:groups"
                };

                // Redirect-URI handling (migrated from OWIN Notifications delegates)
                options.Events = new OpenIdConnectEvents
                {
                    OnRedirectToIdentityProvider = context =>
                    {
                        // Keep the redirect URI consistent with the incoming request
                        var returnUrl = $"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}";
                        context.ProtocolMessage.RedirectUri = returnUrl;
                        return Task.CompletedTask;
                    },

                    OnAuthorizationCodeReceived = context =>
                    {
                        var returnUrl = $"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}";
                        context.TokenEndpointRequest!.RedirectUri = returnUrl;
                        return Task.CompletedTask;
                    },

                    // After the token is validated, create or update the customer record
                    // (migrated from OWIN SecurityTokenValidated notification)
                    OnTokenValidated = async context =>
                    {
                        var customerService = context.HttpContext
                            .RequestServices
                            .GetRequiredService<ICustomerService>();

                        var identity = (ClaimsIdentity)context.Principal!.Identity!;

                        var sub = identity.FindFirst("sub")?.Value
                            ?? identity.FindFirst(c => c.Type.Contains("nameidentifier"))?.Value
                            ?? string.Empty;

                        var givenName = identity.FindFirst(c => c.Type.Contains("givenname"))?.Value
                            ?? identity.FindFirst("given_name")?.Value
                            ?? string.Empty;

                        var surname = identity.FindFirst(c => c.Type.Contains("surname"))?.Value
                            ?? identity.FindFirst("family_name")?.Value
                            ?? string.Empty;

                        var dto = new CreateOrUpdateCustomerDto(
                            sub,
                            identity.Name ?? string.Empty,
                            givenName,
                            surname);

                        await customerService.CreateOrUpdateCustomerAsync(dto);
                    }
                };
            });
    }
}
