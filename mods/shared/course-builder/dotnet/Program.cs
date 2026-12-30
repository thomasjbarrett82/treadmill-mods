// The course builder: a small web server for this computer only, and a page in the browser. The same as Main.cpp, in C#.
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using CourseBuilder;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

string? folder = null, place = null;
int port = 0;
bool browser = true;
for (int i = 0; i < args.Length; i++)
{
    bool more = i + 1 < args.Length;
    if (args[i] == "--no-browser") browser = false;
    else if (args[i] == "--game" && more) place = args[++i];
    else if (args[i] == "--folder" && more) folder = args[++i];
    else if (args[i] == "--port" && more && int.TryParse(args[i + 1], out port)) i++;
    else return Fail("Options: --game <the game's folder>  --folder <instead of the mod's in Documents>  --port <number>  --no-browser");
}
var game = TheGame.Open(folder, place);
if (game.Missing is { } missing) return Fail(missing);
Console.OutputEncoding = Encoding.UTF8;
Console.Title = game.Title;

var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(k => (k.Limits.MaxRequestBodySize, k.AddServerHeader) = (4 << 20, false));
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
var app = builder.Build();

Api? api = null;
app.Run(async context =>
{
    var (request, response) = (context.Request, context.Response);
    // The page's own files only, and never inside another page.
    response.Headers.ContentSecurityPolicy = "default-src 'self'; img-src 'self' blob: data:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    response.Headers.XContentTypeOptions = "nosniff";
    response.Headers.CacheControl = "no-store";
    if (api == null || request.Method is not ("GET" or "POST")) { response.StatusCode = api == null ? 503 : 405; return; }
    using var reader = new StreamReader(request.Body);
    var answer = api.Handle(new(request.Method, request.Path.Value ?? "/", request.Host.Value ?? "", request.Headers["X-Token"].ToString(), await reader.ReadToEndAsync()));
    (response.StatusCode, response.ContentType, response.ContentLength) = (answer.Status, answer.Type, answer.Body.Length);
    await response.Body.WriteAsync(answer.Body);
});
try { app.Start(); }
catch (IOException) { return Fail("Could not start: the port is in use."); }

string address = app.Urls.Single();
var settings = new Settings(game);
api = new(game, settings, new Library(game.Courses, settings.OtherCourses, game.Shipped), Convert.ToHexString(RandomNumberGenerator.GetBytes(16)), new Uri(address).Authority, WebFile);
Console.WriteLine($"{game.Title}\n\n  {address}/\n\nClose this window to quit. Save your course first.");
if (browser) Process.Start(new ProcessStartInfo(address + "/") { UseShellExecute = true });
app.WaitForShutdown();
return 0;

static string? WebFile(string name)
{
    using var stream = typeof(Api).Assembly.GetManifestResourceStream("web/" + name);
    if (stream == null) return null;
    using var reader = new StreamReader(stream);
    return reader.ReadToEnd();
}

static int Fail(string why)
{
    Console.WriteLine($"{why}\n\nPress Enter to close.");
    Console.ReadLine();
    return 1;
}
