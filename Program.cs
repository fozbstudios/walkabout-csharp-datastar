namespace Walkabout
{
    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Diagnostics;
    using Microsoft.AspNetCore.Hosting.Server;
    using Microsoft.AspNetCore.Hosting.Server.Features;
    using Microsoft.AspNetCore.ResponseCompression;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;
    using StarFederation.Datastar.DependencyInjection;
    using System;
    using System.Diagnostics;
    using System.IO.Compression;

    public class Program
    {
        public static void Main(string[] args)
        {
            // 🔥 Catch truly fatal process-level exceptions
            AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
            {
                Console.WriteLine("=== FATAL DOMAIN EXCEPTION ===");
                Console.WriteLine(e.ExceptionObject?.ToString());
                Console.WriteLine("================================");
            };

            TaskScheduler.UnobservedTaskException += (sender, e) =>
            {
                Console.WriteLine("=== UNOBSERVED TASK EXCEPTION ===");
                Console.WriteLine(e.Exception.ToString());
                Console.WriteLine("=================================");
            };

            try
            {
                var builder = WebApplication.CreateBuilder(args);

                // 🔥 Force console logging
                builder.Logging.ClearProviders();
                builder.Logging.AddConsole();
                builder.Logging.SetMinimumLevel(LogLevel.Trace);
                // Services
                builder.Services.AddDatastar();

                builder.Services.AddMvcCore().AddJsonOptions(jsonOptions =>
                {
                    jsonOptions.JsonSerializerOptions.PropertyNamingPolicy = null;
                });

                builder.Services.AddSingleton<IViewRenderService, ViewRenderService>();
                builder.Services.AddSingleton<ISseChannel, SseChannel>();
                builder.Services.AddSingleton<IBackgroundTaskQueue, BackgroundTaskQueue>();
                builder.Services.AddHostedService<QueueWorker>();

                builder.Services.AddResponseCompression(options =>
                {
                    options.EnableForHttps = true;
                    options.Providers.Add<BrotliCompressionProvider>();
                    options.Providers.Add<GzipCompressionProvider>();
                });

                builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
                {
                    options.Level = CompressionLevel.Fastest;
                });

                builder.Services.AddControllersWithViews();

                var app = builder.Build();

                var logger = app.Services.GetRequiredService<ILogger<Program>>();

                // 🔥 Built-in global exception handler (catches what middleware may miss)
                app.UseExceptionHandler(errorApp =>
                {
                    errorApp.Run(async context =>
                    {
                        var feature = context.Features.Get<IExceptionHandlerPathFeature>();

                        if (feature?.Error != null)
                        {
                            logger.LogError(feature.Error, "GLOBAL EXCEPTION HANDLER");
                            Console.WriteLine("=== GLOBAL EXCEPTION ===");
                            Console.WriteLine(feature.Error.ToString());
                            Console.WriteLine("========================");
                        }

                        context.Response.StatusCode = 500;
                    });
                });

                // 🔥 Your middleware (still useful for visibility)
                app.Use(async (context, next) =>
                {
                    try
                    {
                        await next();
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Unhandled HTTP request exception");

                        Console.WriteLine("=== UNHANDLED REQUEST EXCEPTION ===");
                        Console.WriteLine(ex.ToString());
                        Console.WriteLine("==================================");

                        throw;
                    }
                });

                app.UseRouting();

                app.MapStaticAssets();

                app.MapControllerRoute(
                    name: "default",
                    pattern: "{controller=Home}/{action=Index}/{id?}")
                    .WithStaticAssets();

                app.UseResponseCompression();

                // 🔥 Debug startup info
                Console.WriteLine("=== STARTUP INFO ===");
                string path = Directory.GetCurrentDirectory();
                Console.WriteLine($"Working Directory: {path}");

                foreach (var entry in Directory.GetFileSystemEntries(path))
                {
                    Console.WriteLine(entry);
                }
                Console.WriteLine("====================");

                

                app.Run();
            }
            catch (Exception ex)
            {
                Console.WriteLine("=== FATAL STARTUP ERROR ===");
                Console.WriteLine(ex.ToString());
                Console.WriteLine("===========================");
                throw;
            }
        }
    }
}