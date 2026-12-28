namespace MiniMon;

/// <summary>
/// What is done with a picture that was found: opened, its background taken away, what's empty around it cut off, and made as small as MiniMon needs it.
/// It runs in the closed-off helper.
/// </summary>
internal static class PictureWork
{
    /// <summary>What it's asked for. <see cref="Whole"/>: just opened, for a photo of which MiniMon knows what's where.</summary>
    public const byte Ready = 0, CutOrRefuse = 1, CutOrKeep = 2, Whole = 3;

    /// <summary>The longer side of what's kept, in pixels: enough for a picture five times as large as those of the ready-made design.</summary>
    public const int MostSide = 1000;

    /// <param name="What">What became of it: "cut", "clear" (it had no background), or "kept" (one that MiniMon can't take away, but the user wants this picture).</param>
    /// <param name="Sure">Whether the edge was easy to see all around.</param>
    public sealed record Cut(Pixels? Picture, string What, bool Sure);

    /// <summary>The work, as it's asked of the helper.</summary>
    public static PictureHelper.Answer Do(byte what, byte[] file)
    {
        if (what == Ready)
            return new(null, "ready");
        if (what == Whole)
            return new(PictureFile.Read(file).Within(MostSide), "kept 1");
        var cut = Do(file, what == CutOrKeep);
        return new(cut.Picture, $"{cut.What} {(cut.Sure ? 1 : 0)}");
    }

    public static Cut Read(PictureHelper.Answer answer)
    {
        var said = answer.Text.Split(' ');
        return said is ["cut" or "clear" or "kept" or "photo", "0" or "1"] ? new(answer.Picture, said[0], said[1] == "1") : throw new InvalidDataException(answer.Text);
    }

    public static Cut Do(byte[] file, bool keep)
    {
        var c = new CutOut(PictureFile.Read(file));
        if (c.Kind is CutOut.Backdrop.Photo or CutOut.Backdrop.Checkered)
            return keep ? new(c.Source.Within(MostSide), "kept", true) : new(null, "photo", false);
        var r = c.Cut();
        if (r.Where.Width < 24 || r.Where.Height < 24)
            return keep ? new(c.Source.Within(MostSide), "kept", true) : new(null, "photo", false);
        return new(r.Picture.Part(r.Where).Within(MostSide), c.Kind == CutOut.Backdrop.Clear ? "clear" : "cut", r.Doubts.Count == 0);
    }
}
