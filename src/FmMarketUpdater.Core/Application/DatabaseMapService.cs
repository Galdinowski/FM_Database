using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public static class DatabaseMapJoiner
{
    public const string SameClub = "mesmo clube na database";

    public static DatabaseMapJoin Join(
        IReadOnlyList<FmMappedPlayer> players,
        IReadOnlyList<ExternalTransfer> transfers,
        IReadOnlyList<FmMappedClub> clubs)
    {
        var clubIndex = LiveClubIndex.Create(clubs);
        var playerIndex = LivePlayerIndex.Create(players);
        var changes = new List<ClubChange>();
        var rows = new List<DatabaseMapRow>();
        var seen = new HashSet<long>();
        var clubsByName = new Dictionary<string, NamedFmEntity?>(StringComparer.Ordinal);
        NamedFmEntity? ResolveClub(string? name)
        {
            var key = name ?? "";
            if (clubsByName.TryGetValue(key, out var found))
                return found;
            found = clubIndex.Resolve(name);
            clubsByName[key] = found;
            return found;
        }

        var ambiguous = 0;
        var unmatched = 0;
        var unresolved = 0;
        foreach (var transfer in transfers.OrderByDescending(transfer => transfer.Date ?? DateOnly.MinValue))
        {
            var from = ResolveClub(transfer.From?.Name);
            var to = ResolveClub(transfer.To?.Name);
            var hit = playerIndex.Find(transfer.PlayerName, from?.Id.ShortId, to?.Id.ShortId);
            if (hit.Player is null)
            {
                if (hit.Ambiguous)
                {
                    ambiguous++;
                    rows.Add(Row(transfer, transfer.PlayerName, null, transfer.From?.Name, transfer.To?.Name, "nome ambíguo na database"));
                }
                else
                {
                    unmatched++;
                    rows.Add(Row(transfer, transfer.PlayerName, null, transfer.From?.Name, transfer.To?.Name, "sem jogador na database"));
                }

                continue;
            }

            var player = hit.Player;
            if (!seen.Add(player.Uid))
            {
                rows.Add(Row(transfer, DisplayName(player), player.Uid, transfer.From?.Name, transfer.To?.Name, "já coberto por transferência mais recente"));
                continue;
            }

            if (from is not null && to is null && ClubNames.IsRelease(NameNormalizer.Normalize(transfer.To?.Name)))
            {
                changes.Add(new ClubChange(FmId.FromShort(player.Uid), from.Id, default, ReleaseContract: true));
                rows.Add(Row(transfer, DisplayName(player), player.Uid, from.Name, "sem clube", "exportado"));
                continue;
            }

            if (from is null || to is null)
            {
                unresolved++;
                rows.Add(Row(
                    transfer,
                    DisplayName(player),
                    player.Uid,
                    transfer.From?.Name,
                    transfer.To?.Name,
                    "clube FM não resolvido"));
                continue;
            }

            if (from.Id.ShortId == to.Id.ShortId)
            {
                rows.Add(Row(transfer, DisplayName(player), player.Uid, from.Name, to.Name, SameClub));
                continue;
            }

            changes.Add(new ClubChange(FmId.FromShort(player.Uid), from.Id, to.Id));
            rows.Add(Row(transfer, DisplayName(player), player.Uid, from.Name, to.Name, "exportado"));
        }

        static DatabaseMapRow Row(ExternalTransfer transfer, string player, long? uid, string? fromClub, string? toClub, string outcome) =>
            new(player, uid, fromClub, toClub, outcome, transfer.Date, transfer.LeagueName);

        return new DatabaseMapJoin(playerIndex.Named, changes, ambiguous, unmatched, unresolved, rows);
    }

    public static bool IsNamedActual(FmMappedPlayer player)
    {
        if (player.Uid <= 0)
            return false;
        if (!player.Type.Contains("ACTUAL_PLAYER", StringComparison.Ordinal))
            return false;
        return DisplayName(player).Any(char.IsLetter);
    }

    public static string DisplayName(FmMappedPlayer player)
    {
        var legal = string.Join(' ', new[] { player.FirstName, player.LastName }.Where(part => !string.IsNullOrWhiteSpace(part))).Trim();
        var common = (player.CommonName ?? "").Trim();
        if (common.Length == 0)
            return legal;
        if (legal.Length == 0)
            return common;
        if (NameNormalizer.Normalize(common) == NameNormalizer.Normalize(legal))
            return legal;
        return $"{common} ({legal})";
    }

    public static string LegalName(FmMappedPlayer player) =>
        string.Join(' ', new[] { player.FirstName, player.LastName }.Where(part => !string.IsNullOrWhiteSpace(part))).Trim();
}

