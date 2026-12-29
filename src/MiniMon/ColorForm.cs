namespace MiniMon;

/// <summary>Picks one color, which is shown where it belongs while it's being picked: each color on the way is reported.</summary>
internal sealed class ColorForm : DarkForm
{
    /// <param name="picked">Null: none of its own, so it's whatever it is by itself.</param>
    public ColorForm(string what, Color now, float scale, Action<Color?> picked) : base(what, 300, 262, scale)
    {
        var picker = Put(new ColorPicker(scale) { BackColor = Back, Color = now, AccessibleName = what }, 12, 12, 276, 196);
        picker.Picked += color => picked(color);
        Press("Automatic", 12, 222, 110, () =>
        {
            picked(null);
            Close();
        });
        Press("Done", 208, 222, 80, Close);
    }
}
