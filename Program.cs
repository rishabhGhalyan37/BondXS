using Microsoft.AspNetCore.Http.Features;
using QRCoder;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options =>
{
    // Large files are streamed to disk by the upload endpoint; this is only the request cap.
    options.Limits.MaxRequestBodySize = 8L * 1024 * 1024 * 1024;
});
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = 8L * 1024 * 1024 * 1024);

var app = builder.Build();
var incomingDirectory = Path.Combine(app.Environment.ContentRootPath, "Transfers", "Incoming");
Directory.CreateDirectory(incomingDirectory);

var identityDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BondXS");
Directory.CreateDirectory(identityDirectory);
var deviceIdPath = Path.Combine(identityDirectory, "device-id.txt");
var deviceId = File.Exists(deviceIdPath)
    ? File.ReadAllText(deviceIdPath).Trim()
    : CreateDeviceId(deviceIdPath);
var deviceName = Environment.MachineName;

// A LAN server must not silently accept uploads from every device on the network.
// Set BONDXS_ACCESS_CODE to use a memorable code; otherwise a fresh code is created per run.
var accessCode = Environment.GetEnvironmentVariable("BONDXS_ACCESS_CODE");
if (string.IsNullOrWhiteSpace(accessCode))
    accessCode = FormatCode(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8));

app.Logger.LogInformation("BondXS receiver: {DeviceName} ({DeviceId})", deviceName, deviceId);
app.Logger.LogInformation("BondXS receiver access code: {AccessCode}", accessCode);
app.Logger.LogInformation("Files are saved to: {IncomingDirectory}", incomingDirectory);

bool IsAuthorized(HttpRequest request) =>
    request.Headers.TryGetValue("X-BondXS-Code", out var supplied) &&
    string.Equals(supplied.ToString(), accessCode, StringComparison.Ordinal);

IResult Unauthorized() => Results.Json(new { error = "Enter the access code shown by the receiving PC." }, statusCode: StatusCodes.Status401Unauthorized);

bool IsLocalRequest(HttpRequest request) =>
    request.HttpContext.Connection.RemoteIpAddress is { } address && IPAddress.IsLoopback(address);

app.UseDefaultFiles();
app.UseStaticFiles();

// Device identity is public so a sender can check it selected the right PC. The pairing code
// is deliberately available only to a browser running on the receiving PC itself.
app.MapGet("/api/receiver", () => Results.Ok(new { deviceName, deviceId }));
app.MapGet("/api/local/pairing", (HttpRequest request) =>
    IsLocalRequest(request)
        ? Results.Ok(new { deviceName, deviceId, accessCode, lanAddress = FindLanAddress()?.ToString() })
        : Results.StatusCode(StatusCodes.Status403Forbidden));
app.MapGet("/api/local/qr", (HttpRequest request) =>
{
    if (!IsLocalRequest(request)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    var localAddress = FindLanAddress();
    if (localAddress is null) return Results.NotFound();

    var connectUrl = $"http://{localAddress}:5077/?code={Uri.EscapeDataString(accessCode)}&device={Uri.EscapeDataString(deviceId)}";
    using var generator = new QRCodeGenerator();
    using var data = generator.CreateQrCode(connectUrl, QRCodeGenerator.ECCLevel.M);
    var svg = new SvgQRCode(data).GetGraphic(4, "#101521", "#F6F8FC", drawQuietZones: true);
    return Results.Content(svg, "image/svg+xml");
});

app.MapGet("/api/files", (HttpRequest request) =>
{
    if (!IsAuthorized(request)) return Unauthorized();

    var files = Directory.EnumerateFiles(incomingDirectory)
        .Select(path => new FileInfo(path))
        .OrderByDescending(file => file.LastWriteTimeUtc)
        .Select(file => new { name = file.Name, size = file.Length, modifiedUtc = file.LastWriteTimeUtc });
    return Results.Ok(files);
});

app.MapPost("/api/upload", async (HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!IsAuthorized(request)) return Unauthorized();
    if (!request.HasFormContentType) return Results.BadRequest(new { error = "Use multipart/form-data." });

    var form = await request.ReadFormAsync(cancellationToken);
    var uploads = form.Files.Where(file => file.Length > 0).ToArray();
    if (uploads.Length == 0) return Results.BadRequest(new { error = "Choose at least one non-empty file." });

    var saved = new List<object>();
    foreach (var upload in uploads)
    {
        var name = Path.GetFileName(upload.FileName);
        if (string.IsNullOrWhiteSpace(name)) continue;
        var destination = UniquePath(incomingDirectory, name);
        await using var output = File.Create(destination);
        await upload.CopyToAsync(output, cancellationToken);
        saved.Add(new { name = Path.GetFileName(destination), size = upload.Length });
    }

    return Results.Ok(new { saved });
});

app.MapGet("/api/download/{name}", (HttpRequest request, string name) =>
{
    if (!IsAuthorized(request)) return Unauthorized();
    var safeName = Path.GetFileName(name);
    if (!string.Equals(name, safeName, StringComparison.Ordinal)) return Results.BadRequest();
    var path = Path.Combine(incomingDirectory, safeName);
    return File.Exists(path)
        ? Results.File(path, "application/octet-stream", safeName, enableRangeProcessing: true)
        : Results.NotFound();
});

app.Run();

static string UniquePath(string directory, string originalName)
{
    var baseName = Path.GetFileNameWithoutExtension(originalName);
    var extension = Path.GetExtension(originalName);
    var candidate = Path.Combine(directory, originalName);
    var suffix = 1;
    while (File.Exists(candidate))
        candidate = Path.Combine(directory, $"{baseName} ({suffix++}){extension}");
    return candidate;
}

static string CreateDeviceId(string deviceIdPath)
{
    var value = $"BONDXS-{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(4))}";
    File.WriteAllText(deviceIdPath, value);
    return value;
}

static string FormatCode(byte[] bytes) => string.Join('-', Convert.ToHexString(bytes).Chunk(4).Select(part => new string(part)));

static IPAddress? FindLanAddress() => NetworkInterface.GetAllNetworkInterfaces()
    .Where(network => network.OperationalStatus == OperationalStatus.Up &&
                      network.NetworkInterfaceType != NetworkInterfaceType.Loopback)
    .SelectMany(network => network.GetIPProperties().UnicastAddresses)
    .Select(address => address.Address)
    .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address));