public sealed record DatabaseMapJoin(
    int PlayersNamed,
    IReadOnlyList<ClubChange> Changes,
    int Ambiguous,
    int Unmatched,
    int ClubsUnresolved,
    IReadOnlyList<DatabaseMapRow> Rows);

public sealed class LiveClubIndex
{
    private readonly Dictionary<string, List<FmMappedClub>> _byName;
    private readonly Dictionary<string, List<FmMappedClub>> _bySimple;
    private readonly Dictionary<string, List<FmMappedClub>> _byToken;
    private readonly Dictionary<long, string[]> _tokens;

    private LiveClubIndex(
        Dictionary<string, List<FmMappedClub>> byName,
        Dictionary<string, List<FmMappedClub>> bySimple,
        Dictionary<string, List<FmMappedClub>> byToken,
        Dictionary<long, string[]> tokens)
    {
        _byName = byName;
        _bySimple = bySimple;
        _byToken = byToken;
        _tokens = tokens;
    }

    public static LiveClubIndex Create(IReadOnlyList<FmMappedClub> clubs)
    {
        var byName = new Dictionary<string, List<FmMappedClub>>(StringComparer.Ordinal);
        var bySimple = new Dictionary<string, List<FmMappedClub>>(StringComparer.Ordinal);
        var byToken = new Dictionary<string, List<FmMappedClub>>(StringComparer.Ordinal);
        var tokens = new Dictionary<long, string[]>();
        foreach (var club in clubs)
        {
            if (club.Uid <= 0 || club.Women)
                continue;
            Index(byName, club, club.FullName);
            Index(byName, club, club.ShortName);
            IndexSimple(bySimple, byToken, tokens, club, club.FullName);
            IndexSimple(bySimple, byToken, tokens, club, club.ShortName);
        }

        return new LiveClubIndex(byName, bySimple, byToken, tokens);
    }

    public NamedFmEntity? Resolve(string? name)
    {
        var key = NameNormalizer.Normalize(name);
        if (key.Length == 0 || ClubNames.IsVacant(key))
            return null;
        if (_byName.TryGetValue(key, out var exact))
            return Entity(Pick(exact));

        var simple = ClubNames.Simplify(key);
        if (simple.Length > 0 && _bySimple.TryGetValue(simple, out var simplified))
            return Entity(Pick(simplified));

        var aliased = new List<FmMappedClub>();
        foreach (var alias in ClubNames.Expand(simple.Length > 0 ? simple : key))
        {
            if (_bySimple.TryGetValue(alias, out var hits))
                aliased.AddRange(hits);
        }

        if (aliased.Count > 0)
            return Entity(Pick(aliased));

        return Entity(Contain(simple.Length > 0 ? simple : key));
    }

    private FmMappedClub? Contain(string simple)
    {
        var query = ClubNames.Meaningful(simple);
        if (query.Length == 0 || (query.Length == 1 && query[0].Length < 5))
            return null;

        var hits = new List<FmMappedClub>();
        if (Seed(query) is { } seed)
        {
            foreach (var club in seed)
            {
                if (_tokens.TryGetValue(club.Uid, out var clubTokens) && ClubNames.ContainsAll(clubTokens, query))
                    hits.Add(club);
            }
        }

        if (DistinctByUid(hits).Count > 1)
            return null;

        if (EndSeed(query) is { } ends)
        {
            foreach (var club in ends)
            {
                if (_tokens.TryGetValue(club.Uid, out var clubTokens) && ClubNames.ClubInside(clubTokens, query))
                    hits.Add(club);
            }
        }

        var distinct = DistinctByUid(hits);
        return distinct.Count == 1 ? distinct[0] : null;
    }

