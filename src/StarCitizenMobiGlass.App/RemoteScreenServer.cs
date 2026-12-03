using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace StarCitizenMobiGlass.App;

internal sealed class RemoteScreenServer(WebApplication app) : IDisposable
{
    private const int Port = 2943;
    private static readonly string Page = ReadPage();

    private static string ReadPage()
    {
        using var stream = typeof(RemoteScreenServer).Assembly.GetManifestResourceStream("RemoteScreen.html")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static string Url(string address, int index) => $"http://{address}:{Port}/mfd{index + 1}";

    internal static string[] Addresses() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
        .Select(a => a.Address.ToString()).Distinct().ToArray();

    internal static RemoteScreenServer Start(string address, Dictionary<int, MfdPanelWindow> panels)
    {
        if (!Addresses().Contains(address))
            throw new ArgumentException($"Remote screen address {address} is unavailable. Select the current LAN address in MFD setup.");
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Parse(address), Port);
            options.Limits.MaxRequestBodySize = 0;
            options.Limits.MaxConcurrentConnections = 24;
        });
        var app = builder.Build();
        app.Run(async (HttpContext ctx) =>
        {
            var request = ctx.Request;
            ctx.Response.Headers.CacheControl = "no-store";
            if (request.Host.Value != $"{address}:{Port}")
            {
                ctx.Response.StatusCode = 400;
                return;
            }
            var parts = (request.Path.Value ?? "").Trim('/').Split('/');
            if (parts.Length > 2 || !parts[0].StartsWith("mfd", StringComparison.Ordinal) ||
                !int.TryParse(parts[0].AsSpan(3), out int number) || !panels.TryGetValue(number, out var panel))
            {
                ctx.Response.StatusCode = 404;
                return;
            }
            var token = ctx.RequestAborted;
            if (parts.Length == 1 && HttpMethods.IsGet(request.Method))
            {
                ctx.Response.ContentType = "text/html; charset=utf-8";
                await ctx.Response.WriteAsync(Page, token);
            }
            else if (parts.Length == 2 && parts[1] == "frame" && HttpMethods.IsGet(request.Method))
            {
                var png = await panel.Dispatcher.InvokeAsync(panel.RemoteFrame, DispatcherPriority.Background, token);
                ctx.Response.ContentType = "image/png";
                await ctx.Response.Body.WriteAsync(png, token);
            }
            else if (parts.Length == 2 && parts[1] == "tab" && HttpMethods.IsPost(request.Method) &&
                request.Headers.Origin.ToString() == $"http://{address}:{Port}" &&
                Coordinate(request, "x", out var x) && Coordinate(request, "y", out var y))
            {
                await panel.Dispatcher.InvokeAsync(() => panel.TapRemote(x, y), DispatcherPriority.Background, token);
                ctx.Response.StatusCode = 204;
            }
            else ctx.Response.StatusCode = 404;
        });
        try
        {
            app.StartAsync().ConfigureAwait(false).GetAwaiter().GetResult();
            return new RemoteScreenServer(app);
        }
        catch
        {
            app.DisposeAsync().AsTask().ConfigureAwait(false).GetAwaiter().GetResult();
            throw;
        }
    }

    private static bool Coordinate(HttpRequest request, string key, out double value) =>
        double.TryParse(request.Query[key].ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        value is >= 0 and <= 1;

    public void Dispose()
    {
        // Abort pending requests before closing their UI-owned panels.
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Task.Run(async () =>
        {
            try { await app.StopAsync(stop.Token); }
            finally { await app.DisposeAsync(); }
        }).GetAwaiter().GetResult();
    }
}
