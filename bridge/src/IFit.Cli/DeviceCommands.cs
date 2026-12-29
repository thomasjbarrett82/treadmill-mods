using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IFit.Client;
using IFit.Ftms;
using IFit.Protocol;

namespace IFit.Cli
{
    /// <summary>The commands of the CLI. Each one returns its exit code.</summary>
    internal static class DeviceCommands
    {
        public static async Task<int> ScanAsync(string? code, double timeout, CancellationToken cancellationToken)
        {
            var duration = TimeSpan.FromSeconds(timeout);
            if (code != null)
            {
                Console.WriteLine($"Scanning for iFit device with code '{code}'...");
                try
                {
                    var device = await IFitScanner.FindAsync(code, duration, cancellationToken);
                    Console.WriteLine("\n✓ Found device:");
                    Console.WriteLine($"  Address: {device.Address}");
                    Console.WriteLine($"  Name: {device.Name ?? "Unknown"}");
                    Console.WriteLine($"  BLE Code: {device.Code}");
                    return 0;
                }
                catch (TimeoutException)
                {
                    Console.WriteLine($"\n✗ No device found with code '{code}' after {timeout}s");
                    return 1;
                }
            }

            Console.WriteLine($"Scanning for iFit devices (timeout: {timeout}s)...");
            var devices = await IFitScanner.FindAllAsync(duration, cancellationToken);
            if (devices.Count == 0)
            {
                Console.WriteLine("\n✗ No iFit devices found");
                return 1;
            }

            Console.WriteLine($"\n✓ Found {devices.Count} iFit device(s):\n");
            for (var i = 0; i < devices.Count; i++)
            {
                Console.WriteLine($"{i + 1}. {devices[i].Name ?? "Unknown Device"}");
                Console.WriteLine($"   Address: {devices[i].Address}");
                Console.WriteLine($"   BLE Code: {devices[i].Code}\n");
            }

            return 0;
        }

        public static Task<int> ActivateAsync(string address, int? maxAttempts, CancellationToken cancellationToken) =>
            WithClientAsync(address, null, async client =>
            {
                Console.WriteLine($"Attempting to activate {address}...");
                Console.WriteLine("This may take a while as we try different activation codes.\n");

                var found = await client.TryActivationCodesAsync(null, maxAttempts, cancellationToken);
                Console.WriteLine("\n✓ Success! Device activated");
                Console.WriteLine($"  Model: {found.Model}");
                Console.WriteLine($"  Code: {found.Code}\n");
                Console.WriteLine("Use this code for future commands:");
                Console.WriteLine($"  ifit info {address} {found.Code}");
                Console.WriteLine($"  ifit relay {address} {found.Code}");
                Console.WriteLine($"  ifit set {address} {found.Code} Kph=5.0");
                return 0;
            });

        public static Task<int> ShowInfoAsync(string address, string? code, bool verbose, CancellationToken cancellationToken) =>
            WithClientAsync(address, code, async client =>
            {
                Console.WriteLine(code != null ? "Connecting to device with code validation..." : "Connecting to device...");
                await client.ConnectAsync(cancellationToken);
                PrintInfo(client.EquipmentInformation!, verbose);
                return 0;
            });

        public static Task<int> GetAsync(string address, string[] names, bool json, CancellationToken cancellationToken) =>
            WithClientAsync(address, null, async client =>
            {
                // Keeps the output valid JSON.
                (json ? Console.Error : Console.Out).WriteLine("Connecting to device...");
                await client.ConnectAsync(cancellationToken);

                var values = names.Length == 0
                    ? await client.ReadCurrentValuesAsync(cancellationToken)
                    : await client.ReadAsync(names, cancellationToken);

                if (json)
                    Console.WriteLine(ValueFormat.ToJson(values));
                else
                    PrintValues(values, "");
                return 0;
            });

        public static Task<int> SetAsync(string address, string code, string[] pairs, CancellationToken cancellationToken)
        {
            var values = new Dictionary<string, object>();
            foreach (var pair in pairs)
            {
                var separator = pair.IndexOf('=');
                if (separator < 0)
                    throw new ArgumentException($"Invalid format: {pair}. Use KEY=VALUE");
                values[pair.Substring(0, separator)] = ValueFormat.Parse(pair.Substring(separator + 1));
            }

            return WithClientAsync(address, code, async client =>
            {
                await client.ConnectAsync(cancellationToken);
                await client.WriteAsync(values, cancellationToken);
                Console.WriteLine($"✓ Set {string.Join(", ", values.Select(v => $"{v.Key}={v.Value}"))}");
                return 0;
            });
        }

