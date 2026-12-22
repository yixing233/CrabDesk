using System.Drawing.Text;

namespace CrabDesk.Host;

internal sealed class FontCatalog
{
    internal FontCatalog()
    {
        try
        {
            using var fonts = new InstalledFontCollection();
            FontFamilies = fonts.Families
                .Select(family => family.Name)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
        catch
        {
            FontFamilies = ["Segoe UI", "Microsoft YaHei UI", "Arial", "Consolas"];
        }
    }

    public IReadOnlyList<string> FontFamilies { get; }
}
