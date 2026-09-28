namespace FmMarketUpdater.Api.Endpoints;

public static class EndpointRegistration
{
    public static IEndpointRouteBuilder MapApiEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapSystemEndpoints();
        app.MapCatalogEndpoints();
        app.MapProviderDataEndpoints();
        app.MapTransferEndpoints();
        app.MapPublishedWindowEndpoints();
        app.MapReviewEndpoints();
        app.MapIdentityEndpoints();
        app.MapMatchEndpoints();
        app.MapExportEndpoints();
        app.MapDatabaseEndpoints();
        app.MapEditorEndpoints();
        app.MapFootballManagerEndpoints();
        return app;
    }
}
