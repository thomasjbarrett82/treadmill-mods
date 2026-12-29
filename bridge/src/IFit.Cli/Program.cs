using System;
using System.CommandLine;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace IFit.Cli
{
    internal static class Program
    {
        private const int UsageError = 2;

        private static async Task<int> Main(string[] args)
        {
            // Numbers are read and written the same way whatever the system's language is.
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            UseUtf8Output();

            var result = BuildCommandLine().Parse(args);
            var exitCode = await result.InvokeAsync(new InvocationConfiguration
            {
                // Leaves time to disconnect after Ctrl+C.
                ProcessTerminationTimeout = TimeSpan.FromSeconds(15),
            });
            return result.Errors.Count > 0 ? UsageError : exitCode;
        }

        internal static RootCommand BuildCommandLine()
        {
            var debug = new Option<bool>("--debug") { Description = "Write debug logging to the console and to the logs folder", Recursive = true };
            var address = new Argument<string>("address") { Description = "BLE address of the iFit equipment" };
            var code = new Argument<string>("code") { Description = "Activation code" };

            var bleCode = new Option<string?>("--code") { Description = "4-character BLE code to filter by (optional)" };
            var scanTimeout = Seconds("--timeout", 10, "Scan timeout in seconds");
            var scan = new Command("scan", "Scan for iFit devices (optionally filter by BLE code)") { bleCode, scanTimeout };
            SetAction(scan, (r, token) => DeviceCommands.ScanAsync(r.GetValue(bleCode), r.GetValue(scanTimeout), token));

            var maxAttempts = new Option<int?>("--max-attempts") { Description = "Maximum number of codes to try (default: all)" };
            maxAttempts.Validators.Add(r =>
            {
                if (r.GetValueOrDefault<int?>() < 1)
                    r.AddError("--max-attempts must be at least 1");
            });
            var activate = new Command("activate", "Find the activation code of a device by trying the known ones") { address, maxAttempts };
            SetAction(activate, (r, token) => DeviceCommands.ActivateAsync(r.GetRequiredValue(address), r.GetValue(maxAttempts), token));

            var optionalCode = new Argument<string?>("code")
            {
                Description = "Activation code (optional, only used for validation)",
                Arity = ArgumentArity.ZeroOrOne,
            };
            var verbose = new Option<bool>("--verbose", "-v") { Description = "Show detailed information" };
            var info = new Command("info", "Display equipment information") { address, optionalCode, verbose };
            SetAction(info, (r, token) => DeviceCommands.ShowInfoAsync(
                r.GetRequiredValue(address), r.GetValue(optionalCode), r.GetValue(verbose), token));

            var characteristics = new Argument<string[]>("characteristics")
            {
                Description = "Characteristic names or ids (omit for the default ones)",
                Arity = ArgumentArity.ZeroOrMore,
            };
            var json = new Option<bool>("--json") { Description = "Output as JSON" };
            var get = new Command("get", "Read characteristic values") { address, characteristics, json };
            SetAction(get, (r, token) => DeviceCommands.GetAsync(
                r.GetRequiredValue(address), r.GetValue(characteristics)!, r.GetValue(json), token));

            var values = new Argument<string[]>("values")
            {
                Description = "KEY=VALUE pairs to write (e.g. Kph=5.0 Mode=2)",
                Arity = ArgumentArity.OneOrMore,
            };
            var set = new Command("set", "Write characteristic values") { address, code, values };
            SetAction(set, (r, token) => DeviceCommands.SetAsync(
                r.GetRequiredValue(address), r.GetRequiredValue(code), r.GetRequiredValue(values), token));

            var interval = Seconds("--interval", 1, "Update interval in seconds");
            var monitor = new Command("monitor", "Monitor real-time values from equipment") { address, characteristics, interval };
            SetAction(monitor, (r, token) => DeviceCommands.MonitorAsync(
                r.GetRequiredValue(address), r.GetValue(characteristics)!, r.GetValue(interval), token));

            // Kept so that existing command lines still parse.
            var name = new Option<string?>("--name") { Description = "Ignored on Windows, which advertises the name of the PC" };
            var relay = new Command("relay", "Run FTMS BLE relay server") { address, code, name, interval };
            SetAction(relay, (r, token) => DeviceCommands.RelayAsync(
                r.GetRequiredValue(address), r.GetRequiredValue(code), r.GetValue(name), r.GetValue(interval), token));

            var interceptCode = new Argument<string>("code") { Description = "4-character BLE code displayed on equipment" };
            var interceptAddress = new Option<string?>("--address") { Description = "BLE address of the equipment" };
            var interceptTimeout = Seconds("--timeout", 60, "Time to wait for the activation code in seconds");
            var discover = new Command("discover-activation", "Intercept the activation code from the manufacturer's app (not supported on Windows)")
            {
                interceptCode, interceptAddress, interceptTimeout,
            };
            SetAction(discover, (r, token) => Task.FromResult(DeviceCommands.DiscoverActivation()));

            return new RootCommand(
                "iFit BLE Command-Line Interface\n\n" +
                "Workflow:\n" +
                "  1. Scan for devices:      ifit scan\n" +
                "  2. Find activation code:  ifit activate ADDRESS\n" +
                "  3. Use the device:        ifit set ADDRESS CODE Kph=5.0")
            {
                debug, scan, activate, info, get, set, monitor, relay, discover,
            };

            void SetAction(Command command, Func<ParseResult, CancellationToken, Task<int>> action) =>
                command.SetAction((result, token) => RunAsync(result.GetValue(debug), () => action(result, token), token));
        }

        private static Option<double> Seconds(string name, double defaultValue, string description)
        {
            var option = new Option<double>(name) { Description = description, DefaultValueFactory = _ => defaultValue };
            option.Validators.Add(r =>
            {
                // The negated form also rejects NaN.
                var value = r.GetValueOrDefault<double>();
                if (!(value > 0 && value <= 86400))
                    r.AddError($"{name} must be above 0 and at most 86400 seconds");
            });
            return option;
        }

        private static async Task<int> RunAsync(bool debug, Func<Task<int>> action, CancellationToken cancellationToken)
        {
            ConfigureLogging(debug);
            try
            {
                return await action();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                Console.WriteLine("\nInterrupted");
                return 0;
            }
            catch (Exception e) when (e is ArgumentException || e is IFitException || e is TimeoutException)
            {
                Console.WriteLine($"\n✗ Error: {e.Message}");
                IFitTrace.Source.TraceEvent(TraceEventType.Verbose, 0, e.ToString());
                return 1;
            }
            catch (Exception e)
            {
                Console.WriteLine($"\n✗ Unexpected error: {e.Message}");
                IFitTrace.Source.TraceEvent(TraceEventType.Error, 0, e.ToString());
                return 1;
            }
            finally
            {
                IFitTrace.Source.Close();
            }
        }

        private static void ConfigureLogging(bool debug)
        {
            var source = IFitTrace.Source;
            source.Listeners.Clear();
            source.Switch.Level = debug ? SourceLevels.Verbose : SourceLevels.Error;
            source.Listeners.Add(new LogListener(Console.Error));
            if (!debug)
                return;

            var folder = Directory.CreateDirectory("logs");
            var path = Path.Combine(folder.FullName, $"ifit_debug_{DateTime.Now:yyyyMMdd_HHmmss}.log");
            source.Listeners.Add(new LogListener(new StreamWriter(path, false, new UTF8Encoding(false)) { AutoFlush = true }));
            source.TraceEvent(TraceEventType.Information, 0, $"Debug logging enabled - writing to {path}");
        }

        private static void UseUtf8Output()
        {
            try
            {
                // The default code page cannot represent ✓ and ✗.
                Console.OutputEncoding = new UTF8Encoding(false);
            }
            catch (IOException)
            {
                // There is no console.
            }
        }

        private sealed class LogListener : TraceListener
        {
            private readonly TextWriter _writer;

            public LogListener(TextWriter writer) => _writer = writer;

            public override bool IsThreadSafe => false;

            public override void TraceEvent(
                TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message) =>
                _writer.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {eventType} {source}: {message}");

            public override void Write(string? message) => _writer.Write(message);

            public override void WriteLine(string? message) => _writer.WriteLine(message);

            public override void Close()
            {
                if (_writer != Console.Error)
                    _writer.Dispose();
            }
        }
    }
}
