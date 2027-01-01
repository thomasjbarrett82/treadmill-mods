#:sdk Microsoft.NET.Sdk.Web
// Serves the page on this computer only, and passes the bridge's readings on to it, as browsers cannot open a plain TCP
// connection. It never sends the bridge anything, so it cannot tilt the treadmill or begin a recording.
using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

int port = 47820, bridge = 47800;
string web = Path.GetFullPath("web");
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--web" && i + 1 < args.Length) web = Path.GetFullPath(args[++i]);
    else if (args[i] == "--port" && i + 1 < args.Length && int.TryParse(args[i + 1], out port)) i++;
    else if (args[i] == "--bridge-port" && i + 1 < args.Length && int.TryParse(args[i + 1], out bridge)) i++;
    else { Console.Error.WriteLine("Options: --web FOLDER  --port N  --bridge-port N"); return 2; }
}

var builder = WebApplication.CreateSlimBuilder();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, port));
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(1));
var app = builder.Build();

string[] hosts = [$"localhost:{port}", $"127.0.0.1:{port}"];
app.Use(async (context, next) =>
{
    // Keeps out other web sites that point their own name at this computer.
    if (!hosts.Contains(context.Request.Host.Value)) { context.Response.StatusCode = 403; return; }
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.ContentSecurityPolicy = "frame-ancestors 'none'";
    await next();
});
var types = new FileExtensionContentTypeProvider();
types.Mappings[".glb"] = "model/gltf-binary";
var files = new FileServerOptions { FileProvider = new PhysicalFileProvider(web) };
files.StaticFileOptions.ContentTypeProvider = types;
app.UseFileServer(files);
app.MapGet("/readings", SendReadings);

Console.WriteLine($"Open http://localhost:{port}/\nReading the bridge on port {bridge}. Press Ctrl+C to quit; that does not stop the bridge.");
try { await app.RunAsync(); }
catch (IOException e) { Console.Error.WriteLine($"Error: {e.Message}"); return 1; }
return 0;

// Server-sent events: each line of the bridge as it is, or "offline" while there is no bridge.
async Task SendReadings(HttpContext context)
{
    using var ends = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, app.Lifetime.ApplicationStopping);
    var stop = ends.Token;
    context.Response.ContentType = "text/event-stream";
    async Task Send(string text)
    {
        await context.Response.WriteAsync(text + "\n\n", stop);
        await context.Response.Body.FlushAsync(stop);
    }
    try
    {
        while (true)
        {
            try
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, bridge, stop);
                using var reader = new StreamReader(client.GetStream());
                while (await reader.ReadLineAsync(stop) is { } line) await Send("data: " + line);
            }
            catch (Exception e) when (e is SocketException or IOException) { }
            await Send("event: offline\ndata:");
            await Task.Delay(1000, stop);
        }
    }
    catch (OperationCanceledException) { }
}
