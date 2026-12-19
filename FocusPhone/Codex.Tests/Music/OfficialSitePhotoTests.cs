using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

public class OfficialSitePhotoTests
{
    private static readonly Uri Page = new("https://band.example.com/home/");

    [Fact]
    public void ReadsTheOpenGraphPicture() =>
        Assert.Equal(
            "https://band.example.com/press.jpg",
            OfficialSitePhoto.ImageIn("""<head><meta property="og:image" content="https://band.example.com/press.jpg"></head>""", Page)?.AbsoluteUri);

    [Fact]
    public void ReadsItWhicheverOrderTheAttributesComeIn() =>
        Assert.Equal(
            "https://cdn.example.com/a.jpg",
            OfficialSitePhoto.ImageIn("<meta content='https://cdn.example.com/a.jpg' property='og:image' />", Page)?.AbsoluteUri);

    [Fact]
    public void ResolvesARelativeAddressAgainstThePage() =>
        Assert.Equal(
            "https://band.example.com/img/hero.jpg",
            OfficialSitePhoto.ImageIn("""<meta property="og:image" content="/img/hero.jpg">""", Page)?.AbsoluteUri);

    [Fact]
    public void UnescapesTheAddress() =>
        Assert.Equal(
            "https://cdn.example.com/i.jpg?w=1200&h=800",
            OfficialSitePhoto.ImageIn("""<meta property="og:image" content="https://cdn.example.com/i.jpg?w=1200&amp;h=800">""", Page)?.AbsoluteUri);

    [Fact]
    public void FallsBackToTheTwitterCard() =>
        Assert.Equal(
            "https://cdn.example.com/t.jpg",
            OfficialSitePhoto.ImageIn("""<meta name="twitter:image" content="https://cdn.example.com/t.jpg">""", Page)?.AbsoluteUri);

    [Fact]
    public void PrefersOpenGraphToTheTwitterCard() =>
        Assert.Equal(
            "https://cdn.example.com/og.jpg",
            OfficialSitePhoto.ImageIn("""
                <meta name="twitter:image" content="https://cdn.example.com/t.jpg">
                <meta property="og:image" content="https://cdn.example.com/og.jpg">
                """, Page)?.AbsoluteUri);

    // A drawn logo is never a photo of the artist.
    [Fact]
    public void RefusesAnSvg() =>
        Assert.Null(OfficialSitePhoto.ImageIn("""<meta property="og:image" content="https://cdn.example.com/logo.svg">""", Page));

    [Theory]
    [InlineData("<html><head><title>Band</title></head></html>")]
    [InlineData("""<meta property="og:image" content="">""")]
    [InlineData("""<meta property="og:image" content="javascript:alert(1)">""")]
    public void NoPictureIsNull(string html) => Assert.Null(OfficialSitePhoto.ImageIn(html, Page));
}
