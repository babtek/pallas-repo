using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace Pallas.Services;

public class NetworkSecurityService
{
    private static readonly Regex HostnameRegex = new(
        @"^(?=.{1,253}$)(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)*[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    private readonly DiagnosticsOptions _options;
    private readonly ILogger<NetworkSecurityService> _logger;

    public NetworkSecurityService(
        IOptions<DiagnosticsOptions> options,
        ILogger<NetworkSecurityService> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Audits the local machine network interfaces and displays configuration data.
    /// </summary>
    public List<string> GetLocalNetworkInterfacesSnapshot()
    {
        var diagnosticsLog = new List<string>();

        foreach (NetworkInterface netInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (netInterface.OperationalStatus == OperationalStatus.Up)
            {
                diagnosticsLog.Add($"Interface: {netInterface.Name} | Type: {netInterface.NetworkInterfaceType} | Speed: {netInterface.Speed / 1000000} Mbps");
            }
        }
        return diagnosticsLog;
    }

    /// <summary>
    /// Validates host input and enforces the configured diagnostics safety policy.
    /// </summary>
    public TargetValidationResult ValidateTarget(string? host)
    {
        if (!_options.Enabled)
        {
            return TargetValidationResult.Fail("Diagnostics are disabled.");
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            return TargetValidationResult.Fail("A target hostname or IP address is required.");
        }

        string normalizedHost = host.Trim();

        if (normalizedHost.Length > 253)
        {
            return TargetValidationResult.Fail("Target exceeds the maximum hostname length.");
        }

        if (normalizedHost.Any(char.IsControl) ||
            normalizedHost.Any(char.IsWhiteSpace) ||
            normalizedHost.Contains("://", StringComparison.Ordinal) ||
            normalizedHost.Contains('/') ||
            normalizedHost.Contains('\\') ||
            normalizedHost.Contains('?') ||
            normalizedHost.Contains('#') ||
            normalizedHost.Contains('@'))
        {
            return TargetValidationResult.Fail("Target must be a plain hostname or IP address.");
        }

        if (IPAddress.TryParse(normalizedHost, out var ipAddress))
        {
            return ValidateIpTarget(normalizedHost, ipAddress);
        }

        if (!HostnameRegex.IsMatch(normalizedHost))
        {
            return TargetValidationResult.Fail("Target is not a valid hostname, FQDN, IPv4, or IPv6 address.");
        }

        if (IsAllowedHost(normalizedHost))
        {
            return TargetValidationResult.Success(normalizedHost, TargetKind.Hostname);
        }

        return TargetValidationResult.Fail("Target is not in the configured diagnostics allowlist.");
    }

    /// <summary>
    /// Performs a lightweight TCP connectivity check after policy validation.
    /// </summary>
    public async Task<PortCheckResult> CheckTcpPortAsync(
        string host,
        int port,
        int timeoutMilliseconds = 500,
        CancellationToken cancellationToken = default)
    {
        var targetValidation = ValidateTarget(host);
        if (!targetValidation.IsValid)
        {
            return PortCheckResult.Blocked(targetValidation.ErrorMessage);
        }

        if (!_options.AllowedPorts.Contains(port))
        {
            return PortCheckResult.Blocked("Port is not in the configured diagnostics allowlist.");
        }

        using var client = new TcpClient();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(timeoutMilliseconds));
            using var linkedToken = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

            await client.ConnectAsync(targetValidation.NormalizedTarget, port, linkedToken.Token);
            return PortCheckResult.Allowed(client.Connected);
        }
        catch (OperationCanceledException)
        {
            return PortCheckResult.Allowed(false);
        }
        catch (SocketException ex)
        {
            _logger.LogDebug(ex, "TCP diagnostics check failed for {Target}:{Port}", targetValidation.NormalizedTarget, port);
            return PortCheckResult.Allowed(false);
        }
    }