    private List<FmMappedClub>? Seed(string[] query)
    {
        List<FmMappedClub>? seed = null;
        foreach (var token in query)
        {
            if (!_byToken.TryGetValue(token, out var list))
                return null;
            if (seed is null || list.Count < seed.Count)
                seed = list;
        }

        return seed;
    }

    private List<FmMappedClub>? EndSeed(string[] query)
    {
        List<FmMappedClub>? seed = null;
        foreach (var token in new[] { query[0], query[^1] })
        {
            if (!_byToken.TryGetValue(token, out var list))
                continue;
            if (seed is null || list.Count < seed.Count)
                seed = list;
        }

        return seed;
    }

    private static NamedFmEntity? Entity(FmMappedClub? club)
    {
        if (club is null)
            return null;
        var label = string.IsNullOrWhiteSpace(club.ShortName) ? club.FullName : club.ShortName;
        return new NamedFmEntity(label, FmId.FromShort(club.Uid), "men");
    }

    private static void IndexSimple(
        Dictionary<string, List<FmMappedClub>> bySimple,
        Dictionary<string, List<FmMappedClub>> byToken,
        Dictionary<long, string[]> tokensOf,
        FmMappedClub club,
        string? name)
    {
        var simple = ClubNames.Simplify(NameNormalizer.Normalize(name));
        if (simple.Length == 0)
            return;
        Index(bySimple, club, simple);
        var tokens = ClubNames.Meaningful(simple);
        if (tokensOf.TryGetValue(club.Uid, out var existing))
            tokens = existing.Union(tokens, StringComparer.Ordinal).ToArray();
        tokensOf[club.Uid] = tokens;
        foreach (var token in tokens)
            Index(byToken, club, token);
    }

    private static FmMappedClub? Pick(List<FmMappedClub> hits)
    {
        var distinct = DistinctByUid(hits);
        if (distinct.Count == 1)
            return distinct[0];

        var best = 0;
        FmMappedClub? winner = null;
        var tied = false;
        foreach (var club in distinct)
        {
            if (club.Reputation < best)
                continue;
            if (club.Reputation == best)
            {
                tied = winner is not null;
                continue;
            }

            best = club.Reputation;
            winner = club;
            tied = false;
        }

        return !tied && best > 0 ? winner : null;
    }

    private static List<FmMappedClub> DistinctByUid(List<FmMappedClub> hits)
    {
        var seen = new HashSet<long>();
        var distinct = new List<FmMappedClub>(hits.Count);
        foreach (var club in hits)
        {
            if (seen.Add(club.Uid))
                distinct.Add(club);
        }

        return distinct;
    }

    private static void Index(Dictionary<string, List<FmMappedClub>> byName, FmMappedClub club, string? name)
    {
        var key = NameNormalizer.Normalize(name);
        if (key.Length == 0)
            return;
        if (!byName.TryGetValue(key, out var list))
        {
            list = [];
            byName[key] = list;
        }

        if (list.Exists(existing => existing.Uid == club.Uid))
            return;
        list.Add(club);
    }
}

public readonly record struct PlayerLookup(FmMappedPlayer? Player, bool Ambiguous)
{
    public static PlayerLookup None { get; } = new(null, false);

    public static PlayerLookup Tie { get; } = new(null, true);

    public static PlayerLookup One(FmMappedPlayer player) => new(player, false);
}

public sealed class LivePlayerIndex
{
    private readonly Dictionary<string, List<FmMappedPlayer>> _exact = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<PlayerEntry>> _tokens = new(StringComparer.Ordinal);
    private readonly Dictionary<long, List<PlayerEntry>> _byClub = new();

    public int Named { get; private set; }

