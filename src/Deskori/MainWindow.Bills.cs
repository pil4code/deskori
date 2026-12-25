using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetUserDefaultGeoName(StringBuilder name, int size);

    /// <summary>The currency of the country set in Windows, which can differ from the language.</summary>
    private static string HomeCurrency()
    {
        try
        {
            var country = new StringBuilder(16);
            var region = GetUserDefaultGeoName(country, country.Capacity) > 0 && country.Length == 2 ? new RegionInfo(country.ToString()) : RegionInfo.CurrentRegion;
            if (Bills.Currencies.Contains(region.ISOCurrencySymbol)) return region.ISOCurrencySymbol;
        }
        catch (ArgumentException) { } // a region .NET does not know
        return "USD";
    }

    private async Task<object?> BillsFeature(string command, JsonElement p)
    {
        switch (command)
        {
            case "bills.view":
            {
                var today = DateOnly.FromDateTime(DateTime.Now);
                int year = p.GetProperty("year").GetInt32(), month = p.GetProperty("month").GetInt32();
                if (month is < 1 or > 12 || Math.Abs(year - today.Year) > 20) throw new ArgumentException("Choose a month within 20 years.");
                var book = store.Current.Bills;
                return new { today, totals = Bills.Totals(book, today), days = Bills.Month(book, year, month, today), currencies = Bills.Currencies, currency = book.Currency.Length > 0 ? book.Currency : HomeCurrency() };
            }
            case "bills.export":
            {
                if (store.Current.Bills.Items.Length == 0) throw new InvalidOperationException("Add a bill first.");
                await Task.Yield(); // never open a dialog from inside a browser event
                using var picker = new SaveFileDialog { Title = "Export bills", Filter = "Spreadsheet file (*.csv)|*.csv", FileName = $"Bills {DateTime.Now:yyyy-MM-dd}.csv", DefaultExt = "csv" };
                if (verify || picker.ShowDialog(this) != DialogResult.OK) return null;
                var culture = CultureInfo.CurrentCulture;
                var separator = culture.TextInfo.ListSeparator.Trim() is { Length: 1 } own ? own : ",";
                await File.WriteAllTextAsync(picker.FileName, Bills.Csv(store.Current.Bills, separator, culture.NumberFormat.NumberDecimalSeparator), new UTF8Encoding(true));
                return Path.GetFileName(picker.FileName);
            }
            default:
                Commit(Bills.Apply(store.Current, command, p, DateTimeOffset.Now));
                return null;
        }
    }
}
