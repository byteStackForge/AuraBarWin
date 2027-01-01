using AuraBarWin.Core.Optimization;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class ScheduledTaskStatusParserTests
{
    [Theory]
    [InlineData("<Task><Settings><Enabled>false</Enabled></Settings></Task>", true)]
    [InlineData("<Task><Settings><Enabled>true</Enabled></Settings></Task>", false)]
    [InlineData("<Task><Settings><Enabled> false </Enabled></Settings></Task>", true)]
    [InlineData("<Task><Settings><Enabled>False</Enabled></Settings></Task>", true)]
    [InlineData("not xml", false)]
    [InlineData("", false)]
    public void IsDisabled_ReadsLanguageIndependentTaskXml(string xml, bool expected)
    {
        Assert.Equal(expected, ScheduledTaskStatusParser.IsDisabled(xml));
    }
}
