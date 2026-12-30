var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();

var app = builder.Build();

var instance = app.Configuration["INSTANCE_ID"] ?? Environment.MachineName;

app.MapGet("/",()=> Results.Ok(new
{
    instance,
    message = "Request handled successfully",
    timestampUtc = DateTimeOffset.UtcNow
} 
) );

app.MapHealthChecks("/health");
app.Run();