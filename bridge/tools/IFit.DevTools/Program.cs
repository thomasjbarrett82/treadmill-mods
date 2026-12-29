using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using IFit.Bluetooth;
using IFit.Client;

namespace IFit.DevTools
{
    /// <summary>Tools to explore BLE devices and the parts of the iFit protocol that are still unknown.</summary>
    internal static class Program
    {
        private const string Usage =
            "Usage:\n" +
            "  ifit-devtools services ADDRESS   List the services and characteristics of a BLE device\n" +
            "  ifit-devtools device BLE_CODE    Find an iFit device by its code, and list them with their values\n" +
            "  ifit-devtools unknown ADDRESS    Read each characteristic whose format is unknown";

        private static async Task<int> Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (args.Length != 2)
            {
                Console.WriteLine(Usage);
                return 2;
            }

            using (var cancellation = new CancellationTokenSource())
            {
                Console.CancelKeyPress += (_, e) =>
                {
                    e.Cancel = true;
                    cancellation.Cancel();
                };

                try
                {
                    switch (args[0])
                    {
                        case "services":
                            await ListServicesAsync(args[1], false, cancellation.Token);
                            return 0;
                        case "device":
                            Console.WriteLine($"Scanning for device with BLE code '{args[1]}'...");
                            var device = await IFitScanner.FindAsync(args[1], null, cancellation.Token);
                            Console.WriteLine($"Found {device.Name ?? "unknown device"} at {device.Address}");
                            Console.WriteLine($"  Manufacturer data: {ToHex(device.ManufacturerData)}");
                            await ListServicesAsync(device.Address, true, cancellation.Token);
                            return 0;
                        case "unknown":
                            await ReadUnknownAsync(args[1], cancellation.Token);
                            return 0;
                        default:
                            Console.WriteLine(Usage);
                            return 2;
                    }
                }
                catch (OperationCanceledException)
                {
                    Console.WriteLine("Interrupted");
                    return 0;
                }
                catch (Exception e)
                {
                    Console.WriteLine($"Error: {e.Message}");
                    return 1;
                }
            }
        }

        private static async Task ListServicesAsync(string address, bool readValues, CancellationToken cancellationToken)
        {
            Console.WriteLine($"Connecting to {address}...");
            using (var connection = new WinRtBleConnection(address))
            {
                await connection.ConnectAsync(cancellationToken);
                Console.WriteLine($"Connected (MTU {connection.MaxPduSize})");

                foreach (var service in connection.Services)
                {
                    Console.WriteLine($"\nService: {service.Uuid}");
                    foreach (var characteristic in service.Characteristics)
                    {
                        Console.WriteLine($"  Characteristic: {characteristic.Uuid} [{characteristic.Properties}] handle {characteristic.Handle}");
                        if (!readValues || !characteristic.Properties.HasFlag(GattProperties.Read))
                            continue;
                        try
                        {
                            Console.WriteLine($"    Value: {ToHex(await connection.ReadAsync(characteristic.Uuid, cancellationToken))}");
                        }
                        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
                        {
                            Console.WriteLine($"    Read failed: {e.Message}");
                        }
                    }
                }
            }
        }

        private static async Task ReadUnknownAsync(string address, CancellationToken cancellationToken)
        {
            Console.WriteLine($"Connecting to {address}...");
            using (var client = new IFitBleClient(address))
            {
                try
                {
                    await client.ConnectAsync(cancellationToken);
                    var unknown = client.EquipmentInformation!.Characteristics.Values.Where(c => c.Converter == null).ToList();
                    Console.WriteLine($"Found {unknown.Count} unknown characteristics");

                    foreach (var characteristic in unknown)
                    {
                        try
                        {
                            var values = await client.WriteAndReadAsync(null, new[] { characteristic }, cancellationToken);
                            Console.WriteLine(values.TryGetValue(characteristic.Name, out var value)
                                ? $"  {characteristic.Name}: {((byte[])value).Length} bytes = {ToHex((byte[])value)}"
                                : $"  {characteristic.Name}: no data returned");
                        }
                        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
                        {
                            Console.WriteLine($"  {characteristic.Name}: {e.Message}");
                        }

                        await Task.Delay(200, cancellationToken);
                    }
                }
                finally
                {
                    await client.DisconnectAsync();
                }
            }
        }

        private static string ToHex(byte[] data) => Convert.ToHexStringLower(data);
    }
}
