namespace MiniMon;

/// <summary>The fans in the graphics card's picture: where they are, and what they look like, for the live motherboard to turn them.</summary>
internal sealed partial class HardwarePictures
{
    private (string Id, IReadOnlyList<FanAt> Fans)? _cardFans;

    /// <summary>
    /// Where the fans are in the picture of the graphics card that's shown, in its own pixels. In MiniMon's drawing they're where it has drawn
    /// them; in a photo they're looked for (see <see cref="FanFinder"/>), once for each photo. None if there's no card, or none can be seen.
    /// </summary>
    public IReadOnlyList<FanAt> CardFans
    {
        get
        {
            var shown = ShownOf(PicturePart.Gpu);
            if (this[PicturePart.Gpu] is not { Kind: PictureKind.GraphicsCard } card || shown.Width <= 0)
                return [];
            if (_cardFans is var (id, ready) && id == shown.Id)
                return ready;
            IReadOnlyList<FanAt> fans = !PictureStore.IsId(shown.Id) ? Drawings.FansOf(card) : Source(shown.Id) is { } photo ? FanFinder.Find(photo) : [];
            _cardFans = (shown.Id, fans);
            return fans;
        }
    }

    /// <summary>
    /// A piece of a picture at the size it's shown in, as <see cref="Paint"/> draws it where the picture has its color, and where it
    /// hasn't: what turns in it is made of those. The colors are multiplied by alpha.
    /// </summary>
    public (int[] Full, int[] Idle, float Edge)? Pieces(Size size, ShownPicture shown, Rectangle piece, PictureLook look, Level now, int warmFrom, int hotAbove, Palette palette)
    {
        if (piece.Width < 2 || piece.Height < 2 || !new Rectangle(Point.Empty, size).Contains(piece) || ReadyFor(size, shown, out bool stretched) is not { } ready || stretched)
            return null;
        var plain = new Pixels(piece.Width, piece.Height, new int[piece.Width * piece.Height]);
        for (int y = 0; y < piece.Height; y++)
            Array.Copy(ready.Plain.Data, (piece.Y + y) * size.Width + piece.X, plain.Data, y * piece.Width, piece.Width);
        var color = Tint.ColorOf(now, look, warmFrom, hotAbove, palette);
        // As Paint has it: in steps of a quarter of a row.
        float edge = look.Fill && now.Load is int full ? size.Height - MathF.Round(Math.Clamp(full, 0, 100) / 100f * size.Height * 4) / 4 : 0;
        int[] Multiplied(Pixels p)
        {
            var to = new int[p.Data.Length];
            for (int i = 0; i < to.Length; i++)
            {
                int v = p.Data[i], a = v >>> 24;
                int C(int shift) => ((v >> shift & 255) * a + 127) / 255 << shift;
                to[i] = a << 24 | C(16) | C(8) | C(0);
            }
            return to;
        }
        var colored = Multiplied(Tint.Of(plain, ready.Tones, color, look.Strength / 100.0));
        return (colored, edge > 0 ? Multiplied(Tint.Of(plain, ready.Tones, color, look.Strength / 100.0, level: 0)) : colored, edge);
    }
}
