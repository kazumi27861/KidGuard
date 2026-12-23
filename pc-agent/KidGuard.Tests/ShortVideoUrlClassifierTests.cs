using KidGuard.Shared.Helpers;
using Xunit;

namespace KidGuard.Tests;

public sealed class ShortVideoUrlClassifierTests
{
    [Theory]
    [InlineData("https://www.facebook.com/reel/1234567890", ShortVideoUrlClassifier.LabelFacebookReels)]
    [InlineData("www.facebook.com/reels/987654321?s=tab", ShortVideoUrlClassifier.LabelFacebookReels)]
    [InlineData("facebook.com/reels", ShortVideoUrlClassifier.LabelFacebookReels)]
    [InlineData("https://m.facebook.com/reel/555/", ShortVideoUrlClassifier.LabelFacebookReels)]
    [InlineData("https://WEB.FACEBOOK.COM/REEL/42", ShortVideoUrlClassifier.LabelFacebookReels)]
    [InlineData("https://www.facebook.com/watch/?v=123456", ShortVideoUrlClassifier.LabelFacebookWatch)]
    [InlineData("facebook.com/watch", ShortVideoUrlClassifier.LabelFacebookWatch)]
    [InlineData("https://www.facebook.com/watch/live/", ShortVideoUrlClassifier.LabelFacebookWatch)]
    [InlineData("https://www.instagram.com/reel/ABC123/", ShortVideoUrlClassifier.LabelInstagramReels)]
    [InlineData("instagram.com/reels/XYZ789", ShortVideoUrlClassifier.LabelInstagramReels)]
    [InlineData("https://www.tiktok.com/@user/video/123", ShortVideoUrlClassifier.LabelTikTok)]
    [InlineData("tiktok.com", ShortVideoUrlClassifier.LabelTikTok)]
    [InlineData("vt.tiktok.com/ZSN123/", ShortVideoUrlClassifier.LabelTikTok)]
    [InlineData("https://www.youtube.com/shorts/abcdEFG1234", ShortVideoUrlClassifier.LabelYouTubeShorts)]
    [InlineData("m.youtube.com/shorts/xyz?feature=share", ShortVideoUrlClassifier.LabelYouTubeShorts)]
    [InlineData("youtube.com/shorts", ShortVideoUrlClassifier.LabelYouTubeShorts)]
    public void Classify_ShortVideoUrls_ReturnsExpectedLabel(string url, string expectedLabel)
    {
        string? result = ShortVideoUrlClassifier.Classify(url);
        Assert.Equal(expectedLabel, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("https://www.facebook.com/")]
    [InlineData("https://www.facebook.com/groups/math10")]
    [InlineData("https://www.facebook.com/messages/t/12345")]
    [InlineData("https://www.facebook.com/marketplace/")]
    [InlineData("https://www.facebook.com/reeltalk")]
    [InlineData("https://www.instagram.com/p/ABC123/")]
    [InlineData("https://www.instagram.com/direct/inbox/")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://notfacebook.com/reel/123")]
    [InlineData("https://evil.example/?redirect=https://www.facebook.com/reel/123")]
    [InlineData("https://tiktok.com.evil.example/video")]
    [InlineData("chrome://settings/privacy")]
    [InlineData("about:blank")]
    [InlineData("edge://newtab")]
    [InlineData("file:///C:/Users/kid/reel.html")]
    public void Classify_NonShortVideoOrSpoofedUrls_ReturnsNull(string? url)
    {
        string? result = ShortVideoUrlClassifier.Classify(url);
        Assert.Null(result);
    }
}
