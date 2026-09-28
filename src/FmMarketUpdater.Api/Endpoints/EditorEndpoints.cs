using FmMarketUpdater.Api.Contracts;
using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Api.Endpoints;

public static class EditorEndpoints
{
    public static IEndpointRouteBuilder MapEditorEndpoints(this IEndpointRouteBuilder app)
    {
        var editor = app.MapGroup("/editor").WithTags("Editor");
        editor.MapGet("/roster", async (bool? refresh, IFmLiveEditor players, CancellationToken cancellationToken) =>
            Results.Ok(await players.LoadRosterAsync(refresh == true, cancellationToken)));
        editor.MapGet("/players/{uid:long}", async (long uid, IFmLiveEditor players, CancellationToken cancellationToken) =>
            Results.Ok(await players.ReadAsync(PlayerUid(uid), cancellationToken)));
        editor.MapPut("/players/{uid:long}", async (long uid, EditorPlayerWriteRequest? request, IFmLiveEditor players, CancellationToken cancellationToken) =>
            Results.Ok(await players.WriteAsync(PlayerUid(uid), request.ToWrite(), cancellationToken)));
        editor.MapGet("/clubs/{uid:long}", async (long uid, IFmLiveEditor clubs, CancellationToken cancellationToken) =>
            Results.Ok(await clubs.ReadClubAsync(PlayerUid(uid), cancellationToken)));
        editor.MapPut("/clubs/{uid:long}", async (long uid, EditorClubWriteRequest? request, IFmLiveEditor clubs, CancellationToken cancellationToken) =>
            Results.Ok(await clubs.WriteClubAsync(PlayerUid(uid), request.ToClub(), cancellationToken)));
        return app;
    }

    private static uint PlayerUid(long uid)
    {
        if (uid is < 1 or > uint.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(uid), "O UID não cabe no identificador curto do FM.");
        return (uint)uid;
    }
}
