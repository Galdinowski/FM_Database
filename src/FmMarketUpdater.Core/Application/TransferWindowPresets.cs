namespace FmMarketUpdater.Core.Application;

public sealed record TransferWindowPreset(
    string Id,
    string Region,
    string Label,
    DateOnly From,
    DateOnly To,
    string Note);

public static class TransferWindowPresets
{
    public static IReadOnlyList<TransferWindowPreset> All { get; } =
    [
        new(
            "europa",
            "Europa",
            "Europa",
            new DateOnly(2026, 6, 15),
            new DateOnly(2026, 9, 15),
            "Big 5: Premier League 15/06–01/09; Itália 29/06–01/09; Espanha, Alemanha e França 01/07–01/09. Portugal até 15/09."),
        new(
            "arabe",
            "Mundo árabe",
            "Mundo árabe",
            new DateOnly(2026, 7, 22),
            new DateOnly(2026, 10, 12),
            "Arábia Saudita 22/07–12/10. Catar fecha 03/09; Emirados 28/09."),
        new(
            "sul-americana",
            "América do Sul",
            "América do Sul",
            new DateOnly(2026, 7, 9),
            new DateOnly(2026, 9, 11),
            "Argentina (FIFA) 09/07–02/09. Brasil 2ª janela CBF 20/07–11/09.")
    ];
}
