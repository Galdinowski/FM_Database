using FmMarketUpdater.Core;
using FmMarketUpdater.Core.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Features;

namespace FmMarketUpdater.Api.Hosting;

public static class ApiHostingExtensions
{
    private const long MaxUploadBytes = 90L * 1024 * 1024;

    public static WebApplicationBuilder AddApi(this WebApplicationBuilder builder)
    {
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();
        builder.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy => policy
                .AllowAnyHeader()
                .AllowAnyMethod()
                .WithOrigins("http://localhost:5173", "http://127.0.0.1:5173"));
        });
        builder.Services.AddFmMarketUpdater(builder.Configuration);

        builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = MaxUploadBytes);
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = MaxUploadBytes);
        return builder;
    }

    public static WebApplication EnsureDatabaseSchema(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        AppSchema.Ensure(db);
        return app;
    }
}
