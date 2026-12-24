using System.Text.Json;

namespace Deskori.Core;

/// <summary>A QR code from the page: one text per row, 1 for dark and 0 for light.</summary>
public static class QrRows
{
    public static string[] Read(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() is < 21 or > 177 || (value.GetArrayLength() - 17) % 4 != 0)
            throw new ArgumentException("That is not a QR code.");
        var rows = value.EnumerateArray().Select(r => r.ValueKind == JsonValueKind.String ? r.GetString()! : "").ToArray();
        if (rows.Any(r => r.Length != rows.Length || r.Any(c => c is not ('0' or '1')))) throw new ArgumentException("That is not a QR code.");
        return rows;
    }
}
