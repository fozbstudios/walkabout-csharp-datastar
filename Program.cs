namespace Walkabout
{
    using Microsoft.AspNetCore.Hosting.Server;
    using Microsoft.AspNetCore.Hosting.Server.Features;
    using Microsoft.AspNetCore.ResponseCompression;
    using StarFederation.Datastar.DependencyInjection;
    using System.IO.Compression;
    using System.Net;
    using System.Net.Sockets;

    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Adds Datastar as a service
            builder.Services.AddDatastar();
            builder.Services.AddMvcCore().AddJsonOptions(jsonOptions =>
            {
                jsonOptions.JsonSerializerOptions.PropertyNamingPolicy = null;
            }); ;

            builder.Services.AddSingleton<IViewRenderService, ViewRenderService>();
            builder.Services.AddSingleton<ISseChannel, SseChannel>();
            builder.Services.AddResponseCompression(options =>
            {
                options.EnableForHttps = true;
                options.Providers.Add<BrotliCompressionProvider>();
                options.Providers.Add<GzipCompressionProvider>();
            });

            // Optimize Brotli for speed over size
            builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
            {
                options.Level = CompressionLevel.Fastest;
            });

            // Add services to the container.
            builder.Services.AddControllersWithViews();

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            app.UseRouting();

            //app.UseAuthorization();

            app.MapStaticAssets();
            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}")
                .WithStaticAssets();
            app.UseResponseCompression();
            Console.WriteLine("yo");
            app.Lifetime.ApplicationStarted.Register(() =>
            {
                var server = app.Services.GetRequiredService<IServer>();
                var addresses = server.Features.Get<IServerAddressesFeature>();

                var lanIp = Dns.GetHostAddresses(Dns.GetHostName())
                    .FirstOrDefault(ip =>
                        ip.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(ip));

                if (addresses != null && lanIp != null)
                {
                    foreach (var address in addresses.Addresses)
                    {
                        var uri = new Uri(address);
                        Console.WriteLine($"LAN URL: https://{lanIp}:{uri.Port}");
                    }
                }
            });

            app.Run();
        }
    }
}