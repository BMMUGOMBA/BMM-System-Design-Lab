var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();

var app = builder.Build();

var instance = Environment.GetEnvironmentVariable("INSTANCE_ID")
    ?? Environment.MachineName;

app.MapGet("/",()=> Results.Ok(new
{
    instance,
    message = "Request handled successfully",
    timestampUtc = DateTimeOffset.UtcNow
} 
) );

app.MapHealthChecks("/health");

app.MapGet("/work", async (CancellationToken cancellationToken) =>
{
    var instance =
        Environment.GetEnvironmentVariable("INSTANCE_ID")
        ?? Environment.MachineName;

    var delayMs = int.TryParse(
        Environment.GetEnvironmentVariable("WORK_DELAY_MS"),
        out var configuredDelay)
        ? Math.Clamp(configuredDelay, 0, 5000)
        : 250;

    var stopwatch = System.Diagnostics.Stopwatch.StartNew();

    await Task.Delay(delayMs, cancellationToken);

    stopwatch.Stop();

    return Results.Ok(new
    {
        instance,
        configuredDelayMs = delayMs,
        processingTimeMs = stopwatch.ElapsedMilliseconds,
        timestampUtc = DateTimeOffset.UtcNow
    });
});
app.Run();