using Jellyfin.Plugin.Oidc.LoginPage;
using Xunit;

namespace Jellyfin.Plugin.Oidc.Tests;

public class IndexHtmlInjectorTests
{
    [Fact]
    public void Adds_the_script_before_the_end_of_body()
    {
        var html = IndexHtmlInjector.Inject("<html><body><div></div></body></html>", "1.0");

        Assert.Equal("<html><body><div></div><script data-jellyfin-oidc defer src=\"../oidc/assets/login.js?v=1.0\"></script></body></html>", html);
    }

    [Fact]
    public void Does_nothing_twice_or_without_body()
    {
        Assert.Null(IndexHtmlInjector.Inject("<body><script data-jellyfin-oidc></script></body>", "1"));
        Assert.Null(IndexHtmlInjector.Inject("<p>no body</p>", "1"));
    }

    [Theory]
    [InlineData("/web/index.html", true)]
    [InlineData("/jellyfin/web/", true)]
    [InlineData("/web", true)]
    [InlineData("/web/main.js", false)]
    [InlineData("/Users/AuthenticateByName", false)]
    public void Recognises_the_index_page(string path, bool expected)
    {
        Assert.Equal(expected, IndexHtmlInjector.IsIndexPath(path));
    }
}
