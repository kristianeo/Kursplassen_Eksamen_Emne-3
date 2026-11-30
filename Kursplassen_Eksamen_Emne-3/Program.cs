using System.Text;
using System.Text.Json.Serialization;
using Kursplassen_Eksamen_Emne_3;
using Kursplassen_Eksamen_Emne_3.Exceptions;
using Kursplassen_Eksamen_Emne_3.Handlers;
using Kursplassen_Eksamen_Emne_3.Models;
using Kursplassen_Eksamen_Emne_3.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

WebApplicationBuilder CreateBuilder(string[] strings)
{
    var builder = WebApplication.CreateBuilder(args);
    
    // Controllers and JSON
    builder.Services.AddControllers()
        .AddJsonOptions(options =>
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
    
    builder.Services.ConfigureHttpJsonOptions(options =>
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
    
    // OpenAPI and Swagger
    
    builder.Services.AddOpenApi(options =>
    {
        options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
        
        options.AddDocumentTransformer((document, context, cancellationToken) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            };
            
            return Task.CompletedTask;
        });
        
        options.AddOperationTransformer((operation, context, cancellationToken) =>
        {
            var metadata = context.Description.ActionDescriptor.EndpointMetadata;
            var requiresAuth = metadata.OfType<IAuthorizeData>().Any()
                               && !metadata.OfType<IAllowAnonymous>().Any();

            if (requiresAuth)
            {
                operation.Security =
                [
                    new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
                    }
                ];
                var roles = metadata.OfType<IAuthorizeData>()
                    .Select(a => a.Roles ?? a.Policy)
                    .Where(x => x is not null);
                operation.Description = $"Requires: {string.Join(", ", roles)}";
            }
            return Task.CompletedTask;
        });
    });
    
    // Database 
    var connectionString = builder.Configuration.GetConnectionString("Default")
                           ?? throw new InvalidOperationException("Connection string 'Default' not found.");

    builder.Services.AddDbContext<KursplassenDbContext>(options =>
        options.UseMySQL(connectionString));
    
    // Authentication
    builder.Services.AddAuthentication("Bearer")
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = builder.Configuration["Jwt:Issuer"],
                ValidateAudience = true,
                ValidAudience = builder.Configuration["Jwt:Audience"],
                ValidateLifetime = true,
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!))
            };
        });
    
    // Authorization
    builder.Services.AddAuthorizationBuilder()
        .AddPolicy("CourseOwner", policy => policy.AddRequirements(new CourseOwnerRequirement()))
        .AddPolicy("RegistrationOwner", policy =>
            policy.AddRequirements(new RegistrationOwnerRequirement()));
    
    builder.Services.AddScoped<IAuthorizationHandler, CourseOwnerHandler>();
    builder.Services.AddScoped<IAuthorizationHandler, RegistrationOwnerHandler>();
    builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, ExceptionAuthorizationResultHandler>();
    
    // Rate limiting

    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        
        options.AddFixedWindowLimiter("limit", opt =>
        {
            opt.PermitLimit = 10;
            opt.Window = TimeSpan.FromMinutes(1);
            opt.QueueLimit = 0;
        });
        
        options.OnRejected = async (context, cancellationToken) =>
        {
            context.HttpContext.Response.Headers.RetryAfter = "60";
            await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many requests",
                Detail = "Rate limit exceeded. Try again later."
            }, cancellationToken);
        };
    });
    
    // Error handling 
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
        builder.Services.AddProblemDetails();
        
    // Health checks
    builder.Services.AddHealthChecks()
        .AddDbContextCheck<KursplassenDbContext>();
    
    // Application services 
    builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
    builder.Services.AddScoped<IUserService, UserService>();
    builder.Services.AddScoped<ICourseService, CourseService>();
    builder.Services.AddScoped<IRegistrationService, RegistrationService>();
    
    return builder;
}

var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

// Request pipeline 
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
        options.SwaggerEndpoint("/openapi/v1.json", "Kursplassen API v1"));

    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<KursplassenDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();

    if (db.Database.IsRelational())
        await db.Database.MigrateAsync();
    else
        await db.Database.EnsureCreatedAsync();
    
    await DbSeeder.SeedAsync(db, hasher);
}

app.UseHttpsRedirection();

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();