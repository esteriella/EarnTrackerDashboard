using Npgsql;

namespace EarnTrackerApi.Helpers;

public static class PostgresConnectionString
{
    public static string Normalize(string value)
    {
        try
        {
            return Parse(value).ConnectionString;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or OverflowException)
        {
            // Provider exceptions can contain credentials. Do not attach the original.
            throw new InvalidOperationException(
                "Invalid PostgreSQL configuration. Check DATABASE_URL (takes precedence) or " +
                "ConnectionStrings__DefaultConnection. Use a complete PostgreSQL URI or Npgsql " +
                "key/value string; check port, query options, SSL Mode and Boolean values " +
                "such as Trust Server Certificate. Values are redacted.");
        }
    }

    private static NpgsqlConnectionStringBuilder Parse(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        value = value.Trim();
        if (!value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            // Validate before EF starts migration initialization.
            return new NpgsqlConnectionStringBuilder(value);
        }

        ValidateEscapes(value); // Uri otherwise repairs invalid percent escapes silently.
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            string.IsNullOrWhiteSpace(uri.Host) || uri.Fragment.Length != 0 ||
            uri.AbsolutePath.Length <= 1 || uri.AbsolutePath[1..].Contains('/') || uri.Port == 0)
            throw new FormatException();

        var credentials = uri.UserInfo.Split(':', 2);
        if (credentials.Length != 2 || credentials[0].Length == 0)
            throw new FormatException();

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port < 0 ? 5432 : uri.Port,
            Database = Decode(uri.AbsolutePath[1..]),
            Username = Decode(credentials[0]),
            Password = Decode(credentials[1])
        };

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var parameter in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = parameter.Split('=', 2);
            if (parts.Length != 2) throw new FormatException();
            var key = Decode(parts[0]);
            var parameterValue = Decode(parts[1]);
            // Explicit libpq aliases; reject unknown/duplicate options instead of
            // dropping TLS requirements or overriding authority credentials.
            var keyword = key.ToLowerInvariant() switch
            {
                "sslmode" => "SSL Mode",
                "sslrootcert" => "Root Certificate",
                "sslcert" => "SSL Certificate",
                "sslkey" => "SSL Key",
                "sslpassword" => "SSL Password",
                "sslnegotiation" => "SSL Negotiation",
                "channel_binding" => "Channel Binding",
                "connect_timeout" => "Timeout",
                "application_name" => "Application Name",
                "options" => "Options",
                "trustservercertificate" or "trust server certificate" => "Trust Server Certificate",
                _ => throw new FormatException()
            };
            if (!seen.Add(keyword)) throw new FormatException();
            if (keyword == "SSL Mode")
            {
                builder.SslMode = parameterValue.ToLowerInvariant() switch
                {
                    "disable" => SslMode.Disable,
                    "allow" => SslMode.Allow,
                    "prefer" => SslMode.Prefer,
                    "require" => SslMode.Require,
                    "verify-ca" => SslMode.VerifyCA,
                    "verify-full" => SslMode.VerifyFull,
                    _ => throw new FormatException()
                };
            }
            else
            {
                builder[keyword] = parameterValue;
            }
        }
        return builder;
    }

    private static string Decode(string value)
    {
        ValidateEscapes(value);
        return Uri.UnescapeDataString(value);
    }

    private static void ValidateEscapes(string value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] != '%') continue;
            if (index + 2 >= value.Length || !Uri.IsHexDigit(value[index + 1]) || !Uri.IsHexDigit(value[index + 2]))
                throw new FormatException();
            index += 2;
        }
    }
}
