using FmMarketUpdater.Api.Endpoints;
using FmMarketUpdater.Api.Hosting;
using FmMarketUpdater.Api.Middleware;

var builder = WebApplication.CreateBuilder(args);
builder.AddApi();

var app = builder.Build();
app.EnsureDatabaseSchema();

app.UseSwagger();
app.UseSwaggerUI();
app.UseCors();
app.UseApiExceptionMapping();

app.MapApiEndpoints();

app.Run();

public partial class Program;
