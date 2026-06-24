using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Pallas.Services;
using Pallas;
using Serilog;
using Serilog.Formatting.Compact;

Log.Logger = new LoggerConfiguration()
    .Enrich.FromLogContext()
    .WriteTo.Console(new RenderedCompactJsonFormatter())
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((context, services, loggerConfiguration) => loggerConfiguration
        .Enrich.FromLogContext()
        .WriteTo.Console(new RenderedCompactJsonFormatter()));

    builder.Services.Configure<DiagnosticsOptions>(
        builder.Configuration.GetSection("Diagnostics"));

    // Apply a small fixed-window limit to diagnostics endpoints.
    builder.Services.AddRateLimiter(options =>
    {
        options.AddFixedWindowLimiter(policyName: "AntiSpamPolicy", fixedOptions =>
        {
            fixedOptions.PermitLimit = 10;
            fixedOptions.Window = TimeSpan.FromSeconds(60);
            fixedOptions.QueueLimit = 2;
            fixedOptions.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        });

        options.OnRejected = async (context, token) =>
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            await context.HttpContext.Response.WriteAsync("Rate limit exceeded. Please slow down requests.", token);
        };
    });


    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseSqlite("Data Source=Pallas.db"));

    builder.Services.AddSingleton<IEnergyCalculator, EnergyCalculator>();
    builder.Services.AddSingleton<NetworkSecurityService>();

    bool lanDemoEnabled = builder.Configuration.GetValue<bool>("Cors:LanDemoEnabled");
    bool runningInContainer = builder.Configuration.GetValue<bool>("DOTNET_RUNNING_IN_CONTAINER");
    string[] allowedOrigins = builder.Configuration
        .GetSection("Cors:AllowedOrigins")
        .Get<string[]>() ?? [];

    // Secure local default with container-aware binding for Docker port publishing.
    builder.WebHost.ConfigureKestrel(options =>
    {
        if (lanDemoEnabled || runningInContainer)
        {
            options.ListenAnyIP(5085);
        }
        else
        {
            options.ListenLocalhost(5085);
        }
    });

    if (lanDemoEnabled && allowedOrigins.Length > 0)
    {
        builder.Services.AddCors(options => options.AddPolicy("LanDemo", p => p
            .WithOrigins(allowedOrigins)
            .AllowAnyMethod()
            .AllowAnyHeader()));
    }


    var app = builder.Build();

    app.UseSerilogRequestLogging();

    app.UseDefaultFiles();
    app.UseStaticFiles();

    app.UseRateLimiter();

    if (lanDemoEnabled && allowedOrigins.Length > 0)
    {
        app.UseCors("LanDemo");
    }


    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();

        if (!await db.Metrics.AnyAsync())
        {
            db.Metrics.AddRange(
                new EnergyMetric { BuildingName = "North Wing", EfficiencyScore = 82.5 },
                new EnergyMetric { BuildingName = "South Atrium", EfficiencyScore = 74.2 },
                new EnergyMetric { BuildingName = "Research Annex", EfficiencyScore = 91.1 },
                new EnergyMetric { BuildingName = "Operations Center", EfficiencyScore = 66.8 },
                new EnergyMetric { BuildingName = "Warehouse A", EfficiencyScore = 58.4 },
                new EnergyMetric { BuildingName = "Main Office", EfficiencyScore = 87.0 },
                new EnergyMetric { BuildingName = "Training Lab", EfficiencyScore = 79.5 },
                new EnergyMetric { BuildingName = "East Mechanical Room", EfficiencyScore = 63.3 },
                new EnergyMetric { BuildingName = "Visitor Pavilion", EfficiencyScore = 94.6 },
                new EnergyMetric { BuildingName = "Legacy Storage", EfficiencyScore = 49.9 });

            await db.SaveChangesAsync();
        }
    }


    app.MapGet("/api/diagnostics/network", async (
        NetworkSecurityService netService,
        ILogger<NetworkSecurityService> logger,
        string? task,
        string? target,
        CancellationToken cancellationToken) =>
    {
        if (string.IsNullOrEmpty(task))
        {
            var interfaces = netService.GetLocalNetworkInterfacesSnapshot();
            return Results.Ok(new { Message = "Standard Snapshot", ActiveInterfaces = interfaces });
        }

        if (task.Equals("scan", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(target))
        {
            const int port = 443;
            var result = await netService.CheckTcpPortAsync(target, port, cancellationToken: cancellationToken);
            if (!result.IsAllowed)
            {
                logger.LogWarning("Blocked diagnostics scan request for {Target}:{Port}: {Reason}", target, port, result.ErrorMessage);
                return Results.BadRequest(new { error = result.ErrorMessage });
            }

            return Results.Ok(new { Target = target.Trim(), Port = port, result.IsOpen });
        }

        if (task.Equals("dns", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(target))
        {
            var result = await netService.ResolveDnsRecordsAsync(target);
            if (!result.IsAllowed)
            {
                logger.LogWarning("Blocked diagnostics DNS request for {Target}: {Reason}", target, result.ErrorMessage);
                return Results.BadRequest(new { error = result.ErrorMessage });
            }

            if (!result.Succeeded)
            {
                return Results.BadRequest(new { error = result.ErrorMessage });
            }

            return Results.Ok(new { Target = target.Trim(), ResolvedIPs = result.IpAddresses });
        }

        return Results.BadRequest(new { Error = "Unknown or incomplete diagnostics operation." });
    })
    .RequireRateLimiting("AntiSpamPolicy");


    app.MapGet("/api/metrics", async (AppDbContext db) =>
        await db.Metrics.ToListAsync());

    app.MapPost("/api/metrics", async (
        EnergyMetric metric,
        AppDbContext db,
        IEnergyCalculator calculator,
        ILogger<AppDbContext> logger) =>
    {
        try
        {
            var validation = EnergyMetricValidator.Validate(metric);
            if (!validation.IsValid)
            {
                return Results.BadRequest(new { error = validation.ErrorMessage });
            }

            string status = calculator.DetermineCompliance(metric.EfficiencyScore);

            db.Metrics.Add(metric);
            await db.SaveChangesAsync();

            return Results.Created($"/api/metrics/{metric.Id}", new
            {
                data = metric,
                complianceStatus = status
            });
        }
        catch (DbUpdateException dbEx)
        {
            logger.LogError(dbEx, "Database save failure while creating energy metric for {BuildingName}", metric.BuildingName);
            return Results.Problem("Database save failure.", statusCode: 500);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected failure while creating energy metric for {BuildingName}", metric.BuildingName);
            return Results.Problem("An unexpected error occurred.", statusCode: 500);
        }
    });

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly.");
}
finally
{
    Log.CloseAndFlush();
}
