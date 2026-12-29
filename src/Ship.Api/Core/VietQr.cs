using System.Globalization;
using System.Text;

namespace Ship.Api.Core;

/// <summary>Nội dung mã VietQR (chuẩn EMVCo / NAPAS 247) để khách quét chuyển khoản đúng số tiền, nội dung</summary>
public static class VietQr
{
    public static string Payload(string bin, string account, decimal amount, string? content)
    {
        var beneficiary = T("00", bin.Trim()) + T("01", account.Trim());
        var s = T("00", "01") + T("01", amount > 0 ? "12" : "11")
            + T("38", T("00", "A000000727") + T("01", beneficiary) + T("02", "QRIBFTTA"))
            + T("53", "704") + (amount > 0 ? T("54", decimal.Truncate(amount).ToString(CultureInfo.InvariantCulture)) : "") + T("58", "VN");
        var note = Ascii(content);
        if (note != "") s += T("62", T("08", note));
        s += "6304";
        return s + Crc(s).ToString("X4");
    }

    private static string T(string id, string value) => id + value.Length.ToString("00") + value;

    /// <summary>Nội dung chuyển khoản: chữ không dấu, số, khoảng trắng, tối đa 25 ký tự</summary>
    public static string Ascii(string? s)
    {
        var sb = new StringBuilder();
        foreach (var c in (s ?? "").Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsAsciiLetterOrDigit(c) ? c : ' ');
        }
        var t = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), " +", " ").Trim();
        return t.Length > 25 ? t[..25].Trim() : t;
    }

    private static ushort Crc(string s)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.ASCII.GetBytes(s))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc;
    }
}