    public static LivePlayerIndex Create(IReadOnlyList<FmMappedPlayer> players)
    {
        var index = new LivePlayerIndex();
        foreach (var player in players)
        {
            if (!DatabaseMapJoiner.IsNamedActual(player))
                continue;
            index.Named++;
            index.Add(player);
        }

        return index;
    }

    public PlayerLookup Find(string? name, long? fromClub, long? toClub)
    {
        var key = NameNormalizer.Normalize(name);
        if (key.Length == 0)
            return PlayerLookup.None;
        if (fromClub is > 0 && AtOrigin(key, fromClub.Value) is { } origin)
            return origin;
        if (_exact.TryGetValue(key, out var exact))
            return Choose(exact, fromClub, toClub);

        var query = PlayerNames.Words(key);
        if (query.Length < 2)
            return PlayerLookup.None;

        var forward = new List<FmMappedPlayer>();
        if (Seed(query) is { } seed)
            Collect(forward, seed, query, shorter: false);
        if (forward.Count > 0)
            return Choose(forward, fromClub, toClub);

        var reverse = new List<FmMappedPlayer>();
        if (EndSeed(query) is { } ends)
            Collect(reverse, ends, query, shorter: true);
        return Choose(reverse, fromClub, toClub);
    }

    private void Add(FmMappedPlayer player)
    {
        var legal = DatabaseMapJoiner.LegalName(player);
        var ordered = PlayerNames.Words(NameNormalizer.Normalize(legal));
        var tokens = new HashSet<string>(ordered, StringComparer.Ordinal);
        foreach (var word in PlayerNames.Words(NameNormalizer.Normalize(player.CommonName)))
            tokens.Add(word);
        var entry = new PlayerEntry(player, ordered, tokens);
        AddExact(legal, player);
        AddExact(player.CommonName, player);
        foreach (var word in tokens)
            AddKey(word, player);
        foreach (var word in tokens)
            AddToken(word, entry);
        if (player.ClubUid > 0)
            AddClub(player.ClubUid, entry);
    }

    private PlayerLookup? AtOrigin(string key, long clubId)
    {
        var query = PlayerNames.Words(key);
        if (query.Length < 2 || !_byClub.TryGetValue(clubId, out var squad))
            return null;

        var first = query[0];
        var last = query[^1];
        var exact = new List<FmMappedPlayer>();
        var variation = new List<FmMappedPlayer>();
        foreach (var entry in squad)
        {
            if (!FirstAndLast(entry.Player, first, last))
                continue;
            if (IsExactName(entry.Player, key))
                exact.Add(entry.Player);
            else
                variation.Add(entry.Player);
        }

        var chosen = exact.Count > 0 ? exact : variation;
        return chosen.Count switch
        {
            0 => null,
            1 => PlayerLookup.One(chosen[0]),
            _ => PlayerLookup.Tie
        };
    }

    private static bool IsExactName(FmMappedPlayer player, string key)
    {
        if (NameNormalizer.Normalize(DatabaseMapJoiner.LegalName(player)) == key)
            return true;
        var common = NameNormalizer.Normalize(player.CommonName);
        return common.Length > 0 && common == key;
    }

    private static bool FirstAndLast(FmMappedPlayer player, string first, string last)
    {
        var given = PlayerNames.Words(NameNormalizer.Normalize(player.FirstName));
        var family = PlayerNames.Words(NameNormalizer.Normalize(player.LastName));
        if (given.Length > 0 && family.Length > 0 && given[0] == first && family[^1] == last)
            return true;

        var legal = PlayerNames.Words(NameNormalizer.Normalize(DatabaseMapJoiner.LegalName(player)));
        if (legal.Length >= 2 && legal[0] == first && legal[^1] == last)
            return true;

        var common = PlayerNames.Words(NameNormalizer.Normalize(player.CommonName));
        return common.Length >= 2 && common[0] == first && common[^1] == last;
    }

