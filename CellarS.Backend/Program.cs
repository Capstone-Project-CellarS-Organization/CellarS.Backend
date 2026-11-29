using Amazon;
using Amazon.Polly;
using Amazon.BedrockRuntime;
using System.Text;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.IdentityModel.Tokens;
using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
//builder.Services.AddOpenApi();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, context, cancellationToken) =>
    {
        document.Components ??= new Microsoft.OpenApi.OpenApiComponents();

        document.Components.SecuritySchemes ??=
            new Dictionary<string, Microsoft.OpenApi.IOpenApiSecurityScheme>();

        document.Components.SecuritySchemes["Bearer"] =
            new Microsoft.OpenApi.OpenApiSecurityScheme
            {
                Type = Microsoft.OpenApi.SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Enter your JWT access token."
            };

        document.Security ??=
            new List<Microsoft.OpenApi.OpenApiSecurityRequirement>();

        document.Security.Add(
            new Microsoft.OpenApi.OpenApiSecurityRequirement
            {
                [new Microsoft.OpenApi.OpenApiSecuritySchemeReference(
                    "Bearer",
                    document)] = new List<string>()
            });

                return Task.CompletedTask;
            });
    });

// DbContext configuration
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=app.db";
var databaseProvider = builder.Configuration["Database:Provider"] ?? "Sqlite";
if (string.Equals(databaseProvider, "SqlServer", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddDbContext<SqlServerDbContext>(options =>
        options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));
    builder.Services.AddScoped<AppDbContext>(services =>
        services.GetRequiredService<SqlServerDbContext>());
}
else
{
    var databasePath = new SqliteConnectionStringBuilder(connectionString).DataSource;
    if (!string.IsNullOrWhiteSpace(databasePath)
        && databasePath != ":memory:"
        && !databasePath.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
    {
        var databaseDirectory = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrEmpty(databaseDirectory))
        {
            Directory.CreateDirectory(databaseDirectory);
        }
    }

    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseSqlite(connectionString));
}

// Verification email is logged locally in Development; deployed environments use configured SMTP settings.
if (builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(builder.Configuration["Email:Smtp:Host"]))
{
    builder.Services.AddScoped<IVerificationEmailSender, DevelopmentVerificationEmailSender>();
}
else
{
    builder.Services.AddScoped<IVerificationEmailSender, SmtpVerificationEmailSender>();
}

// Password hasher for hashing/verifying passwords
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<GoogleIdTokenVerifier>();

// JWT Authentication
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"]!;
var jwtIssuer = jwtSection["Issuer"];
var jwtAudience = jwtSection["Audience"];

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.Zero
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();

                var authorizationHeader = context.Request.Headers.Authorization.ToString();
                if (!authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    context.Fail("Bearer token not found.");
                    return;
                }

                var rawToken = authorizationHeader["Bearer ".Length..].Trim();
                var isRevoked = await db.RevokedTokens.AnyAsync(rt => rt.Token == rawToken);
                if (isRevoked)
                {
                    context.Fail("Token revoked.");
                }
            }
        };
    });

builder.Services.AddAuthorization();

// AWS Polly Text-to-Speech
builder.Services.AddSingleton<IAmazonPolly>(_ =>
{
    return new AmazonPollyClient(RegionEndpoint.CACentral1);
});

builder.Services.AddScoped<PollyTtsService>();

// AWS Bedrock AI Simplify
builder.Services.AddSingleton<IAmazonBedrockRuntime>(_ =>
{
    return new AmazonBedrockRuntimeClient(RegionEndpoint.USEast1);
});

builder.Services.AddScoped<BedrockAiService>();

builder.Services.AddControllers();

builder.Services.AddSingleton<BlobServiceClient>(services =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var environment = services.GetRequiredService<IWebHostEnvironment>();
    var serviceUri = configuration["Storage:ServiceUri"]
        ?? throw new InvalidOperationException("Storage:ServiceUri is missing.");
    TokenCredential credential = environment.IsDevelopment()
        ? new AzureCliCredential()
        : new DefaultAzureCredential();
    var options = new BlobClientOptions();
    options.Retry.MaxRetries = 2;
    options.Retry.NetworkTimeout = TimeSpan.FromSeconds(20);
    return new BlobServiceClient(new Uri(serviceUri), credential, options);
});
// Profile Picture Storage
builder.Services.AddSingleton<IProfilePictureStorage, ProfilePictureStorage>();
// Book Content Storage
builder.Services.AddSingleton<BookContentStorage>();
builder.Services.AddScoped<AvailableBookCatalog>();
builder.Services.AddScoped<RecommendationService>();

builder.Services.AddHttpClient("BookEmbeddings", client =>
    client.Timeout = TimeSpan.FromSeconds(45));

builder.Services.AddSingleton<OpenAiBookEmbeddings>();
builder.Services.AddScoped<BookDiscoveryService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    app.UseSwaggerUI(Options =>
    {
        Options.SwaggerEndpoint("/openapi/v1.json", "Open Api v1");
    });
}

app.UseHttpsRedirection();

// Provide a server UTC sample so clients can validate expiry independently of device time.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Server-Time-Unix-Ms"] =
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Task.CompletedTask;
    });
    await next();
});

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

//await DatabaseInitializer.InitializeAsync(app.Services);
// Temporary local workaround: skip migrations and seed data.
if (!(app.Environment.IsDevelopment()
    && app.Configuration.GetValue<bool>("Database:SkipInitialization")))
{
    await DatabaseInitializer.InitializeAsync(app.Services);
}

app.Run();
