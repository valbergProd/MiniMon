namespace MiniMon;

/// <summary>What a part's picture shows. That isn't always the part itself: a laptop's graphics chip has no photo of its own.</summary>
internal enum PictureKind { GraphicsCard, Memory, Processor, Laptop }

/// <summary>One part of this PC, and what is looked for on the internet when its picture is wanted.</summary>
/// <param name="Key">The same for the same product, on every PC. There's no serial number in it.</param>
/// <param name="Name">What the product is called, as far as Windows can tell.</param>
/// <param name="Words">What is searched for: the first, and the next only if that finds nothing. None: MiniMon draws it, or knows a photo.</param>
/// <param name="Family">What it looks like, for the drawings and the photos MiniMon knows: "LGA1700", "DDR5", "3 fans" and so on.</param>
/// <param name="Count">How many of them there are (memory modules).</param>
internal sealed record HardwarePart(PicturePart Part, PictureKind Kind, string Key, string Name, string[] Words, string Family, int Count = 1);
