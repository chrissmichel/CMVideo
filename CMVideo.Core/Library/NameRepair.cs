using System.Text;

namespace CMVideo.Core.Library;

/// <summary>
/// Old tags in Chinese or Japanese often don't say which alphabet they use, and come out as
/// "¦õ¤«¦n¤l" instead of 佐井好子. This puts back only the clear cases and leaves every other name
/// alone. It changes what is shown, never the file.
/// </summary>
public static class NameRepair
{
    private static readonly Encoding Big5 = Strict(950), ShiftJis = Strict(932);

    public static string Repair(string name)
    {
        if (name.All(c => c < 0x80) || name.Any(c => c > 0xFF)) return name; // plain, or already in a real alphabet
        byte[] bytes = Encoding.Latin1.GetBytes(name);

        // The commonest characters of each alphabet begin in these ranges. Accented letters such as
        // the one in "Björk" don't come in such pairs, and neither do names with a lone symbol in them.
        if (name.Any(c => c is >= '\u00A0' and < '\u00C0' and not '·') && ArePairs(bytes, b => b is >= 0xA4 and <= 0xC6)) return Decode(Big5, bytes) ?? name;
        if (name.Any(c => c is >= '\u0080' and < '\u00A0') && ArePairs(bytes, b => b is >= 0x81 and <= 0x9F or >= 0xE0 and <= 0xEA)) return Decode(ShiftJis, bytes) ?? name;
        return name;
    }

    /// <summary>Whether everything that isn't plain text comes as two bytes, at least twice.</summary>
    private static bool ArePairs(byte[] bytes, Func<byte, bool> begins)
    {
        int pairs = 0;
        for (int i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] < 0x80) continue;
            if (!begins(bytes[i]) || ++i == bytes.Length || bytes[i] < 0x40) return false;
            pairs++;
        }
        return pairs >= 2;
    }

    private static string? Decode(Encoding encoding, byte[] bytes)
    {
        try
        {
            string text = encoding.GetString(bytes);
            return text.Any(c => c is >= '\uE000' and <= '\uF8FF') ? null : text; // no letters without a meaning
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static Encoding Strict(int codePage) =>
        CodePagesEncodingProvider.Instance.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!;
}
