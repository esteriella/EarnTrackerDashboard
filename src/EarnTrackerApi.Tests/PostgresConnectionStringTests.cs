using EarnTrackerApi.Helpers;
using Npgsql;
using Xunit;

namespace EarnTrackerApi.Tests;

public class PostgresConnectionStringTests
{
    [Theory]
    [InlineData("postgres", "", 5432)]
    [InlineData("postgresql", ":6543", 6543)]
    public void RenderUrlKeepsFieldsSeparate(string scheme, string port, int expectedPort)
    {
        var result = Parse($"{scheme}://render_user:secret@dpg-example-a{port}/earntrackerdb");
        Assert.Equal("dpg-example-a", result.Host);
        Assert.Equal(expectedPort, result.Port);
        Assert.Equal("earntrackerdb", result.Database);
        Assert.Equal("render_user", result.Username);
        Assert.Equal("secret", result.Password);
        Assert.False((bool)result["Trust Server Certificate"]);
    }

    [Fact]
    public void EncodedCredentialsCannotInjectConnectionOptions()
    {
        var result = Parse("postgresql://user%40team:p%3Aa%2F%3B%3D%40%25%2B@db:5432/earn%20tracker?application_name=Earn%2BTracker&options=-c%20statement_timeout%3D1000");
        Assert.Equal("user@team", result.Username);
        Assert.Equal("p:a/;=@%+", result.Password);
        Assert.Equal("earn tracker", result.Database);
        Assert.Equal("Earn+Tracker", result.ApplicationName);
        Assert.Equal("-c statement_timeout=1000", result.Options);
        Assert.Equal("db", result.Host);
    }

    [Theory]
    [InlineData("disable", SslMode.Disable)]
    [InlineData("allow", SslMode.Allow)]
    [InlineData("prefer", SslMode.Prefer)]
    [InlineData("require", SslMode.Require)]
    [InlineData("verify-ca", SslMode.VerifyCA)]
    [InlineData("verify-full", SslMode.VerifyFull)]
    [InlineData("VERIFY-FULL", SslMode.VerifyFull)]
    public void PreservesEverySslMode(string mode, SslMode expected)
    {
        var result = Parse($"postgres://u:p@db/name?sslmode={mode}");
        Assert.Equal(expected, result.SslMode);
        Assert.False((bool)result["Trust Server Certificate"]);
    }

    [Fact]
    public void PreservesCertificateOptionsAndTimeout()
    {
        var result = Parse("postgres://u:p@db/name?sslmode=verify-full&sslrootcert=%2Fcerts%2Fca.pem&sslcert=%2Fcerts%2Fclient.pem&sslkey=%2Fcerts%2Fclient.key&connect_timeout=4&trustservercertificate=false");
        Assert.Equal(SslMode.VerifyFull, result.SslMode);
        Assert.Equal("/certs/ca.pem", result.RootCertificate);
        Assert.Equal("/certs/client.pem", result.SslCertificate);
        Assert.Equal("/certs/client.key", result.SslKey);
        Assert.Equal(4, result.Timeout);
        Assert.False((bool)result["Trust Server Certificate"]);
    }

    [Fact]
    public void ValidKeyValueStringRemainsSupported()
    {
        var result = Parse("Host=db;Port=5432;Database=name;Username=user;Password=\"p;word\";SSL Mode=VerifyFull;Trust Server Certificate=false");
        Assert.Equal("p;word", result.Password);
        Assert.Equal(SslMode.VerifyFull, result.SslMode);
    }

    [Theory]
    [InlineData("Host=db;Username=u;Password=private-secret;Trust Server Certificate=trueda1ecre417fc73ac14ng-a/earntrackerdb")]
    [InlineData("postgres://u:private-secret@db/name?trustservercertificate=trueda1ecre417fc73ac14ng-a/earntrackerdb")]
    [InlineData("postgres://u:private-secret@db/name?sslmode=invalid")]
    [InlineData("postgres://u:private-secret@db/name?sslmode=verify-full&sslmode=require")]
    [InlineData("postgres://u:private-secret@db/name?connect_timeout=wrong")]
    [InlineData("postgres://u:private-secret@db/name?unknown=value")]
    [InlineData("postgres://u:private-secret@db/name?sslmode")]
    [InlineData("postgres://u:private-secret@db:99999/name")]
    [InlineData("postgres://u:private-secret@db:0/name")]
    [InlineData("postgres://u:private-secret@db/name#fragment")]
    [InlineData("postgres://u:private-secret@db/")]
    [InlineData("postgres://u:private-secret@db/name?application_name=%ZZ")]
    [InlineData("postgres://u:private-secret@db/name?host=other")]
    [InlineData("")]
    public void MalformedConfigurationFailsBeforeEfWithRedactedDiagnostic(string value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => PostgresConnectionString.Normalize(value));
        Assert.Contains("DATABASE_URL", exception.Message);
        Assert.Contains("Trust Server Certificate", exception.Message);
        Assert.DoesNotContain("private-secret", exception.ToString());
        Assert.DoesNotContain("trueda1ecre", exception.ToString());
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void ReportedValueReproducesProviderBooleanFailure()
    {
        var exception = Assert.Throws<ArgumentException>(() => new NpgsqlConnectionStringBuilder(
            "Host=db;Trust Server Certificate=trueda1ecre417fc73ac14ng-a/earntrackerdb"));
        Assert.IsType<FormatException>(exception.InnerException);
    }

    private static NpgsqlConnectionStringBuilder Parse(string value) =>
        new(PostgresConnectionString.Normalize(value));
}