    private void AddClub(long clubId, PlayerEntry entry)
    {
        if (!_byClub.TryGetValue(clubId, out var squad))
        {
            squad = [];
            _byClub[clubId] = squad;
        }

        if (!squad.Exists(item => item.Player.Uid == entry.Player.Uid))
            squad.Add(entry);
    }

    private void AddExact(string? raw, FmMappedPlayer player)
    {
        var key = NameNormalizer.Normalize(raw);
        if (key.Length >= 2)
            AddKey(key, player);
    }

    private void AddKey(string key, FmMappedPlayer player)
    {
        if (!_exact.TryGetValue(key, out var list))
        {
            list = [];
            _exact[key] = list;
        }

        if (!list.Exists(item => item.Uid == player.Uid))
            list.Add(player);
    }

    private void AddToken(string token, PlayerEntry entry)
    {
        if (!_tokens.TryGetValue(token, out var list))
        {
            list = [];
            _tokens[token] = list;
        }

        if (!list.Exists(item => item.Player.Uid == entry.Player.Uid))
            list.Add(entry);
    }

    private List<PlayerEntry>? Seed(string[] query)
    {
        List<PlayerEntry>? seed = null;
        foreach (var token in query)
        {
            if (!_tokens.TryGetValue(token, out var list))
                return null;
            if (seed is null || list.Count < seed.Count)
                seed = list;
        }

        return seed;
    }

    private List<PlayerEntry>? EndSeed(string[] query)
    {
        List<PlayerEntry>? seed = null;
        foreach (var token in new[] { query[0], query[^1] })
        {
            if (!_tokens.TryGetValue(token, out var list))
                continue;
            if (seed is null || list.Count < seed.Count)
                seed = list;
        }

        return seed;
    }

    private static void Collect(List<FmMappedPlayer> hits, List<PlayerEntry> seed, string[] query, bool shorter)
    {
        var seen = new HashSet<long>();
        foreach (var entry in seed)
        {
            if (!seen.Add(entry.Player.Uid))
                continue;
            var match = shorter
                ? PlayerNames.Shorter(entry.Ordered, query)
                : PlayerNames.ContainsAll(entry.Tokens, query);
            if (match)
                hits.Add(entry.Player);
        }
    }

    private static PlayerLookup Choose(List<FmMappedPlayer> hits, long? fromClub, long? toClub)
    {
        var distinct = new List<FmMappedPlayer>();
        var seen = new HashSet<long>();
        foreach (var hit in hits)
        {
            if (seen.Add(hit.Uid))
                distinct.Add(hit);
        }

        if (distinct.Count == 0)
            return PlayerLookup.None;
        if (distinct.Count == 1)
            return PlayerLookup.One(distinct[0]);

        var clubs = new HashSet<long>();
        if (fromClub is > 0)
            clubs.Add(fromClub.Value);
        if (toClub is > 0)
            clubs.Add(toClub.Value);
        if (clubs.Count == 0)
            return PlayerLookup.Tie;

        var atClub = new List<FmMappedPlayer>();
        foreach (var player in distinct)
        {
            if (player.ClubUid > 0 && clubs.Contains(player.ClubUid))
                atClub.Add(player);
        }

        return atClub.Count == 1 ? PlayerLookup.One(atClub[0]) : PlayerLookup.Tie;
    }

    private sealed class PlayerEntry(FmMappedPlayer player, string[] ordered, HashSet<string> tokens)
    {
        public FmMappedPlayer Player { get; } = player;
        public string[] Ordered { get; } = ordered;
        public HashSet<string> Tokens { get; } = tokens;
    }
}

static class PlayerNames
{
    private static readonly HashSet<string> Particles = new(StringComparer.Ordinal)
    {
        "da", "de", "do", "dos", "das", "del", "della", "di", "du",
        "van", "von", "der", "den", "ten", "ter", "la", "le", "el",
        "y", "e", "of", "the", "st", "saint", "bin", "ibn"
    };

    public static string[] Words(string normalized)
    {
        if (normalized.Length == 0)
            return [];
        var words = new List<string>();
        foreach (var token in normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length >= 3 && !Particles.Contains(token))
                words.Add(token);
        }