    /// <summary>
    /// Resolves a domain name to its IP addresses after policy validation.
    /// </summary>
    public async Task<DnsLookupResult> ResolveDnsRecordsAsync(string hostname)
    {
        var targetValidation = ValidateTarget(hostname);
        if (!targetValidation.IsValid)
        {
            return DnsLookupResult.Blocked(targetValidation.ErrorMessage);
        }

        try
        {
            IPAddress[] addresses = await Dns.GetHostAddressesAsync(targetValidation.NormalizedTarget);
            return DnsLookupResult.Allowed(addresses.Select(ip => ip.ToString()).ToList());
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "DNS diagnostics lookup failed for {Target}", targetValidation.NormalizedTarget);
            return DnsLookupResult.Failed("DNS resolution failed.");
        }
    }

    private TargetValidationResult ValidateIpTarget(string normalizedHost, IPAddress ipAddress)
    {
        if (IPAddress.IsLoopback(ipAddress))
        {
            return TargetValidationResult.Success(normalizedHost, TargetKind.IpAddress);
        }

        if (IsAllowedHost(normalizedHost))
        {
            return TargetValidationResult.Success(normalizedHost, TargetKind.IpAddress);
        }

        if (IsPrivateOrLinkLocal(ipAddress) && _options.AllowLanTargets)
        {
            return TargetValidationResult.Success(normalizedHost, TargetKind.IpAddress);
        }

        if (!IsPrivateOrLinkLocal(ipAddress) && _options.AllowPublicTargets)
        {
            return TargetValidationResult.Success(normalizedHost, TargetKind.IpAddress);
        }

        return TargetValidationResult.Fail("Target IP address is blocked by diagnostics policy.");
    }

    private bool IsAllowedHost(string normalizedHost) =>
        _options.AllowedHosts.Any(allowedHost =>
            string.Equals(allowedHost, normalizedHost, StringComparison.OrdinalIgnoreCase));

    private static bool IsPrivateOrLinkLocal(IPAddress ipAddress)
    {
        if (ipAddress.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] bytes = ipAddress.GetAddressBytes();
            return bytes[0] == 10 ||
                   bytes[0] == 127 ||
                   bytes[0] == 169 && bytes[1] == 254 ||
                   bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31 ||
                   bytes[0] == 192 && bytes[1] == 168;
        }

        if (ipAddress.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return ipAddress.IsIPv6LinkLocal || ipAddress.IsIPv6SiteLocal || IsUniqueLocalIpv6(ipAddress);
        }

        return false;
    }

    private static bool IsUniqueLocalIpv6(IPAddress ipAddress)
    {
        byte firstByte = ipAddress.GetAddressBytes()[0];
        return (firstByte & 0xfe) == 0xfc;
    }
}

public sealed class DiagnosticsOptions
{
    public bool Enabled { get; set; } = true;
    public bool AllowLanTargets { get; set; }
    public bool AllowPublicTargets { get; set; }
    public string[] AllowedHosts { get; set; } = ["localhost", "127.0.0.1", "::1"];
    public int[] AllowedPorts { get; set; } = [443];
}

public sealed record TargetValidationResult(
    bool IsValid,
    string NormalizedTarget,
    TargetKind Kind,
    string ErrorMessage)
{
    public static TargetValidationResult Success(string normalizedTarget, TargetKind kind) =>
        new(true, normalizedTarget, kind, string.Empty);

    public static TargetValidationResult Fail(string errorMessage) =>
        new(false, string.Empty, TargetKind.Unknown, errorMessage);
}

public enum TargetKind
{
    Unknown,
    Hostname,
    IpAddress
}

public sealed record PortCheckResult(bool IsAllowed, bool IsOpen, string ErrorMessage)
{
    public static PortCheckResult Allowed(bool isOpen) => new(true, isOpen, string.Empty);
    public static PortCheckResult Blocked(string errorMessage) => new(false, false, errorMessage);
}

public sealed record DnsLookupResult(bool IsAllowed, bool Succeeded, List<string> IpAddresses, string ErrorMessage)
{
    public static DnsLookupResult Allowed(List<string> ipAddresses) => new(true, true, ipAddresses, string.Empty);
    public static DnsLookupResult Failed(string errorMessage) => new(true, false, [], errorMessage);
    public static DnsLookupResult Blocked(string errorMessage) => new(false, false, [], errorMessage);
}
