using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace MiniMon;

/// <summary>What the PC's firmware says about it (SMBIOS), as Windows hands it to every program.
/// It holds serial numbers as well: whoever reads it takes single fields, never all of a part's.</summary>
internal static class Firmware
{
    /// <summary>One of the firmware's records: its kind, its bytes, and the texts that belong to it.</summary>
    public sealed record Entry(byte Kind, byte[] Data, IReadOnlyList<string> Texts)
    {
        /// <summary>The text whose number stands at this place, or "".</summary>
        public string Text(int offset)
        {
            int n = offset < Data.Length ? Data[offset] : 0;
            return n > 0 && n <= Texts.Count ? Texts[n - 1] : "";
        }

        public int Word(int offset) => offset + 2 <= Data.Length ? BinaryPrimitives.ReadUInt16LittleEndian(Data.AsSpan(offset)) : 0;
    }

    /// <summary>All of them, or none if Windows doesn't say.</summary>
    public static List<Entry> Read()
    {
        const uint smbios = 0x52534D42; // 'RSMB'
        int size = GetSystemFirmwareTable(smbios, 0, null, 0);
        if (size <= 8)
            return [];
        var table = new byte[size];
        size = Math.Min(size, GetSystemFirmwareTable(smbios, 0, table, size));
        return size <= 8 ? [] : Parse(table.AsSpan(8, size - 8)); // after the table's own header
    }

    internal static List<Entry> Parse(ReadOnlySpan<byte> table)
    {
        var all = new List<Entry>();
        for (int at = 0; at + 4 <= table.Length;)
        {
            int length = table[at + 1];
            if (length < 4 || at + length > table.Length)
                break;
            // Texts follow the record, each ended by a 0, the last by two.
            var texts = new List<string>();
            int end = at + length;
            while (end < table.Length && table[end] != 0)
            {
                int zero = table[end..].IndexOf((byte)0);
                zero = zero < 0 ? table.Length : end + zero;
                texts.Add(Encoding.ASCII.GetString(table[end..zero]).Trim());
                end = zero + 1;
            }
            end += texts.Count == 0 ? 2 : 1;
            all.Add(new Entry(table[at], table.Slice(at, length).ToArray(), texts));
            if (table[at] == 127)
                break;
            at = end;
        }
        return all;
    }

    [DllImport("kernel32.dll")]
    private static extern int GetSystemFirmwareTable(uint provider, uint id, byte[]? buffer, int size);
}