        return words.ToArray();
    }

    public static bool ContainsAll(HashSet<string> haystack, string[] needles)
    {
        foreach (var needle in needles)
        {
            if (!haystack.Contains(needle))
                return false;
        }

        return true;
    }

    public static bool Shorter(string[] legal, string[] query)
    {
        if (legal.Length < 2 || query.Length - legal.Length != 1)
            return false;
        if (legal[0] != query[0] || legal[^1] != query[^1])
            return false;
        var querySet = new HashSet<string>(query, StringComparer.Ordinal);
        foreach (var token in legal)
        {
            if (!querySet.Contains(token))
                return false;
        }

        return true;
    }
}

static class ClubNames
{
    private static readonly HashSet<string> Legal = new(StringComparer.Ordinal)
    {
        "fc", "cf", "sc", "ec", "ac", "afc", "fk", "sk", "sv", "cd", "rc", "ca", "se",
        "cfc", "scr", "cp", "ud", "sd", "rfc", "bsc", "tsg", "vfb", "vfl", "osc", "rsc"
    };

    private static readonly Dictionary<string, string[]> Aliases = BuildAliases();

    public static bool IsRelease(string key) => key is
        "no team" or "without club" or "without team" or "sem clube" or "sem time" or
        "free agent" or "free" or "livre";

    public static bool IsVacant(string key) => IsRelease(key) || key is "retired" or "unknown" or "none" or "n a";

    public static string Simplify(string normalized)
    {
        if (normalized.Length == 0)
            return "";
        var tokens = Fold(normalized).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        StripYouth(tokens);
        StripLegal(tokens);
        return string.Join(' ', tokens);
    }

    public static string[] Meaningful(string simple)
    {
        if (simple.Length == 0)
            return [];
        var tokens = new List<string>();
        foreach (var token in simple.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length >= 3 && !Legal.Contains(token))
                tokens.Add(token);
        }

        return tokens.ToArray();
    }

    public static IEnumerable<string> Expand(string simple)
    {
        if (Aliases.TryGetValue(simple, out var extra))
            return extra;
        return [];
    }

    public static bool ContainsAll(string[] haystack, string[] needles)
    {
        var set = new HashSet<string>(haystack, StringComparer.Ordinal);
        foreach (var needle in needles)
        {
            if (!set.Contains(needle))
                return false;
        }

        return true;
    }

    public static bool ClubInside(string[] club, string[] query)
    {
        if (club.Length == 0 || club.Length >= query.Length)
            return false;
        if (club.Length == 1 && club[0].Length < 5)
            return false;
        var set = new HashSet<string>(query, StringComparer.Ordinal);
        foreach (var token in club)
        {
            if (!set.Contains(token))
                return false;
        }

        return true;
    }

    private static string Fold(string value) =>
        value
            .Replace("ø", "o", StringComparison.Ordinal)
            .Replace("æ", "ae", StringComparison.Ordinal)
            .Replace("å", "a", StringComparison.Ordinal)
            .Replace("ð", "d", StringComparison.Ordinal)
            .Replace("þ", "th", StringComparison.Ordinal)
            .Replace("ł", "l", StringComparison.Ordinal)
            .Replace("đ", "d", StringComparison.Ordinal)
            .Replace("œ", "oe", StringComparison.Ordinal)
            .Replace("ß", "ss", StringComparison.Ordinal);

    private static void StripYouth(List<string> tokens)
    {
        while (tokens.Count > 1)
        {
            var last = tokens[^1];
            if (last is "b" or "ii" or "iii" or "reserves" or "reserve" or "reservas")
            {
                tokens.RemoveAt(tokens.Count - 1);
                continue;
            }

            if (last.Length is 3 or 4 && last[0] == 'u' && int.TryParse(last.AsSpan(1), out var age) && age is >= 15 and <= 23)
            {
                tokens.RemoveAt(tokens.Count - 1);
                continue;
            }

            if (tokens.Count > 2 && int.TryParse(last, out var subAge) && subAge is >= 15 and <= 23 && tokens[^2] is "u" or "sub")
            {
                tokens.RemoveAt(tokens.Count - 1);
                tokens.RemoveAt(tokens.Count - 1);
                continue;
            }

            break;
        }
    }

    private static void StripLegal(List<string> tokens)
    {
        var changed = true;
        while (changed && tokens.Count > 1)
        {
            changed = false;
            if (Legal.Contains(tokens[0]))
            {
                tokens.RemoveAt(0);
                changed = true;
            }

            if (tokens.Count > 1 && Legal.Contains(tokens[^1]))
            {
                tokens.RemoveAt(tokens.Count - 1);
                changed = true;
            }
        }
    }

    private static Dictionary<string, string[]> BuildAliases()
    {
        string[][] groups =
        [
            ["kobenhavn", "copenhagen", "copenhaga", "kopenhagen"],
            ["wolves", "wolverhampton"]
        ];
        var map = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            foreach (var name in group)
                map[name] = group.Where(item => !string.Equals(item, name, StringComparison.Ordinal)).ToArray();
        }

        return map;
    }
}

