using AspNetCoreRateLimit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.Tokens;
using MiniCommerce.ApiGateway;
using Serilog;
using System.Text;
using Yarp.ReverseProxy.Configuration;

var builder = WebApplication.CreateBuilder(args);

// ------------------ Logging ------------------
builder.Host.UseSerilog((ctx, lc) => lc
    .WriteTo.Console()
    .MinimumLevel.Debug() // enable debug
    .ReadFrom.Configuration(ctx.Configuration));


// ------------------ Configuration ------------------
var configuration = builder.Configuration;
var jwtSettings = configuration.GetSection("JwtSettings").Get<JwtSettings>() ?? new JwtSettings();
builder.Services.AddSingleton(jwtSettings);

// ------------------ CORS ------------------
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("ClientCorsPolicy", policy =>
    {
        policy
            .WithOrigins(allowedOrigins!)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// ------------------ Rate Limiting ------------------
builder.Services.AddMemoryCache();
builder.Services.Configure<IpRateLimitOptions>(configuration.GetSection("IpRateLimiting"));
builder.Services.AddSingleton<IIpPolicyStore, MemoryCacheIpPolicyStore>();
builder.Services.AddSingleton<IRateLimitCounterStore, MemoryCacheRateLimitCounterStore>();
builder.Services.AddSingleton<IRateLimitConfiguration, RateLimitConfiguration>();
builder.Services.AddInMemoryRateLimiting();

// ------------------ JWT Authentication ------------------
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings.Issuer,
        ValidAudience = jwtSettings.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Secret)),
        ClockSkew = TimeSpan.Zero
    };
});

// ------------------ Reverse Proxy ------------------
builder.Services.AddReverseProxy()
    .LoadFromConfig(configuration.GetSection("ReverseProxy"));


// ------------------ Swagger ------------------
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// ------------------ Authorization ------------------
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireClaim("role", "Admin"));
    options.AddPolicy("CustomerOnly", policy => policy.RequireClaim("role", "Customer"));
});

var app = builder.Build();

// ------------------ Middlewares ------------------
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors("ClientCorsPolicy");


app.UseIpRateLimiting();
app.UseAuthentication();
app.UseAuthorization();

//app.MapReverseProxy();

app.MapReverseProxy(proxyPipeline =>
{

    proxyPipeline.Use(async (context, next) =>
    {
        var path = context.Request.Path;

        context.Request.Headers.TryGetValue("Authorization", out var authHeader);
        if (!StringValues.IsNullOrEmpty(authHeader))
        {
            context.Items["Yarp.ReverseProxy.AdditionalRequestHeaders"] =
                new Dictionary<string, string>
                {
                    { "Authorization", authHeader! }
                };
        }

        // Admin check
        if (path.StartsWithSegments("/admin") &&
            !context.User.HasClaim("role", "Admin"))
        {
            context.Response.StatusCode = 403;
            await context.Response.WriteAsync("Forbidden: Admins only");
            return;
        }

        await next();
    });
});



app.Run();