using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StockApi.Hubs;
using StockApi.Infrastructure;
using StockApi.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var useInMemory = builder.Configuration.GetValue<bool>("UseInMemoryDatabase")
                  || string.IsNullOrWhiteSpace(connectionString);

builder.Services.AddDbContext<StockDbContext>(options =>
{
    if (useInMemory)
    {
        var dbName = builder.Configuration.GetValue<string>("InMemoryDatabaseName") ?? "PrismaLiveStockDb";
        options.UseInMemoryDatabase(dbName);
    }
    else
    {
        options.UseNpgsql(connectionString);
    }
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ISequenceTracker, SequenceTracker>();
builder.Services.AddSingleton<StockLockRegistry>();
builder.Services.AddSingleton<StockTelemetry>();
builder.Services.AddScoped<IStockService, StockService>();
builder.Services.AddHostedService<ReservationExpirationService>();

builder.Services.AddSignalR();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        var origins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>()
                      ?? ["http://localhost:4200", "http://localhost:8080", "http://localhost"];
        policy.WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(StockTelemetry.ServiceName))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddSource(StockTelemetry.ServiceName))
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddMeter(StockTelemetry.ServiceName));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<StockDbContext>();
    if (!useInMemory)
    {
        await db.Database.EnsureCreatedAsync();
    }
    await StockSeeder.SeedAsync(db);

    var seqTracker = scope.ServiceProvider.GetRequiredService<ISequenceTracker>();
    if (await db.StockEvents.AnyAsync())
    {
        var maxSeq = await db.StockEvents.MaxAsync(e => e.Sequence);
        seqTracker.EnsureAtLeast(maxSeq);
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("FrontendPolicy");
app.MapControllers();
app.MapHub<StockHub>("/hubs/stock");
app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "StockApi" }));

app.Run();

public partial class Program { }
