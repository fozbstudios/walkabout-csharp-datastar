namespace Walkabout
{
    using Microsoft.AspNetCore.Hosting.Server;
    using Microsoft.AspNetCore.Hosting.Server.Features;
    using Microsoft.AspNetCore.ResponseCompression;
    using Microsoft.Extensions.Logging;
    using StarFederation.Datastar.DependencyInjection;
    using System.Diagnostics;
    using System.IO.Compression;

    public class Program
    {
        public static void Main(string[] args)
        {
            try
            {
                var builder = WebApplication.CreateBuilder(args);

                // Logging to console (important for Docker)
                builder.Logging.ClearProviders();
                builder.Logging.AddConsole();

                // Adds Datastar as a service
                builder.Services.AddDatastar();

                builder.Services.AddMvcCore().AddJsonOptions(jsonOptions =>
                {
                    jsonOptions.JsonSerializerOptions.PropertyNamingPolicy = null;
                });

                builder.Services.AddSingleton<IViewRenderService, ViewRenderService>();
                builder.Services.AddSingleton<ISseChannel, SseChannel>();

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

                // 🔥 Global exception logging middleware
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

                // Debug startup info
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