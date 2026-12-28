namespace MiniMon;

/// <summary>
/// What a frame setup with pictures of the hardware makes do with in a window that's too small for all of it (see <see cref="FrameSetup.Flow"/>).
/// The pictures get smaller than the texts would let them, and only what matters most is left, large enough to be read.
/// </summary>
/// <param name="Name">What comes after the arrangement's name.</param>
/// <param name="Without">What's left out, a bit per <see cref="GridItem"/> (see <see cref="Modules.Mask"/>).</param>
/// <param name="MostPicture">The pictures are no larger than this, in percent (see <see cref="PictureLook"/>).</param>
/// <param name="LeastZoom">How small it all gets, to the standard size.</param>
internal sealed record Sparing(string Name, long Without, int MostPicture, float LeastZoom)
{
    /// <summary>The texts stop getting smaller here: the scale (see <see cref="Readout.Scale"/>) of the smallest window with everything in it.</summary>
    public float LeastText { get; init; }

    public bool LeavesOut(GridItem item) => (Without >> (int)item & 1) != 0;

    /// <summary>Whether a part is gone altogether.</summary>
    public bool LeavesOutPart => Enum.GetValues<GridItem>().Any(item => PictureSet.PartOf(item) is not null && LeavesOut(item));

    /// <summary>What's left of all there is to show.</summary>
    public Contents Of(Contents all) => all with
    {
        Without = all.Without | Without,
        Pictures = all.Pictures is { } pictures ? pictures with { Size = Math.Min(pictures.Size, MostPicture), Most = Math.Min(pictures.Most, MostPicture) } : null,
        Graphs = Without == 0 ? all.Graphs : default,
    };

    /// <summary>
    /// First the names go: the pictures say what it is, and a long name takes the most room. Then all but one value for each part, the one
    /// the user has made the largest, and a part that has none. Last, what's about no part: the status message, FPS, the network and the like.
    /// There's nothing to do without in a setup that has no pictures. A live motherboard just gets smaller: its readings are on it, and stay
    /// readable (see <see cref="BoardMap"/>).
    /// </summary>
    public static IEnumerable<Sparing> Of(Look look, Contents contents, Func<GridItem, bool> isShown)
    {
        var grid = look.Grid;
        if (!grid.On || contents.Pictures is not { } pictures)
            yield break;
        var items = Enumerable.Range(0, grid.Rows).SelectMany(grid.Boxes).SelectMany(b => b.Items).Where(i => isShown(i) && contents.Has(i)).ToList();
        if (pictures.IsLive && items.Contains(GridItem.BoardPicture))
            yield return new Sparing(" small", 0, int.MaxValue, 0.5f);
        if (pictures.IsLive || !grid.Flow)
            yield break;
        var pictured = items.Where(i => PictureSet.PartOf(i) is PicturePart part && pictures[part].Width > 0).Select(FrameSetup.PartOf).ToHashSet();
        if (pictured.Count == 0)
            yield break;
        bool IsName(GridItem item) => Look.NameIn(item) is not null;
        var names = items.Where(i => IsName(i) && pictured.Contains(FrameSetup.PartOf(i))).ToList();
        yield return new Sparing(" without names", Modules.Mask(names), 100, 0.5f);

        var main = items.Where(i => FrameSetup.PartOf(i) is not null && MainText(i) is not null).GroupBy(FrameSetup.PartOf)
            .ToDictionary(p => p.Key!.Value, p => p.OrderByDescending(i => look.FontOf(MainText(i)!.Value).Size).ThenBy(Order).First());
        var others = items.Where(i => FrameSetup.PartOf(i) is null).ToList();
        var less = items.Except(others).Where(i => FrameSetup.PartOf(i) is int part && (!main.TryGetValue(part, out var its)
            || i != its && PictureSet.PartOf(i) is null && !(IsName(i) && !pictured.Contains(part)))).ToList();
        if (others.Count > 0)
            yield return new Sparing(" with one value each", Modules.Mask(less), 90, 0.42f);
        yield return new Sparing(" with only that", Modules.Mask(less.Concat(others)), 90, 0.42f);
    }

    /// <summary>What can stand for a part on its own: its temperature, its load or its memory.</summary>
    internal static LookColor? MainText(GridItem item) => Order(item) < int.MaxValue && Enum.TryParse(item.ToString(), out LookColor what) ? what : null;

    private static int Order(GridItem item) => Drives.Kind(item) switch
    {
        GridItem.GpuTemp or GridItem.RamTemp or GridItem.CpuTemp or GridItem.Drive1Temp => 0,
        GridItem.GpuLoad or GridItem.CpuLoad => 1,
        GridItem.GpuFree or GridItem.RamFree or GridItem.Drive1Free => 2,
        GridItem.GpuMemory or GridItem.RamMemory or GridItem.Drive1Used => 3,
        GridItem.Drive1Load => 4,
        _ => int.MaxValue,
    };
}
