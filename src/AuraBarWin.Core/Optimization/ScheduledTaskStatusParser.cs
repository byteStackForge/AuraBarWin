using System.Xml.Linq;

namespace AuraBarWin.Core.Optimization;

public static class ScheduledTaskStatusParser
{
    public static bool IsDisabled(string? taskXml)
    {
        if (string.IsNullOrWhiteSpace(taskXml))
        {
            return false;
        }

        try
        {
            var document = XDocument.Parse(taskXml);
            var enabled = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "Enabled")?.Value;
            return string.Equals(enabled?.Trim(), "false", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
