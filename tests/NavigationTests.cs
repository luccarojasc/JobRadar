using JobRadar.Desktop;
using Xunit;

public class NavigationTests
{
    [Theory]
    [InlineData("http://127.0.0.1:5000/jobs", false, Destination.Local)]
    [InlineData("http://127.0.0.1:5001/", true, Destination.Blocked)]
    [InlineData("https://example.org/job", true, Destination.Browser)]
    [InlineData("https://example.org/job", false, Destination.Blocked)]
    [InlineData("https://127.0.0.1@example.org/", true, Destination.Blocked)]
    [InlineData("file:///example", true, Destination.Blocked)]
    [InlineData("javascript:void(0)", true, Destination.Blocked)]
    [InlineData("data:text/plain,example", true, Destination.Blocked)]
    public void RestrictsEmbeddedNavigation(string target, bool userInitiated, Destination expected)
    {
        var origin = new Uri("http://127.0.0.1:5000");
        Assert.Equal(expected, Navigation.Decide(origin, target, userInitiated));
    }
}
