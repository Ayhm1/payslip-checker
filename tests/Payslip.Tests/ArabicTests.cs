using Payslip.Core;

namespace Payslip.Tests;

public class ArabicTests
{
    [Theory]
    [InlineData(1, "يوم واحد")]
    [InlineData(2, "يومين")]
    [InlineData(10, "10 أيام")]
    [InlineData(11, "11 يوم")]
    [InlineData(103, "103 أيام")]
    public void Days_FollowTheCount(int days, string text) => Assert.Equal(text, Arabic.Days(days));

    [Theory]
    [InlineData(90, "1:30 ساعة")]
    [InlineData(516, "8:36 ساعات")]
    [InlineData(660, "11:00 ساعة")]
    public void Hours_FollowTheWholeHours(int minutes, string text) => Assert.Equal(text, Arabic.Hours(minutes));
}