public sealed class DatabaseMapService : IDatabaseMapService
{
    private readonly ISavedDatabaseArchive _databases;
    private readonly ITransferSearchService _search;
    private readonly IEditorXmlExporter _exporter;
    private readonly IReviewArchive _reviews;

    public DatabaseMapService(
        ISavedDatabaseArchive databases,
        ITransferSearchService search,
        IEditorXmlExporter exporter,
        IReviewArchive reviews)
    {
        _databases = databases;
        _search = search;
        _exporter = exporter;
        _reviews = reviews;
    }

    public async Task<DatabaseMapResult> MapAsync(string? source, long? databaseId, CancellationToken cancellationToken)
    {
        var saved = await LoadAsync(databaseId, cancellationToken);
        IReadOnlyList<ExternalTransfer> transfers = [];
        DateOnly? from = null;
        DateOnly? to = null;
        string? transferError = null;
        try
        {
            var page = await _search.ListAllAsync(
                new TransferSearchQuery(source, null, null, null),
                cancellationToken);
            transfers = page.Items;
            from = page.DateFrom;
            to = page.DateTo;
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException)
        {
            transferError = ex.Message;
        }

        var join = DatabaseMapJoiner.Join(saved.Snapshot.Players, transfers, saved.Snapshot.Clubs);
        return Finish(saved, transfers, from, to, transferError, join);
    }

    public async Task<DatabaseMapResult> MapReviewAsync(long reviewId, long? databaseId, CancellationToken cancellationToken)
    {
        var transfers = await _reviews.TransfersAsync(reviewId, cancellationToken);
        var saved = await LoadAsync(databaseId, cancellationToken);
        var join = DatabaseMapJoiner.Join(saved.Snapshot.Players, transfers, saved.Snapshot.Clubs);
        return Finish(saved, transfers, null, null, null, join);
    }

    private Task<SavedDatabaseSnapshot> LoadAsync(long? databaseId, CancellationToken cancellationToken) =>
        _databases.OpenAsync(databaseId, cancellationToken);

    private DatabaseMapResult Finish(
        SavedDatabaseSnapshot saved,
        IReadOnlyList<ExternalTransfer> transfers,
        DateOnly? from,
        DateOnly? to,
        string? transferError,
        DatabaseMapJoin join)
    {
        var snapshot = saved.Snapshot;
        string? xml = null;
        if (join.Changes.Count > 0)
            xml = _exporter.ExportClubChanges(join.Changes, DateTimeOffset.Now);
        return new DatabaseMapResult(
            snapshot.FileVersion,
            snapshot.ProductVersion,
            snapshot.Sha256,
            snapshot.PersonCount,
            join.PlayersNamed,
            transfers.Count,
            from,
            to,
            join.Changes.Count,
            join.Ambiguous,
            join.Unmatched,
            join.ClubsUnresolved,
            transferError,
            xml,
            join.Rows,
            saved.Database.Id,
            saved.Database.Label);
    }
}
