using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using UpdateLocalTime.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UpdateLocalTime.Data;
using System.Data;

namespace UpdateLocalTime
{
    public class Program
    {
        static async Task Main(string[] args)
        {
            // Configure Serilog first
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.Console()
                .WriteTo.File("logs/migration-.txt",
                    rollingInterval: RollingInterval.Day,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
                .CreateLogger();

            try
            {
                Log.Information("Starting Location Database Migration");

                var host = CreateHostBuilder(args).Build();

                using (var scope = host.Services.CreateScope())
                {
                    var migrationService = scope.ServiceProvider.GetRequiredService<DatabaseMigrationService>();
                    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

                    logger.LogInformation("Beginning migration to add LocalTime column...");

                    try
                    {
                        await migrationService.AddLocalTimeColumnAsync();
                        logger.LogInformation("Migration completed successfully!");
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Migration failed!");
                        throw;
                    }
                }

                Log.Information("Migration process finished. Press any key to exit.");
                Console.ReadKey();
            }
            catch (Exception ex)
            {
                Log.Fatal(ex, "Application failed to start properly");
                Console.ReadKey();
            }
            finally
            {
                Log.CloseAndFlush();
            }
        }

        static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .ConfigureAppConfiguration((hostingContext, config) =>
                {
                    config.SetBasePath(Directory.GetCurrentDirectory());
                    config.AddJsonFile("appsettings.json", optional: false, reloadOnChange: true);
                    config.AddJsonFile($"appsettings.{hostingContext.HostingEnvironment.EnvironmentName}.json", optional: true);
                    config.AddEnvironmentVariables();
                })
                .ConfigureServices((context, services) =>
                {
                    // Register your existing services
                    services.AddSingleton<IDbConnectionFactory, SqlConnectionFactory>();
                    services.AddScoped<IDbConnection>(sp =>
                        sp.GetRequiredService<IDbConnectionFactory>().CreateConnection());

                    // Register the migration service
                    services.AddScoped<DatabaseMigrationService>();

                    // Register other services if needed
                    //services.AddScoped<ILocationRepository, LocationRepository>();
                    //services.AddScoped<IDataAccess, DataAccess>();
                })
                .UseSerilog() // Use Serilog for logging
                .UseConsoleLifetime();
    }
}