        public static Task<int> MonitorAsync(string address, string[] names, double interval, CancellationToken cancellationToken) =>
            WithClientAsync(address, null, async client =>
            {
                Console.WriteLine($"Connecting to {address}...\n");
                await client.ConnectAsync(cancellationToken);
                Console.WriteLine("Monitoring (Ctrl+C to stop)...\n");

                var headers = names.Length > 0 ? names : new[] { "Kph", "Incline", "Pulse", "Mode" };
                var columns = (names.Length > 0 ? names : new[] { "Kph", "CurrentIncline", "Pulse", "Mode" })
                    .Select(client.FindCharacteristic).ToList();

                Console.WriteLine($"{"Time",6} | {string.Join(" | ", headers.Select(h => h.PadLeft(12)))}");
                Console.WriteLine(new string('-', 10 + (headers.Length * 16)));
                for (var iteration = 0; ; iteration++)
                {
                    var values = await client.WriteAndReadAsync(null, columns, cancellationToken);
                    var cells = columns.Select(c => ValueFormat.ToColumn(values.TryGetValue(c.Name, out var value) ? value : null));
                    Console.WriteLine($"{iteration,6} | {string.Join(" | ", cells)}");
                    await Task.Delay(TimeSpan.FromSeconds(interval), cancellationToken);
                }
            });

        public static Task<int> RelayAsync(
            string address, string code, string? name, double interval, CancellationToken cancellationToken) =>
            WithClientAsync(address, code, async client =>
            {
                var relay = new FtmsBleRelay(client, TimeSpan.FromSeconds(interval));
                try
                {
                    Console.WriteLine("Starting FTMS relay server...");
                    if (name != null)
                        Console.WriteLine("  --name is ignored: Windows always advertises the PC name");
                    await relay.StartAsync(cancellationToken);
                    Console.WriteLine("✓ Server running (Ctrl+C to stop)");
                    Console.WriteLine($"  Windows advertises the PC name: look for '{Environment.MachineName}' in your app");
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                    return 0;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    Console.WriteLine("\nStopping server...");
                    return 0;
                }
                finally
                {
                    await relay.StopAsync();
                    Console.WriteLine("✓ Server stopped");
                }
            });

        public static int DiscoverActivation()
        {
            Console.WriteLine("\n✗ Activation code discovery is not supported on Windows.");
            Console.WriteLine("  It needs to impersonate the equipment, which is only implemented in the");
            Console.WriteLine("  original ianchi/ifit project, for Linux and macOS.");
            Console.WriteLine("\n  Use 'ifit activate ADDRESS' to try the known activation codes instead.");
            return 1;
        }

        private static async Task<int> WithClientAsync(string address, string? code, Func<IFitBleClient, Task<int>> action)
        {
            using (var client = new IFitBleClient(address, code))
            {
                try
                {
                    return await action(client);
                }
                catch (ActivationException)
                {
                    Console.WriteLine("\n✗ Incorrect activation code");
                    Console.WriteLine("  The provided activation code is invalid for this device.");
                    Console.WriteLine($"\n  Use 'ifit activate {address}' to discover the correct code.");
                    return 1;
                }
                finally
                {
                    await client.DisconnectAsync();
                }
            }
        }

        private static void PrintInfo(EquipmentInformation info, bool verbose)
        {
            Console.WriteLine("\n✓ Equipment Information:");
            Console.WriteLine($"  Type: {info.Equipment.ToString().ToUpperInvariant()}");
            if (info.SerialNumber != null)
                Console.WriteLine($"  Serial Number: {info.SerialNumber}");
            if (info.FirmwareVersion != null)
                Console.WriteLine($"  Firmware Version: {info.FirmwareVersion}");
            if (info.ReferenceNumber != null)
                Console.WriteLine($"  Reference Number: {info.ReferenceNumber}");
            Console.WriteLine($"  Characteristics: {info.Characteristics.Count}");
            Console.WriteLine($"  Supported Capabilities: {info.SupportedCapabilities.Count}");
            Console.WriteLine($"  Supported Commands: {info.SupportedCommands.Count}");
            if (!verbose)
                return;

            Console.WriteLine("\n  Values:");
            PrintValues(info.Values, "    ");
            Console.WriteLine($"\n  Characteristics ({info.Characteristics.Count}):");
            foreach (var characteristic in info.Characteristics.Values)
                Console.WriteLine($"    {characteristic.Name} (ID: {characteristic.Id})");
            PrintIds("Capabilities", info.SupportedCapabilities);
            PrintIds("Commands", info.SupportedCommands);
        }

        private static void PrintIds(string title, IReadOnlyList<int> ids)
        {
            Console.WriteLine($"\n  {title} ({ids.Count}):");
            foreach (var id in ids.OrderBy(i => i))
                Console.WriteLine($"    ID: {id}");
        }

        private static void PrintValues(IReadOnlyDictionary<string, object> values, string indent)
        {
            foreach (var item in values.OrderBy(v => v.Key, StringComparer.Ordinal))
                Console.WriteLine($"{indent}{item.Key}: {ValueFormat.ToText(item.Value)}");
        }
    }
}
