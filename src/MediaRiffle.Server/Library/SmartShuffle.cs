namespace MediaRiffle.Server.Library;

/// <summary>
/// What one user's history says about a file: how much of it they got through (0-1, summed over <paramref name="Times"/>
/// plays), when they last played it, and whether it's in their Favorites.
/// </summary>
public readonly record struct Listening(double CompletionSum, int Times, DateTime? LastUtc, bool Favorite);

/// <summary>
/// A shuffle that remembers, as in Media Library Manager: what the user plays through comes up more, what they skip
/// less, what they just played hardly at all, and what they never played first. Songs by one artist are kept apart.
/// </summary>
public static class SmartShuffle
{
    public const double HalfLifeDays = 14;

    // An unplayed file counts as half played through, with the weight of two plays, so one skip doesn't sink it
    private const double PriorCompletion = 0.5, PriorTimes = 2;
    private const double MinWeight = 0.02, NeverPlayed = 1.5;
    private const int SpreadWindow = 8;

    /// <summary>The user's rating, 0-100, or null when there's nothing to go by.</summary>
    public static int? Rating(Listening x) => x.Times == 0 && !x.Favorite ? null : (int)Math.Round(Liking(x) * 100);

    /// <summary>How likely a file is to come up early, against the others.</summary>
    public static double Weight(Listening x, DateTime now)
    {
        var liking = Liking(x);
        var taste = 0.2 + 1.8 * liking * liking;
        var recency = x.LastUtc is { } last ? 1 - Math.Pow(0.5, Math.Max(0, (now - last).TotalDays) / HalfLifeDays) : NeverPlayed;
        return Math.Max(MinWeight, taste * recency);
    }

    /// <summary>All the items in a weighted random order, those of one group (an artist, a show) spread out.</summary>
    public static List<T> Order<T>(IEnumerable<T> items, Func<T, Listening> history, Func<T, string?> group, DateTime now, Random? random = null)
    {
        random ??= Random.Shared;
        // Efraimidis–Spirakis: sorting by -ln(u)/w draws without replacement by weight
        var list = items.Select(x => (Item: x, Key: -Math.Log(1 - random.NextDouble()) / Weight(history(x), now)))
            .OrderBy(x => x.Key).Select(x => x.Item).ToList();
        Spread(list, group);
        return list;
    }

    private static double Liking(Listening x)
    {
        var liking = (x.CompletionSum + PriorCompletion * PriorTimes) / (x.Times + PriorTimes);
        // A favorite counts for more, however it's been played
        return x.Favorite ? liking + (1 - liking) / 2 : liking;
    }

    /// <summary>Swaps an item whose group was among the last few with the nearest later one whose wasn't.</summary>
    private static void Spread<T>(List<T> list, Func<T, string?> group)
    {
        var recent = new Queue<string>();
        for (var i = 0; i < list.Count; i++)
        {
            if (Seen(list[i]))
            {
                var limit = Math.Min(list.Count, i + 1 + SpreadWindow * 4);
                for (var j = i + 1; j < limit; j++)
                {
                    if (Seen(list[j])) continue;
                    (list[i], list[j]) = (list[j], list[i]);
                    break;
                }
            }
            if (group(list[i]) is not { Length: > 0 } key) continue;
            recent.Enqueue(key);
            if (recent.Count > SpreadWindow) recent.Dequeue();
        }

        bool Seen(T x) => group(x) is { Length: > 0 } g && recent.Contains(g, StringComparer.OrdinalIgnoreCase);
    }
}
