using System.Net;
using System.Net.Sockets;

namespace LateNot.Schedule.Domain;

/// <summary>Rules for the address of a calendar feed the server will fetch on the user's behalf.</summary>
public static class CalendarUrl
{
    /// <summary>
    /// Accepts https (and <c>webcal://</c>, which is https in disguise). Anything that points at the machine itself or a
    /// private network is refused, so the feature cannot be used to probe the local network.
    /// </summary>
    public static bool TryNormalize(string? text, out Uri uri, out string error)
    {
        uri = null!;
        error = "";
        var raw = text?.Trim();
        if (string.IsNullOrEmpty(raw)) { error = "A calendar address is required."; return false; }

        if (raw.StartsWith("webcals://", StringComparison.OrdinalIgnoreCase)) raw = "https://" + raw[10..];
        else if (raw.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) raw = "https://" + raw[9..];

        if (!Uri.TryCreate(raw, UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps)
        {
            error = "The calendar address must be an https:// (or webcal://) link.";
            return false;
        }
        if (!string.IsNullOrEmpty(parsed.UserInfo))
        {
            error = "The calendar address must not contain a user name or password.";
            return false;
        }
        if (IsLocalHost(parsed.Host))
        {
            error = "The calendar address must point to a public website.";
            return false;
        }

        uri = parsed;
        return true;
    }

    /// <summary>The address without its secret parts, safe to show: just the host.</summary>
    public static string Mask(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? $"{u.Host}/…" : "…";

    private static bool IsLocalHost(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)
            || !host.Contains('.') && !host.Contains(':'))
            return true;

        if (!IPAddress.TryParse(host.Trim('[', ']'), out var ip)) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return true;

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || (ip.GetAddressBytes()[0] & 0xFE) == 0xFC;   // fe80::/10, fec0::/10, fc00::/7

        var b = ip.GetAddressBytes();
        return b[0] is 0 or 10 or 127
            || b[0] == 169 && b[1] == 254
            || b[0] == 172 && b[1] is >= 16 and <= 31
            || b[0] == 192 && b[1] == 168
            || b[0] == 100 && b[1] is >= 64 and <= 127;   // carrier-grade NAT
    }
}
