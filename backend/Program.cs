using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarConversion.Engine.Music;
using guitarConversionNamespace.Api;
using guitarConversionNamespace.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.StaticFiles;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));
builder.Services.Configure<OmrOptions>(builder.Configuration.GetSection("Omr"));
builder.Services.AddSingleton<ProjectStore>();
builder.Services.AddSingleton<ConversionQueue>();
builder.Services.AddSingleton<IOmrEngine, AudiverisOmrEngine>();
builder.Services.AddSingleton<ConversionWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ConversionWorker>());

var maxUpload = builder.Configuration.GetValue<long?>("Storage:MaxUploadBytes") ?? new StorageOptions().MaxUploadBytes;
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = maxUpload + (1024 * 1024));
builder.Services.Configure<FormOptions>(f => f.MultipartBodyLengthLimit = maxUpload + (1024 * 1024));

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(RateLimits.Uploads, http => RateLimits.PerClient(http, permits: 30));
    o.AddPolicy(RateLimits.Conversions, http => RateLimits.PerClient(http, permits: 20));
});

var app = builder.Build();

// Problems the user caused become 400s with a readable message; anything else is a logged 500 with no internals.
app.UseExceptionHandler(handler => handler.Run(async http =>
{
    var error = http.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, detail) = error switch
    {
        UserInputException e => (StatusCodes.Status400BadRequest, e.Message),
        ScoreFormatException e => (StatusCodes.Status400BadRequest, e.Message),
        BadHttpRequestException e when e.StatusCode == StatusCodes.Status413PayloadTooLarge => (e.StatusCode, "The file is too large."),
        BadHttpRequestException e => (e.StatusCode, "The request could not be read."),
        _ => (StatusCodes.Status500InternalServerError, "Something went wrong on the server."),
    };
    http.Response.StatusCode = status;
    await Results.Problem(detail, statusCode: status).ExecuteAsync(http);
}));

app.Use(async (http, next) =>
{
    var headers = http.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "SAMEORIGIN";
    headers["Referrer-Policy"] = "no-referrer";
    await next();
});

app.UseRateLimiter();
app.UseDefaultFiles();

// alphaTab's soundfont has no registered MIME type; without this mapping it is never served and playback cannot start.
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".sf2"] = "application/octet-stream";
contentTypes.Mappings[".sf3"] = "application/octet-stream";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health");
app.MapProjectEndpoints();
app.MapFileEndpoints();
app.MapConversionEndpoints();

// Unknown API routes are a 404, not the single-page app.
app.Map("/api/{**rest}", () => Results.Problem("No such API endpoint.", statusCode: StatusCodes.Status404NotFound));
app.MapFallbackToFile("index.html");

app.Run();

/// <summary>Exposed so integration tests can host the app in memory.</summary>
public partial class Program;
