using System.Data.Common;
using EarnTrackerApi.Data;
using EarnTrackerApi.Helpers;
using EarnTrackerApi.Interfaces;
using EarnTrackerApi.Startup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Xunit;

namespace EarnTrackerApi.Tests;

public class StartupConfigurationTests
{
    [Fact]
    public async Task ProductionStartupWithoutCryptoValidatesDiAndReachesDatabaseInitialization()
    {
        var builder = CreateBuilder();
        Assert.Null(builder.Configuration["ExternalServices:Crypto"]);
        HashHelperSettings.Configure(builder.Configuration);
        builder.AddJwt();
        builder.ConfigureDatabase(PostgresConnectionString.Normalize(
            "postgresql://test:test@127.0.0.1:1/startup_test"));
        var stop = new StopBeforeDatabaseConnection();
        builder.Services.AddDbContext<AppDbContext>(options => options.AddInterceptors(stop));
        builder.AddExternalHttpClients();
        builder.Services.AddApplicationServices(builder.Configuration);
        await using var app = builder.Build();
        using var scope = app.Services.CreateScope();
        foreach (var type in new[] { typeof(IAuthService), typeof(IJwtService), typeof(IUnitOfWork),
                     typeof(ILibraryRepository), typeof(IPaymentRecordingService), typeof(IPayPalService),
                     typeof(IPayStackService), typeof(IPayPalTokenService), typeof(AppDbContext) })
            Assert.NotNull(scope.ServiceProvider.GetRequiredService(type));

        var factory = app.Services.GetRequiredService<IHttpClientFactory>();
        Assert.Equal("https://api-m.sandbox.paypal.com/",
            factory.CreateClient(HttpClientDI.PayPalAccountsClient).BaseAddress!.AbsoluteUri);
        var cors = app.Services.GetRequiredService<IOptions<CorsOptions>>().Value.GetPolicy("Frontend");
        Assert.Contains("https://earn-tracker-chi.vercel.app", cors!.Origins);

        // Exercise the real pipeline up to the first database open. The interceptor
        // prevents all network access, schema changes and production migrations.
        await Assert.ThrowsAsync<DatabaseConnectionBlockedException>(() => app.UseApplicationPipelineAsync());
        Assert.True(stop.Attempted);
    }

    [Theory]
    [InlineData("PayPal:ClientId")]
    [InlineData("PayPal:ClientSecret")]
    [InlineData("PayPal:BaseUrl")]
    [InlineData("PayStack:ClientSecret")]
    [InlineData("PayStack:BaseUrl")]
    public void RemainingPaymentSettingsAreRequired(string key)
    {
        var builder = CreateBuilder();
        builder.Configuration[key] = null;
        var exception = Assert.Throws<ArgumentException>(() => builder.AddExternalHttpClients());
        Assert.Contains(key, exception.Message);
    }

    private static WebApplicationBuilder CreateBuilder()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Production,
            ApplicationName = typeof(Program).Assembly.GetName().Name
        });
        builder.Configuration.Sources.Clear();
        // Avoid the Windows Event Log provider in this isolated test host.
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "test-only-signing-key-at-least-32-bytes",
            ["Jwt:Issuer"] = "EarnTrackerApi",
            ["Jwt:Audience"] = "EarnTrackerWeb",
            ["HashHelper:SecretKey"] = "test-only-password-pepper-at-least-32-bytes",
            ["PayPal:ClientId"] = "test-only",
            ["PayPal:ClientSecret"] = "test-only",
            ["PayPal:BaseUrl"] = "https://api-m.sandbox.paypal.com/",
            ["PayStack:ClientSecret"] = "test-only",
            ["PayStack:BaseUrl"] = "https://api.paystack.co/",
            ["AllowedOrigins:0"] = "https://earn-tracker-chi.vercel.app"
        });
        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateOnBuild = true;
            options.ValidateScopes = true;
        });
        return builder;
    }

    private sealed class DatabaseConnectionBlockedException : Exception;

    private sealed class StopBeforeDatabaseConnection : DbConnectionInterceptor
    {
        public bool Attempted { get; private set; }

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection, ConnectionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            Attempted = true;
            throw new DatabaseConnectionBlockedException();
        }
    }
}
