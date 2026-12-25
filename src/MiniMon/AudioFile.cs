using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>Reads the sound in any file Windows can play (Media Foundation): FLAC, M4A, AAC, OGG and so on, or a video's.</summary>
internal static class AudioFile
{
    /// <summary>The sound as 16-bit samples.</summary>
    /// <param name="seconds">The most to read.</param>
    public static (byte[] Samples, int Channels, int Rate) Read(string file, int seconds)
    {
        IntPtr reader = IntPtr.Zero, wanted = IntPtr.Zero, type = IntPtr.Zero;
        Check(MFStartup(0x20070, 1 /* without sockets */));
        try
        {
            Check(MFCreateSourceReaderFromURL(file, IntPtr.Zero, out reader));
            Check(Method<SelectStream>(reader, 4)(reader, AllStreams, false));
            Check(Method<SelectStream>(reader, 4)(reader, FirstAudio, true));
            Check(MFCreateMediaType(out wanted));
            Check(Method<SetGuid>(wanted, 24)(wanted, MajorType, Audio));
            Check(Method<SetGuid>(wanted, 24)(wanted, SubType, Pcm));
            Check(Method<SetNumber>(wanted, 21)(wanted, BitsPerSample, 16));
            Check(Method<SetType>(reader, 7)(reader, FirstAudio, IntPtr.Zero, wanted));
            Check(Method<GetPointer>(reader, 6)(reader, FirstAudio, out type));
            Check(Method<GetNumber>(type, 7)(type, Channels, out int channels));
            Check(Method<GetNumber>(type, 7)(type, SamplesPerSecond, out int rate));

            long most = (long)seconds * rate * channels * 2;
            var samples = new MemoryStream();
            var read = Method<ReadSample>(reader, 9);
            while (samples.Length < most)
            {
                Check(read(reader, FirstAudio, 0, out _, out int flags, out _, out IntPtr sample));
                if (sample != IntPtr.Zero)
                {
                    try { Append(sample, samples); }
                    finally { Marshal.Release(sample); }
                }
                if ((flags & 0x3) != 0) // an error, or the end
                    break;
            }
            if (samples.Length == 0)
                throw new IOException("There's no sound in it.");
            samples.SetLength(Math.Min(samples.Length, most));
            return (samples.ToArray(), channels, rate);
        }
        finally
        {
            foreach (var one in new[] { type, wanted, reader })
            {
                if (one != IntPtr.Zero)
                    Marshal.Release(one);
            }
            _ = MFShutdown();
        }
    }

    private static void Append(IntPtr sample, MemoryStream samples)
    {
        Check(Method<GetBuffer>(sample, 41)(sample, out IntPtr buffer));
        try
        {
            Check(Method<LockBuffer>(buffer, 3)(buffer, out IntPtr data, out _, out int length));
            var bytes = new byte[length];
            Marshal.Copy(data, bytes, 0, length);
            Check(Method<UnlockBuffer>(buffer, 4)(buffer));
            samples.Write(bytes);
        }
        finally
        {
            Marshal.Release(buffer);
        }
    }

    private static void Check(int result)
    {
        if (result < 0)
            throw new IOException("Windows can't read the sound in it.", result);
    }

    /// <summary>A COM object's method, by its place in the interface.</summary>
    private static T Method<T>(IntPtr target, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(target), slot * IntPtr.Size));

    private const int AllStreams = unchecked((int)0xFFFFFFFE), FirstAudio = unchecked((int)0xFFFFFFFD);

    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
        Audio = new("73647561-0000-0010-8000-00aa00389b71"), Pcm = new("00000001-0000-0010-8000-00aa00389b71"),
        BitsPerSample = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), Channels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"), SamplesPerSecond = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");

    private delegate int SelectStream(IntPtr me, int stream, [MarshalAs(UnmanagedType.Bool)] bool on);
    private delegate int SetGuid(IntPtr me, in Guid key, in Guid value);
    private delegate int SetNumber(IntPtr me, in Guid key, int value);
    private delegate int GetNumber(IntPtr me, in Guid key, out int value);
    private delegate int SetType(IntPtr me, int stream, IntPtr reserved, IntPtr type);
    private delegate int GetPointer(IntPtr me, int stream, out IntPtr value);
    private delegate int ReadSample(IntPtr me, int stream, int control, out int actual, out int flags, out long time, out IntPtr sample);
    private delegate int GetBuffer(IntPtr me, out IntPtr buffer);
    private delegate int LockBuffer(IntPtr me, out IntPtr data, out int most, out int length);
    private delegate int UnlockBuffer(IntPtr me);

    [DllImport("mfplat.dll")]
    private static extern int MFStartup(int version, int flags);

    [DllImport("mfplat.dll")]
    private static extern int MFShutdown();

    [DllImport("mfplat.dll")]
    private static extern int MFCreateMediaType(out IntPtr type);

    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
    private static extern int MFCreateSourceReaderFromURL(string file, IntPtr attributes, out IntPtr reader);
}
