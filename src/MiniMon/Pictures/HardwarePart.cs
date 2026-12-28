namespace MiniMon;

/// <summary>What a part's picture shows. That isn't always the part itself: a laptop's graphics chip has no photo of its own.</summary>
internal enum PictureKind { GraphicsCard, Memory, Processor, Laptop, Drive, Motherboard }

/// <summary>One part of this PC, and what is looked for on the internet when its picture is wanted.</summary>
/// <param name="Key">The same for the same product, on every PC. There's no serial number in it.</param>
/// <param name="Name">What the product is called, as far as Windows can tell; of a drive with how much goes on it.</param>
/// <param name="Words">What is searched for: the first, and the next only if that finds nothing. After the last, and if there are none, it's one of the photos MiniMon knows.</param>
/// <param name="Family">What it looks like, for the drawings and the photos MiniMon knows (<see cref="KnownPhotos"/>): "LGA1700", "DDR5", "3 fans" and so on.</param>
/// <param name="Count">How many of them there are (memory modules).</param>
/// <param name="Chip">"GeForce RTX 4070", for a graphics card whose model isn't known yet: that can be looked up (<see cref="CardLists"/>).</param>
/// <param name="IsExact">Whether MiniMon knows the product it's looking for. If not, what it finds only looks like it.</param>
internal sealed record HardwarePart(PicturePart Part, PictureKind Kind, string Key, string Name, string[] Words, string Family, int Count = 1, string Chip = "", bool IsExact = true)
{
    /// <summary>What laptops' memory looks like (<see cref="Family"/>).</summary>
    internal const string Short = "SO-DIMM";

    /// <summary>The memory slots, in the firmware's order: 1 for one that has a module in it, 0 for an empty one. "" if it doesn't say.</summary>
    public string Slots { get; init; } = "";

    /// <summary>What the product is called in all its sizes: they look the same.</summary>
    public string Model => Kind == PictureKind.Drive ? DriveModels.WithoutSize(Name) : Name;
}
