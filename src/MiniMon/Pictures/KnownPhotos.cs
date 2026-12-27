namespace MiniMon;

/// <summary>A free photo that MiniMon knows the address of, with who made it and what they ask for in return.</summary>
/// <param name="Page">Where it's described: its credit links there.</param>
internal sealed record KnownPhoto(string Title, string Address, string Page, string Author, string License)
{
    public string Credit => $"{Author}, {License}, Wikimedia Commons";
}

/// <summary>
/// Photos of processors. Shops show the box they come in, so these come from Wikimedia Commons, where people give theirs away.
/// Processors for the same socket differ only in what's printed on them, so there's one photo for each.
/// They aren't part of MiniMon: a PC gets the one it needs, straight from Wikimedia.
/// </summary>
internal static class KnownPhotos
{
    private const string By4 = "CC BY 4.0", BySa4 = "CC BY-SA 4.0", Sting = "Eric Gaba (Sting)";

    private static readonly Dictionary<string, KnownPhoto[]> All = new()
    {
        ["LGA1700"] = [Wikimedia("d/d1", "Intel_CPU_Core_i7_12700K_Alder_Lake_top.jpg", "Intel Core, socket LGA1700", Sting, BySa4), Wikimedia("0/0c", "Intel_Core_i7_13700K.jpg", "Intel Core, socket LGA1700", "4300streetcar", By4)],
        ["LGA1200"] = [Wikimedia("7/72", "Intel_Core_i5_11400.jpg", "Intel Core, socket LGA1200", "4300streetcar", By4)],
        ["LGA1151"] = [Wikimedia("1/14", "Intel_CPU_Core_i7_6700K_Skylake_top.jpg", "Intel Core, socket LGA1151", Sting, BySa4), Wikimedia("0/03", "2023_Intel_Core_i7_8700_%282%29.jpg", "Intel Core, socket LGA1151", "Jacek Halicki", BySa4)],
        ["AM5"] = [Wikimedia("2/25", "AMD_Ryzen_9_9950X.jpg", "AMD Ryzen, socket AM5", "4300streetcar", By4), Wikimedia("9/97", "AMD_Ryzen_9_9950X_2.jpg", "AMD Ryzen, socket AM5", "4300streetcar", By4)],
        ["AM4"] = [Wikimedia("a/a2", "AMD_Ryzen_5_5600X.jpg", "AMD Ryzen, socket AM4", "Phiarc", BySa4)],
    };

    public static KnownPhoto[]? Of(string family) => All.GetValueOrDefault(family);

    /// <summary>One of the sizes Wikimedia keeps ready, 960 pixels wide. Others it refuses.</summary>
    private static KnownPhoto Wikimedia(string folder, string file, string title, string author, string license) =>
        new(title, $"https://thumb.wikimedia.org/wikipedia/commons/thumb/{folder}/{file}/960px-{file}", $"https://commons.wikimedia.org/wiki/File:{file}", author, license);
}
